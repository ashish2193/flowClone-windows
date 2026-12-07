using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using FlowClone.OpenRouter;

namespace FlowClone.Tests;

public class OpenRouterClientTests
{
    private const string SuccessBody = """
        {
          "choices": [{ "message": { "role": "assistant", "content": "Hello, world." } }],
          "usage": { "prompt_tokens": 12, "completion_tokens": 4, "cost": 0.000012 }
        }
        """;

    [Fact]
    public async Task SendsOneVerifiedAudioRequest()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);
        var wav = new byte[] { 1, 2, 3, 4, 5 };

        var outcome = await client.TranscribeAsync(wav, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal("Hello, world.", outcome.Text);
        Assert.Equal(12, outcome.PromptTokens);
        Assert.Equal(4, outcome.CompletionTokens);
        Assert.Equal(0.000012m, outcome.CostUsd);
        Assert.Single(handler.Bodies);

        var payload = JsonNode.Parse(handler.Bodies[0])!;
        Assert.Equal("google/gemini-3.1-flash-lite", payload["model"]!.GetValue<string>());
        Assert.Equal(0, payload["temperature"]!.GetValue<int>());
        Assert.True(payload["max_tokens"]!.GetValue<int>() > 0);
        Assert.Equal("google-ai-studio", payload["provider"]!["order"]![0]!.GetValue<string>());

        var messages = payload["messages"]!.AsArray();
        Assert.Equal("system", messages[0]!["role"]!.GetValue<string>());
        Assert.Contains("dictation engine", messages[0]!["content"]!.GetValue<string>());
        Assert.Contains("natural writing", messages[0]!["content"]!.GetValue<string>());

        var parts = messages[1]!["content"]!.AsArray();
        Assert.Equal("text", parts[0]!["type"]!.GetValue<string>());
        Assert.Equal("input_audio", parts[1]!["type"]!.GetValue<string>());
        Assert.Equal(Convert.ToBase64String(wav), parts[1]!["input_audio"]!["data"]!.GetValue<string>());
        Assert.Equal("wav", parts[1]!["input_audio"]!["format"]!.GetValue<string>());

        Assert.Equal("Bearer", handler.Authorizations[0]!.Scheme);
        Assert.Equal("FlowClone", handler.Titles[0]);
    }

    [Fact]
    public async Task WarmUp_OpensConnectionOnceAndSkipsWhileRecentlyActive()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);

        await client.WarmUpAsync(CancellationToken.None);
        await client.WarmUpAsync(CancellationToken.None);

        // The second warm-up is skipped because the first one just touched the pool.
        Assert.Single(handler.Bodies);
        Assert.Equal(OpenRouterClient.KeyCheckUrl, handler.Uris[0]!.ToString());
        Assert.Equal(HttpMethod.Get, handler.Methods[0]);

        await client.TranscribeAsync(new byte[] { 1, 2 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);
        await client.WarmUpAsync(CancellationToken.None);

        // The transcription itself counted as activity.
        Assert.Equal(2, handler.Bodies.Count);
    }

    [Fact]
    public async Task InvalidKey_IsNotRetried()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.Unauthorized, """{"error":{"message":"no"}}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.InvalidKey, outcome.Error!.Code);
        Assert.Single(handler.Bodies);
    }

    [Fact]
    public async Task ServerError_IsRetriedOnce()
    {
        var handler = new StubHandler((_, _, call) => call == 0
            ? Json(HttpStatusCode.InternalServerError, """{"error":{"message":"boom"}}""")
            : Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(2, handler.Bodies.Count);
    }

    [Fact]
    public async Task RateLimit_HonoursRetryAfterAndRetries()
    {
        var handler = new StubHandler((_, _, call) =>
        {
            if (call == 0)
            {
                var response = Json(HttpStatusCode.TooManyRequests, """{"error":{"message":"slow down"}}""");
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);
                return response;
            }

            return Json(HttpStatusCode.OK, SuccessBody);
        });
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(2, handler.Bodies.Count);
    }

    [Fact]
    public async Task EmptyTranscript_ReportsNoSpeech()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, """{"choices":[{"message":{"content":"   "}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.NoSpeech, outcome.Error!.Code);
    }

    [Fact]
    public async Task ContentArray_IsJoinedAndCodeFenceStripped()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":[{"type":"text","text":"```"},{"type":"text","text":"\nHello there\n```"}]}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal("Hello there", outcome.Text);
    }

    [Fact]
    public async Task NumberedListResponse_IsPreserved()
    {
        const string list = "There are three things:\r\n\r\n1. First.\r\n2. Second.\r\n3. Third.";
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"There are three things:\n\n1. First.\n2. Second.\n3. Third."}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(list, outcome.Text);
    }

    [Fact]
    public async Task BulletListResponse_IsPreserved()
    {
        const string list = "Things to bring:\r\n\r\n- Laptop\r\n- Charger\r\n- Contract";
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"Things to bring:\n\n- Laptop\n- Charger\n- Contract"}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(list, outcome.Text);
    }

    [Fact]
    public async Task ListWithoutBlankLine_GetsBlankLineAndWindowsLineEndings()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"Things to bring:\n- Laptop\n- Charger"}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal("Things to bring:\r\n\r\n- Laptop\r\n- Charger", outcome.Text);
    }

    [Fact]
    public async Task ProductNames_AreCorrectedConservatively()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"WhisperFlow is fast. Open Router API is next."}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal("Wispr Flow is fast. OpenRouter API is next.", outcome.Text);
    }

    [Fact]
    public async Task AmbiguousProductWords_AreNotRewritten()
    {
        const string text = "The tailgate is open. I bought an open router for the shelf.";
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK,
            """{"choices":[{"message":{"content":"The tailgate is open. I bought an open router for the shelf."}}]}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.True(outcome.Success);
        Assert.Equal(text, outcome.Text);
    }

    [Fact]
    public async Task UserGlossary_ReachesTheSystemPrompt()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = new OpenRouterClient(
            () => "sk-or-v1-testkey000000000000",
            () => ["Kubernetes"],
            handler,
            TimeSpan.FromSeconds(5));

        await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        var payload = JsonNode.Parse(handler.Bodies[0])!;
        var system = payload["messages"]![0]!["content"]!.GetValue<string>();
        Assert.Contains("VOCABULARY", system);
        Assert.Contains("Kubernetes", system);
        Assert.Contains("never replace an unrelated word", system);
    }

    [Fact]
    public async Task ProviderErrorMessage_IsRedacted()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.BadRequest,
            """{"error":{"message":"bad request for sk-or-v1-abcdefghijklmnopqrstuv"}}"""));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.InvalidRequest, outcome.Error!.Code);
        Assert.DoesNotContain("sk-or-v1-abcdefghijklmnopqrstuv", outcome.Error.UserMessage);
    }

    [Fact]
    public async Task Timeout_IsReported()
    {
        var handler = new StubHandler(async (_, _, _, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return Json(HttpStatusCode.OK, SuccessBody);
        });
        using var client = CreateClient(handler, TimeSpan.FromMilliseconds(250));

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.Timeout, outcome.Error!.Code);
    }

    [Fact]
    public async Task Cancellation_IsReportedWithoutRetry()
    {
        var handler = new StubHandler(async (_, _, _, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return Json(HttpStatusCode.OK, SuccessBody);
        });
        using var client = CreateClient(handler);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, cts.Token);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.Cancelled, outcome.Error!.Code);
        Assert.Single(handler.Bodies);
    }

    [Fact]
    public async Task MissingKey_DoesNotCallNetwork()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = new OpenRouterClient(() => null, handler, TimeSpan.FromSeconds(5));

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.MissingKey, outcome.Error!.Code);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task UnverifiedModel_IsRejectedLocally()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[] { 1 }, "openai/gpt-audio-mini", FormattingModes.Natural, CancellationToken.None);

        Assert.False(outcome.Success);
        Assert.Equal(TranscriptionErrors.UnsupportedModel, outcome.Error!.Code);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task OversizeAudio_IsRejectedLocally()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);

        var outcome = await client.TranscribeAsync(new byte[(13 * 1024 * 1024)], OpenRouterCatalog.DefaultModelId, FormattingModes.Natural, CancellationToken.None);

        Assert.Equal(TranscriptionErrors.TooLarge, outcome.Error!.Code);
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task CheckKey_ReportsRemainingCredit()
    {
        var handler = new StubHandler((request, _, _) => request.Method == HttpMethod.Get
            ? Json(HttpStatusCode.OK, """{"data":{"label":"test","limit":3,"usage":0.5,"limit_remaining":2.5}}""")
            : Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);

        var result = await client.CheckKeyAsync(CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Contains("2.50", result.Message);
    }

    [Fact]
    public async Task FormattingMode_ReachesSystemPrompt()
    {
        var handler = new StubHandler((_, _, _) => Json(HttpStatusCode.OK, SuccessBody));
        using var client = CreateClient(handler);

        await client.TranscribeAsync(new byte[] { 1 }, OpenRouterCatalog.DefaultModelId, FormattingModes.Verbatim, CancellationToken.None);

        var payload = JsonNode.Parse(handler.Bodies[0])!;
        var system = payload["messages"]![0]!["content"]!.GetValue<string>();
        Assert.Contains("verbatim", system, StringComparison.OrdinalIgnoreCase);
    }

    private static OpenRouterClient CreateClient(StubHandler handler, TimeSpan? timeout = null) =>
        new(() => "sk-or-v1-testkey000000000000", handler, timeout ?? TimeSpan.FromSeconds(5));

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, int, CancellationToken, Task<HttpResponseMessage>> _responder;
        private int _call;

        public StubHandler(Func<HttpRequestMessage, string, int, HttpResponseMessage> responder)
        {
            _responder = (request, body, call, _) => Task.FromResult(responder(request, body, call));
        }

        public StubHandler(Func<HttpRequestMessage, string, int, Task<HttpResponseMessage>> responder)
        {
            _responder = (request, body, call, _) => responder(request, body, call);
        }

        public StubHandler(Func<HttpRequestMessage, string, int, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        public List<string> Bodies { get; } = [];

        public List<AuthenticationHeaderValue?> Authorizations { get; } = [];

        public List<string?> Titles { get; } = [];

        public List<Uri?> Uris { get; } = [];

        public List<HttpMethod> Methods { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies.Add(body);
            Uris.Add(request.RequestUri);
            Methods.Add(request.Method);
            Authorizations.Add(request.Headers.Authorization);
            Titles.Add(request.Headers.TryGetValues("X-Title", out var values) ? values.FirstOrDefault() : null);

            var call = Interlocked.Increment(ref _call) - 1;
            return await _responder(request, body, call, cancellationToken);
        }
    }
}
