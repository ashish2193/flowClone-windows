using System.Text.RegularExpressions;

namespace FlowClone.OpenRouter;

/// <summary>
/// Conservative post-processing for a few unique product-name confusions.
/// Replacement happens per sentence and only when the sentence supplies product
/// context; ordinary words (for example "tailgate" or "flow control") are untouched.
/// User glossary terms are deliberately not auto-replaced.
/// </summary>
public static class GlossaryCorrector
{
    private static readonly Regex AppContext = new(
        @"\b(app|application|dictation|bubble|overlay|desktop|android|windows|wispr|flowclone|ui)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AiContext = new(
        @"\b(api|model|provider|key|openrouter|endpoint|request|llm|ai)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex DeepSeekContext = new(
        @"\b(model|api|openrouter|gemini|flash|reasoning|llm|token|provider)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Rule[] Rules =
    [
        new(
            new Regex(@"(?<![\w-])whisper\s*flow(?![\w-])", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            "Wispr Flow",
            Context: null),
        new(
            new Regex(@"(?<![\w-])(?:flow\s*cone|flowcone|flow\s*clone)(?![\w-])", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            "FlowClone",
            AppContext),
        new(
            new Regex(@"(?<![\w-])open\s+router(?![\w-])", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            "OpenRouter",
            AiContext),
        new(
            new Regex(@"(?<![\w-])deep\s+seek(?![\w-])", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            "DeepSeek",
            DeepSeekContext),
    ];

    public static string Apply(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        // Keep sentence separators (including paragraph breaks) exactly as produced.
        var parts = Regex.Split(text, @"(?<=[.!?])(\s+)", RegexOptions.CultureInvariant);
        for (var index = 0; index < parts.Length; index += 2)
        {
            var sentence = parts[index];
            foreach (var rule in Rules)
            {
                if (rule.Context is null || rule.Context.IsMatch(sentence))
                {
                    sentence = rule.Pattern.Replace(sentence, rule.Replacement);
                }
            }

            parts[index] = sentence;
        }

        return string.Concat(parts);
    }

    private sealed record Rule(Regex Pattern, string Replacement, Regex? Context);
}
