using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FlowClone.Diagnostics;

namespace FlowClone.OpenRouter;

/// <summary>
/// Minimal OpenRouter client for one-shot dictation.
/// Verified payload (2026-11-04): Chat Completions with an input_audio content part
/// carrying base64 WAV; one request per recording, no history.
/// </summary>
public sealed class OpenRouterClient : ITranscriptionClient, IDisposable
{
    public const string ChatCompletionsUrl = "https://openrouter.ai/api/v1/chat/completions";
    public const string KeyCheckUrl = "https://openrouter.ai/api/v1/key";

    private const int MaxAudioBytes = 12 * 1024 * 1024;
    private const int MaxErrorBodyChars = 300;
    private const int MaxResponseBytes = 4 * 1024 * 1024;

    private static readonly Regex ListIntroSpacing = new(
        @":\r?\n(?=(?:\d+\.\s|-\s))",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Func<string?> _apiKeyProvider;
    private readonly Func<IReadOnlyList<string>>? _glossaryProvider;
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly TimeSpan _timeout;
    private long _lastActivityTicks = DateTime.UtcNow.AddMinutes(-10).Ticks;

    public OpenRouterClient(
        Func<string?> apiKeyProvider,
        Func<IReadOnlyList<string>>? glossaryProvider = null)
        : this(apiKeyProvider, glossaryProvider, new HttpClient(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            // Keep the TCP/TLS connection for later dictations. A cold handshake
            // costs roughly a second on this machine.
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(15),
        }), TimeSpan.FromSeconds(60), ownsHttpClient: true)
    {
    }

    public OpenRouterClient(
        Func<string?> apiKeyProvider,
        HttpMessageHandler handler,
        TimeSpan timeout,
        bool ownsHttpClient = true)
        : this(apiKeyProvider, null, new HttpClient(handler), timeout, ownsHttpClient)
    {
    }

    public OpenRouterClient(
        Func<string?> apiKeyProvider,
        Func<IReadOnlyList<string>>? glossaryProvider,
        HttpMessageHandler handler,
        TimeSpan timeout,
        bool ownsHttpClient = true)
        : this(apiKeyProvider, glossaryProvider, new HttpClient(handler), timeout, ownsHttpClient)
    {
    }

    private OpenRouterClient(
        Func<string?> apiKeyProvider,
        Func<IReadOnlyList<string>>? glossaryProvider,
        HttpClient http,
        TimeSpan timeout,
        bool ownsHttpClient)
    {
        _apiKeyProvider = apiKeyProvider;
        _glossaryProvider = glossaryProvider;
        _http = http;
        _ownsHttpClient = ownsHttpClient;
        _timeout = timeout;
        _http.Timeout = Timeout.InfiniteTimeSpan;
        _http.MaxResponseContentBufferSize = MaxResponseBytes;
    }

    public async Task<TranscriptionOutcome> TranscribeAsync(
        ReadOnlyMemory<byte> wav,
        string modelId,
        string formattingMode,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        if (!OpenRouterCatalog.IsVerified(modelId))
        {
            return TranscriptionOutcome.Fail(
                new TranscriptionError(
                    TranscriptionErrors.UnsupportedModel,
                    "This model is not in the verified audio-capable list. Choose a model in Settings.",
                    Retryable: false),
                stopwatch.Elapsed);
        }

        if (wav.Length == 0)
        {
            return TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.NoSpeech, "No audio was captured.", Retryable: false),
                stopwatch.Elapsed);
        }

        if (wav.Length > MaxAudioBytes)
        {
            return TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.TooLarge, "The recording is too long to upload.", Retryable: false),
                stopwatch.Elapsed);
        }

        var apiKey = _apiKeyProvider();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return TranscriptionOutcome.Fail(
                new TranscriptionError(
                    TranscriptionErrors.MissingKey,
                    "Add your OpenRouter API key in Settings to start dictating.",
                    Retryable: false),
                stopwatch.Elapsed);
        }

        var payload = BuildPayload(wav.Span, modelId, formattingMode, _glossaryProvider?.Invoke());

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var (outcome, retryAfter) = await SendOnceAsync(payload, apiKey!, stopwatch, cancellationToken)
                .ConfigureAwait(false);

            if (outcome.Success || outcome.Error is not { Retryable: true } || attempt == 1 || cancellationToken.IsCancellationRequested)
            {
                return outcome;
            }

            var delay = retryAfter ?? TimeSpan.FromMilliseconds(700);
            if (delay > TimeSpan.FromSeconds(5))
            {
                delay = TimeSpan.FromSeconds(5);
            }

            try
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return TranscriptionOutcome.Fail(
                    new TranscriptionError(TranscriptionErrors.Cancelled, "Cancelled.", Retryable: false),
                    stopwatch.Elapsed);
            }
        }

        return TranscriptionOutcome.Fail(
            new TranscriptionError(TranscriptionErrors.Unknown, "The request could not be completed.", Retryable: true),
            stopwatch.Elapsed);
    }

    /// <summary>
    /// Opens the pooled HTTP connection while the user is still speaking, so the
    /// transcription POST does not pay for a cold TCP/TLS handshake. Best effort:
    /// a failed warm-up never affects dictation.
    /// </summary>
    public async Task WarmUpAsync(CancellationToken cancellationToken)
    {
        var apiKey = _apiKeyProvider();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return;
        }

        // A recent request almost certainly left a pooled connection open.
        if (DateTime.UtcNow.Ticks - Interlocked.Read(ref _lastActivityTicks) < TimeSpan.FromMinutes(2).Ticks)
        {
            return;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, KeyCheckUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Headers.TryAddWithoutValidation("X-Title", "FlowClone");

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token)
                .ConfigureAwait(false);

            RecordActivity();
            SafeLog.Info("Transcription connection warmed.");
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Transcription warm-up skipped: " + ex.GetType().Name);
        }
    }

    public async Task<KeyCheckResult> CheckKeyAsync(CancellationToken cancellationToken)
    {
        var apiKey = _apiKeyProvider();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new KeyCheckResult(false, "No API key saved.", null, null);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, KeyCheckUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Headers.TryAddWithoutValidation("X-Title", "FlowClone");

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token)
                .ConfigureAwait(false);

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                var message = status == 401
                    ? "OpenRouter rejected this key."
                    : $"OpenRouter returned HTTP {status}.";
                return new KeyCheckResult(false, message, null, null);
            }

            var root = JsonNode.Parse(body);
            var data = root?["data"];
            decimal? remaining = ReadDecimal(data?["limit_remaining"]);
            decimal? usage = ReadDecimal(data?["usage"]);

            var suffix = remaining is null
                ? "Key is valid."
                : $"Key is valid. ${remaining.Value:F2} remaining.";

            return new KeyCheckResult(true, suffix, remaining, usage);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new KeyCheckResult(false, "The connection test timed out.", null, null);
        }
        catch (OperationCanceledException)
        {
            return new KeyCheckResult(false, "Cancelled.", null, null);
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Key check failed: " + ex.GetType().Name);
            return new KeyCheckResult(false, "Could not reach OpenRouter. Check your connection.", null, null);
        }
    }

    public static string BuildPayload(
        ReadOnlySpan<byte> wav,
        string modelId,
        string formattingMode,
        IReadOnlyList<string>? glossaryTerms = null)
    {
        var base64 = Convert.ToBase64String(wav);
        var root = new JsonObject
        {
            ["model"] = modelId,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "system",
                    ["content"] = DictationPrompts.BuildSystemPrompt(formattingMode, glossaryTerms),
                },
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["type"] = "text",
                            ["text"] = DictationPrompts.UserInstruction,
                        },
                        new JsonObject
                        {
                            ["type"] = "input_audio",
                            ["input_audio"] = new JsonObject
                            {
                                ["data"] = base64,
                                ["format"] = "wav",
                            },
                        },
                    },
                },
            },
            ["temperature"] = 0,
            ["max_tokens"] = 4096,
            // Latency matters more than a fraction of a cent for dictation.
            // Pinning the Google AI Studio endpoint kept requests near 1.7 s,
            // while default/sort routing sometimes used the slower Google
            // endpoint (2.5-4 s). Fallbacks stay enabled if it is unavailable.
            ["provider"] = new JsonObject
            {
                ["order"] = new JsonArray("google-ai-studio"),
            },
        };

        return root.ToJsonString();
    }

    private async Task<(TranscriptionOutcome Outcome, TimeSpan? RetryAfter)> SendOnceAsync(
        string payload,
        string apiKey,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, ChatCompletionsUrl)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Headers.TryAddWithoutValidation("X-Title", "FlowClone");

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token)
                .ConfigureAwait(false);

            RecordActivity();

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            var status = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                var message = ExtractProviderMessage(body);
                SafeLog.Warn($"OpenRouter request failed with HTTP {status}.");
                return (TranscriptionOutcome.Fail(MapError(response.StatusCode, message), stopwatch.Elapsed, status),
                    ParseRetryAfter(response));
            }

            return (ParseSuccess(body, status, stopwatch.Elapsed), null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return (TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.Cancelled, "Cancelled.", Retryable: false),
                stopwatch.Elapsed), null);
        }
        catch (OperationCanceledException)
        {
            SafeLog.Warn("OpenRouter request timed out.");
            return (TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.Timeout, "OpenRouter took too long to respond. Try again.", Retryable: false),
                stopwatch.Elapsed), null);
        }
        catch (HttpRequestException ex)
        {
            SafeLog.Warn("OpenRouter network error: " + ex.GetType().Name);
            return (TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.Network, "Could not reach OpenRouter. Check your connection.", Retryable: true),
                stopwatch.Elapsed), null);
        }
    }

    private static TranscriptionOutcome ParseSuccess(string body, int status, TimeSpan elapsed)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(body);
        }
        catch
        {
            return TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.Unknown, "OpenRouter returned an unreadable response.", Retryable: false),
                elapsed,
                status);
        }

        var content = root?["choices"]?[0]?["message"]?["content"];
        var text = ExtractText(content);
        text = CleanText(text);

        if (string.IsNullOrWhiteSpace(text) || text == "[NO_SPEECH]")
        {
            return TranscriptionOutcome.Fail(
                new TranscriptionError(TranscriptionErrors.NoSpeech, "No speech was detected in the recording.", Retryable: false),
                elapsed,
                status);
        }

        var usage = root?["usage"];
        var promptTokens = ReadInt(usage?["prompt_tokens"]) ?? 0;
        var completionTokens = ReadInt(usage?["completion_tokens"]) ?? 0;
        var audioTokens = ReadInt(usage?["prompt_tokens_details"]?["audio_tokens"])
            ?? ReadInt(usage?["audio_tokens"])
            ?? 0;
        var cost = ReadDecimal(usage?["cost"]);
        var reasoningTokens = ReadInt(usage?["completion_tokens_details"]?["reasoning_tokens"]) ?? 0;
        var provider = root?["provider"] is JsonValue providerValue &&
                       providerValue.TryGetValue<string>(out var providerName)
            ? providerName
            : "unknown";

        SafeLog.Info(
            $"Transcription usage: provider {provider}, prompt {promptTokens}, completion {completionTokens}, " +
            $"reasoning {reasoningTokens}, audio {audioTokens}, cost ${cost?.ToString("F6") ?? "?"}.");

        return TranscriptionOutcome.Ok(text, status, cost, promptTokens, completionTokens, audioTokens, elapsed);
    }

    private static string? ExtractText(JsonNode? content)
    {
        switch (content)
        {
            case JsonValue value when value.TryGetValue<string>(out var text):
                return text;
            case JsonArray parts:
            {
                var builder = new StringBuilder();
                foreach (var part in parts)
                {
                    if (part is JsonObject obj)
                    {
                        var type = obj["type"]?.GetValue<string>();
                        if (type is "text" or "output_text")
                        {
                            var value = obj["text"];
                            if (value is not null)
                            {
                                builder.Append(value.GetValue<string>());
                            }
                        }
                    }
                }

                return builder.ToString();
            }
            default:
                return null;
        }
    }

    private static string CleanText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = text.Trim();

        if (result.StartsWith("```", StringComparison.Ordinal) && result.EndsWith("```", StringComparison.Ordinal) && result.Length > 6)
        {
            var firstNewline = result.IndexOf('\n');
            if (firstNewline > 0)
            {
                result = result[(firstNewline + 1)..];
            }

            result = result[..^3].TrimEnd();
        }

        // Keep list blocks visually separate from their introduction and use
        // Windows line endings so Notepad/Word paste each item on its own line.
        result = ListIntroSpacing.Replace(result, ":\n\n");
        result = result.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        result = GlossaryCorrector.Apply(result);
        result = GrammarPolish.Apply(result);
        result = CorrectionPolish.Apply(result);
        result = ParagraphPolish.Apply(result);

        return result.Trim();
    }

    private static TranscriptionError MapError(HttpStatusCode status, string? providerMessage)
    {
        var detail = string.IsNullOrWhiteSpace(providerMessage)
            ? string.Empty
            : " " + Sanitizer.Redact(providerMessage).Trim();

        return status switch
        {
            HttpStatusCode.Unauthorized => new TranscriptionError(
                TranscriptionErrors.InvalidKey,
                "OpenRouter rejected the API key. Update it in Settings.",
                Retryable: false),
            HttpStatusCode.PaymentRequired => new TranscriptionError(
                TranscriptionErrors.InsufficientCredits,
                "OpenRouter has no remaining credit for this key.",
                Retryable: false),
            HttpStatusCode.TooManyRequests => new TranscriptionError(
                TranscriptionErrors.RateLimited,
                "OpenRouter is rate limiting requests. Try again in a moment.",
                Retryable: true),
            HttpStatusCode.NotFound => new TranscriptionError(
                TranscriptionErrors.ModelUnavailable,
                "The selected model is not available for audio input. Pick another model in Settings." + detail,
                Retryable: false),
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new TranscriptionError(
                TranscriptionErrors.InvalidRequest,
                "OpenRouter rejected the request." + detail,
                Retryable: false),
            _ when (int)status >= 500 => new TranscriptionError(
                TranscriptionErrors.ServerError,
                "OpenRouter had a server error. Try again.",
                Retryable: true),
            _ => new TranscriptionError(
                TranscriptionErrors.Unknown,
                $"OpenRouter returned HTTP {(int)status}." + detail,
                Retryable: (int)status >= 500),
        };
    }

    private static string? ExtractProviderMessage(string body)
    {
        try
        {
            var root = JsonNode.Parse(body);
            var message = root?["error"]?["message"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(message))
            {
                return null;
            }

            message = Sanitizer.Redact(message).Trim();
            return message.Length > MaxErrorBodyChars ? message[..MaxErrorBodyChars] : message;
        }
        catch
        {
            return null;
        }
    }

    private static TimeSpan? ParseRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
        {
            return delta;
        }

        if (retryAfter?.Date is { } date)
        {
            var delay = date - DateTimeOffset.UtcNow;
            return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
        }

        return null;
    }

    private void RecordActivity() =>
        Interlocked.Exchange(ref _lastActivityTicks, DateTime.UtcNow.Ticks);

    private static int? ReadInt(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        try
        {
            return node.GetValue<int>();
        }
        catch
        {
            return null;
        }
    }

    private static decimal? ReadDecimal(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        try
        {
            return node.GetValue<decimal>();
        }
        catch
        {
            try
            {
                return decimal.TryParse(node.ToJsonString(), out var value) ? value : null;
            }
            catch
            {
                return null;
            }
        }
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }
}
