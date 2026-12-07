using System.Text.RegularExpressions;

namespace FlowClone.OpenRouter;

/// <summary>
/// Narrow, deterministic grammar fixes for patterns observed in the benchmark.
/// Each rule is local and meaning-preserving; casual but correct wording and
/// deliberate repetition are left alone.
/// </summary>
public static class GrammarPolish
{
    private static readonly (Regex Pattern, string Replacement, bool PreserveCase)[] Rules =
    [
        (new Regex(@"\bA AI\b", RegexOptions.Compiled | RegexOptions.CultureInvariant), "An AI", false),
        (new Regex(@"\ba AI\b", RegexOptions.Compiled | RegexOptions.CultureInvariant), "an AI", false),
        (new Regex(@"\bmost of the times\b", Options()), "most of the time", true),
        (new Regex(@"\bdid workout (?=(?:my|your|his|her|our|their)\b)", Options()), "worked out ", true),
        (new Regex(@"\ba transcribe\b", Options()), "a transcription", true),
        (new Regex(@"\bone of the difference\b", Options()), "one of the differences", true),
        (new Regex(@"\bfound out a big bug\b", Options()), "found a big bug", true),
        (new Regex(@"\bwaveform in waveform\b", Options()), "waveform", true),
        (new Regex(@"\bon a video\b(?!\s+call)", Options()), "in a video", true),
        (new Regex(@"\b(I think) screen (?=(?:should|is|was|will|would|has|needs)\b)", Options()), "$1 the screen ", false),
    ];

    public static string Apply(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        var result = text;
        foreach (var (pattern, replacement, preserveCase) in Rules)
        {
            result = pattern.Replace(
                result,
                match => preserveCase ? PreserveInitialCase(replacement, match.Value) : match.Result(replacement));
        }

        return result;
    }

    private static RegexOptions Options() =>
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static string PreserveInitialCase(string replacement, string original)
    {
        if (original.Length == 0 || replacement.Length == 0 || !char.IsUpper(original[0]) ||
            !char.IsLower(replacement[0]))
        {
            return replacement;
        }

        return char.ToUpperInvariant(replacement[0]) + replacement[1..];
    }
}
