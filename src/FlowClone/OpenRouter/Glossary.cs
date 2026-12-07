namespace FlowClone.OpenRouter;

/// <summary>
/// Small built-in product/technical vocabulary plus optional user terms. User terms
/// are hints for the model only; they are never substituted into output blindly.
/// </summary>
public static class Glossary
{
    public const int UserTermLimit = 50;
    public const int TotalTermLimit = 60;
    public const int TermLengthLimit = 64;

    /// <summary>Product and technical names relevant to this app, not personal terms.</summary>
    public static IReadOnlyList<string> BuiltInTerms { get; } =
    [
        "FlowClone",
        "Wispr Flow",
        "OpenRouter",
        "DeepSeek",
        "Tailscale",
        "Gemini",
    ];

    public static IReadOnlyList<string> Normalize(IEnumerable<string>? terms)
    {
        var result = new List<string>();
        if (terms is null)
        {
            return result;
        }

        foreach (var raw in terms)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var cleaned = new string(raw.Where(character => !char.IsControl(character)).ToArray()).Trim();
            if (cleaned.Length == 0)
            {
                continue;
            }

            if (cleaned.Length > TermLengthLimit)
            {
                cleaned = cleaned[..TermLengthLimit].TrimEnd();
            }

            if (result.Any(existing => string.Equals(existing, cleaned, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            result.Add(cleaned);
            if (result.Count >= UserTermLimit)
            {
                break;
            }
        }

        return result;
    }

    public static IReadOnlyList<string> BuildEffectiveTerms(IEnumerable<string>? userTerms)
    {
        var result = new List<string>(BuiltInTerms);
        foreach (var term in Normalize(userTerms))
        {
            if (!result.Any(existing => string.Equals(existing, term, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(term);
            }

            if (result.Count >= TotalTermLimit)
            {
                break;
            }
        }

        return result;
    }

    public static string BuildPromptSection(IReadOnlyList<string> terms)
    {
        if (terms.Count == 0)
        {
            return string.Empty;
        }

        return "VOCABULARY (preferred spellings; use a term only when the audio clearly refers to it, and never replace an unrelated word): "
            + string.Join(", ", terms);
    }
}
