using System.Text.RegularExpressions;

namespace FlowClone.Diagnostics;

/// <summary>
/// Redacts credentials from any string before it can reach a log or the UI.
/// </summary>
public static partial class Sanitizer
{
    [GeneratedRegex(@"sk-or-v1-[A-Za-z0-9_\-]{8,}", RegexOptions.CultureInvariant)]
    private static partial Regex OpenRouterKeyRegex();

    [GeneratedRegex(@"sk-[A-Za-z0-9_\-]{16,}", RegexOptions.CultureInvariant)]
    private static partial Regex GenericKeyRegex();

    [GeneratedRegex(@"(?i)(bearer)\s+[A-Za-z0-9_\.\-]{8,}", RegexOptions.CultureInvariant)]
    private static partial Regex BearerRegex();

    [GeneratedRegex(@"(?i)(""(?:api_?key|authorization)""\s*:\s*"")[^""]*("")", RegexOptions.CultureInvariant)]
    private static partial Regex JsonSecretRegex();

    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var result = OpenRouterKeyRegex().Replace(value, "sk-or-v1-***");
        result = GenericKeyRegex().Replace(result, "sk-***");
        result = BearerRegex().Replace(result, "$1 ***");
        result = JsonSecretRegex().Replace(result, "$1***$2");
        return result;
    }
}
