namespace FlowClone.OpenRouter;

public static class TranscriptionErrors
{
    public const string MissingKey = "missing_key";
    public const string InvalidKey = "invalid_key";
    public const string InsufficientCredits = "insufficient_credits";
    public const string RateLimited = "rate_limited";
    public const string ModelUnavailable = "model_unavailable";
    public const string InvalidRequest = "invalid_request";
    public const string ServerError = "server_error";
    public const string Timeout = "timeout";
    public const string Network = "network";
    public const string Cancelled = "cancelled";
    public const string NoSpeech = "no_speech";
    public const string UnsupportedModel = "unsupported_model";
    public const string TooLarge = "too_large";
    public const string Unknown = "unknown";
}

public sealed record TranscriptionError(string Code, string UserMessage, bool Retryable);

public sealed record TranscriptionOutcome(
    bool Success,
    string? Text,
    TranscriptionError? Error,
    int? StatusCode,
    decimal? CostUsd,
    int PromptTokens,
    int CompletionTokens,
    int AudioTokens,
    TimeSpan Elapsed)
{
    public static TranscriptionOutcome Ok(
        string text,
        int? statusCode,
        decimal? costUsd,
        int promptTokens,
        int completionTokens,
        int audioTokens,
        TimeSpan elapsed) =>
        new(true, text, null, statusCode, costUsd, promptTokens, completionTokens, audioTokens, elapsed);

    public static TranscriptionOutcome Fail(TranscriptionError error, TimeSpan elapsed, int? statusCode = null) =>
        new(false, null, error, statusCode, null, 0, 0, 0, elapsed);
}

public sealed record KeyCheckResult(bool Ok, string Message, decimal? LimitRemaining, decimal? Usage);

public interface ITranscriptionClient
{
    Task<TranscriptionOutcome> TranscribeAsync(
        ReadOnlyMemory<byte> wav,
        string modelId,
        string formattingMode,
        CancellationToken cancellationToken);

    Task<KeyCheckResult> CheckKeyAsync(CancellationToken cancellationToken);

    /// <summary>Best-effort connection warm-up; implementations may no-op.</summary>
    Task WarmUpAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
