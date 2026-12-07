using FlowClone.OpenRouter;

namespace FlowClone.Tests;

public class DictationPromptsTests
{
    [Fact]
    public void BasePrompt_ForbidsSummarisingAndAddsOnlyFinalText()
    {
        var prompt = DictationPrompts.BuildSystemPrompt(FormattingModes.Natural);

        Assert.Contains("Never summarise", prompt);
        Assert.Contains("Output only the final dictated text", prompt);
        Assert.Contains("Correction rule", prompt);
        Assert.Contains("Never keep both", prompt);
        Assert.Contains("never copy, quote or paraphrase", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("code-switching", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("empty response", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(FormattingModes.Natural, "natural writing")]
    [InlineData(FormattingModes.Professional, "professional")]
    [InlineData(FormattingModes.Email, "email body")]
    [InlineData(FormattingModes.Notes, "concise notes")]
    [InlineData(FormattingModes.Verbatim, "verbatim")]
    public void FormattingMode_AddsSpecificStyle(string mode, string expected)
    {
        var prompt = DictationPrompts.BuildSystemPrompt(mode);
        Assert.Contains(expected, prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Prompt_ContainsEnumerationAndBulletRules()
    {
        var prompt = DictationPrompts.BuildSystemPrompt(FormattingModes.Natural);

        Assert.Contains("firstly / secondly / thirdly", prompt);
        Assert.Contains("first one / second one / third one", prompt);
        Assert.Contains("another point / additionally / finally", prompt);
        Assert.Contains("Never promote item 1", prompt);
        Assert.Contains("Never number an unnumbered collection", prompt);
        Assert.Contains("Another point is that", prompt);
        Assert.Contains("Additionally,", prompt);
        Assert.Contains("Use \"-\" bullets", prompt);
        Assert.Contains("Do not turn ordinary prose into a list", prompt);
        Assert.Contains("rather than \"till\"", prompt);
        Assert.Contains("discuss about", prompt);
    }

    [Fact]
    public void Prompt_ContainsRound1CollectionGrammarCorrectionAndUnclearRules()
    {
        var prompt = DictationPrompts.BuildSystemPrompt(FormattingModes.Natural);

        Assert.Contains("a few things", prompt);
        Assert.Contains("some things I want to do", prompt);
        Assert.Contains("here is what I want to cover", prompt);
        Assert.Contains("Do not bullet ordinary prose", prompt);
        Assert.Contains("Start a new paragraph", prompt);
        Assert.Contains("a AI", prompt);
        Assert.Contains("most of the times", prompt);
        Assert.Contains("did workout", prompt);
        Assert.Contains("a transcription", prompt);
        Assert.Contains("sorry", prompt);
        Assert.Contains("no, wait", prompt);
        Assert.Contains("garbled", prompt);
        Assert.Contains("partial transcription is better than a confident invention", prompt);
        Assert.Contains("incomplete sentence", prompt);
        Assert.Contains("immediately restarts", prompt);
        Assert.Contains("three or more distinct ideas", prompt);
        Assert.Contains("one of the difference", prompt);
        Assert.Contains("immediately repeated by accident", prompt);
        Assert.Contains("never replace an unrelated word", prompt);
        Assert.Contains("do not add articles or words merely to sound formal", prompt);
    }

    [Fact]
    public void GlossaryTerms_AreAppendedToNaturalAndVerbatimPrompts()
    {
        var natural = DictationPrompts.BuildSystemPrompt(FormattingModes.Natural, ["Kubernetes", "AQI"]);
        Assert.Contains("Kubernetes", natural);
        Assert.Contains("AQI", natural);
        Assert.Contains("VOCABULARY", natural);

        var verbatim = DictationPrompts.BuildSystemPrompt(FormattingModes.Verbatim, ["Kubernetes"]);
        Assert.Contains("Kubernetes", verbatim);
        Assert.Contains("Mode override: verbatim", verbatim);
        Assert.Contains("Do not convert speech into numbered lists", verbatim);
    }

    [Fact]
    public void VerbatimMode_OverridesStructuralListFormatting()
    {
        var prompt = DictationPrompts.BuildSystemPrompt(FormattingModes.Verbatim);

        Assert.Contains("Mode override: verbatim", prompt);
        Assert.Contains("Do not convert speech into numbered lists", prompt);
        Assert.DoesNotContain("Structure rules", prompt);
        Assert.DoesNotContain("Do not turn ordinary prose into a list", prompt);
        Assert.Contains("Do not correct grammar", prompt);
    }

    [Fact]
    public void UnknownMode_FallsBackToNatural()
    {
        var prompt = DictationPrompts.BuildSystemPrompt("Shouty");
        Assert.Contains("natural writing", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Catalog_OnlyContainsVerifiedModels()
    {
        Assert.NotEmpty(OpenRouterCatalog.AudioModels);
        Assert.True(OpenRouterCatalog.IsVerified(OpenRouterCatalog.DefaultModelId));
        foreach (var model in OpenRouterCatalog.AudioModels)
        {
            Assert.True(OpenRouterCatalog.IsVerified(model.Id));
            Assert.False(string.IsNullOrWhiteSpace(model.DisplayName));
        }
    }
}
