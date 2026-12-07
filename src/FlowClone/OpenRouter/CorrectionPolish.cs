using System.Text.RegularExpressions;

namespace FlowClone.OpenRouter;

/// <summary>
/// Conservative cleanup for an explicit correction the model left in place.
/// It only fires on a sentence with a comma-introduced marker and a common verb
/// or connector immediately before the retracted phrase. Apologies such as
/// "I am sorry, I forgot" are not rewritten.
/// </summary>
public static class CorrectionPolish
{
    private static readonly Regex Correction = new(
        @"^(?<prefix>.*)(?<delimiter>[,;]|\b(?:and|but|that|which|who|use|used|using|have|has|had|with|can|could|should|would|will|is|are|was|were|do|does|did|bought|buy|send|sent|book|booked|schedule|scheduled|take|took|want|wanted|need|needed|said|say|think|thought)\b)\s*" +
        @"(?<retracted>[^,;.!?]{1,120}?),\s*(?<marker>sorry|I mean|no,?\s*wait),?\s*(?<corrected>[^,;.!?]{1,120}?)(?<suffix>.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Apply(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text ?? string.Empty;
        }

        if (!text.Contains("sorry", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("I mean", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("no wait", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        var pieces = Regex.Split(text, @"(?<=[.!?])(\s+)", RegexOptions.CultureInvariant);
        for (var index = 0; index < pieces.Length; index += 2)
        {
            pieces[index] = Correction.Replace(pieces[index], match =>
            {
                var retracted = match.Groups["retracted"].Value.Trim();
                if (retracted.Equals("sorry", StringComparison.OrdinalIgnoreCase))
                {
                    return match.Value;
                }

                var prefix = match.Groups["prefix"].Value;
                var delimiter = match.Groups["delimiter"].Value;
                var corrected = match.Groups["corrected"].Value.Trim();
                var suffix = match.Groups["suffix"].Value;
                return prefix + delimiter + " " + corrected + suffix;
            });
        }

        return string.Concat(pieces);
    }
}
