using System.Text.RegularExpressions;

namespace FlowClone.OpenRouter;

/// <summary>
/// Conservative fallback for long, unparagraphised output. It only inserts a
/// paragraph break before a strong topic-shift marker, only when the text has
/// no paragraph breaks already and at least three sentences. It never changes
/// words. This complements the model instruction; it does not replace it.
/// </summary>
public static class ParagraphPolish
{
    private static readonly Regex TopicShift = new(
        @"(?<=[.!?])(\s+)(?=(?:For example|Currently|I'm thinking|I am thinking|What do you think|Can you also|Instead of|The idea here|However)\b)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SentenceEnd = new(
        @"[.!?]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Apply(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Contains("\n\n", StringComparison.Ordinal) ||
            text.Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            return text ?? string.Empty;
        }

        if (SentenceEnd.Matches(text).Count < 3)
        {
            return text;
        }

        return TopicShift.Replace(text, "\r\n\r\n");
    }
}
