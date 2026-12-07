namespace FlowClone.OpenRouter;

public sealed record AudioModelInfo(string Id, string DisplayName, string Note)
{
    public override string ToString() => DisplayName;
}

/// <summary>
/// Only models whose audio-input modality was verified against the OpenRouter
/// Models API (2026-11-04) are listed here.
/// </summary>
public static class OpenRouterCatalog
{
    public const string DefaultModelId = "google/gemini-3.1-flash-lite";

    public static IReadOnlyList<AudioModelInfo> AudioModels { get; } =
    [
        new(DefaultModelId, "Gemini 3.1 Flash Lite", "Fast, low cost, 1M context"),
        new("google/gemini-3.5-flash-lite", "Gemini 3.5 Flash Lite", "Newer, cheaper audio tokens"),
    ];

    public static bool IsVerified(string? modelId) =>
        !string.IsNullOrWhiteSpace(modelId) &&
        AudioModels.Any(model => string.Equals(model.Id, modelId.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string DisplayName(string modelId) =>
        AudioModels.FirstOrDefault(model => string.Equals(model.Id, modelId, StringComparison.OrdinalIgnoreCase))?.DisplayName
        ?? modelId;
}

public static class FormattingModes
{
    public const string Natural = "Natural";
    public const string Professional = "Professional";
    public const string Email = "Email";
    public const string Notes = "Notes";
    public const string Verbatim = "Verbatim";

    public static IReadOnlyList<string> All { get; } =
        [Natural, Professional, Email, Notes, Verbatim];
}
