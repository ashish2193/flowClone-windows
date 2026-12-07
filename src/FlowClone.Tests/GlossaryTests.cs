using FlowClone.OpenRouter;

namespace FlowClone.Tests;

public class GlossaryTests
{
    [Fact]
    public void Normalize_TrimsDeduplicatesAndCaps()
    {
        var longTerm = new string('x', Glossary.TermLengthLimit + 20);
        var terms = Glossary.Normalize([" FlowClone ", "flowclone", "Kubernetes", "", " ", longTerm]);

        Assert.Contains("FlowClone", terms);
        Assert.Contains("Kubernetes", terms);
        Assert.Equal(3, terms.Count);
        Assert.Equal(Glossary.TermLengthLimit, terms[2].Length);
    }

    [Fact]
    public void BuildEffectiveTerms_IncludesBuiltInsWithoutDuplicates()
    {
        var terms = Glossary.BuildEffectiveTerms(["Wispr Flow", "Kubernetes"]);

        Assert.Contains("FlowClone", terms);
        Assert.Contains("OpenRouter", terms);
        Assert.Contains("Kubernetes", terms);
        Assert.Single(terms, term => term.Equals("Wispr Flow", StringComparison.OrdinalIgnoreCase));
        Assert.True(terms.Count <= Glossary.TotalTermLimit);
    }

    [Fact]
    public void PromptSection_ContainsTheNoBlindReplacementGuardrail()
    {
        var section = Glossary.BuildPromptSection(Glossary.BuildEffectiveTerms(["Kubernetes"]));

        Assert.Contains("VOCABULARY", section);
        Assert.Contains("Kubernetes", section);
        Assert.Contains("never replace an unrelated word", section);
    }

    [Fact]
    public void Corrector_FixesWhisperFlow()
    {
        Assert.Equal("Wispr Flow is fast.", GlossaryCorrector.Apply("WhisperFlow is fast."));
        Assert.Equal("Wispr Flow application", GlossaryCorrector.Apply("whisper flow application"));
    }

    [Fact]
    public void Corrector_FixesFlowConeOnlyWithProductContext()
    {
        Assert.Equal(
            "The FlowClone application is open.",
            GlossaryCorrector.Apply("The Flow Cone application is open."));

        Assert.Equal(
            "A flow cone on the road.",
            GlossaryCorrector.Apply("A flow cone on the road."));
    }

    [Fact]
    public void Corrector_FixesOpenRouterOnlyWithProductContext()
    {
        Assert.Equal(
            "Use the OpenRouter API key.",
            GlossaryCorrector.Apply("Use the Open Router API key."));

        Assert.Equal(
            "I bought an open router for the shelf.",
            GlossaryCorrector.Apply("I bought an open router for the shelf."));
    }

    [Fact]
    public void Corrector_FixesDeepSeekOnlyWithModelContext()
    {
        Assert.Equal(
            "The DeepSeek model is fast.",
            GlossaryCorrector.Apply("The Deep Seek model is fast."));

        Assert.Equal(
            "We deep seek answers.",
            GlossaryCorrector.Apply("We deep seek answers."));
    }

    [Fact]
    public void Corrector_LeavesUnrelatedWordsAlone()
    {
        const string text = "The tailgate is open; check the flow control.";
        Assert.Equal(text, GlossaryCorrector.Apply(text));
    }

    [Fact]
    public void Corrector_PreservesParagraphSeparators()
    {
        var text = "WhisperFlow is fast.\r\n\r\nOpen Router API works.";
        Assert.Equal("Wispr Flow is fast.\r\n\r\nOpenRouter API works.", GlossaryCorrector.Apply(text));
    }

    [Fact]
    public void UserTerms_ArePromptHintsButNotAutoReplaced()
    {
        const string text = "Kubernetees is useful.";
        Assert.Equal(text, GlossaryCorrector.Apply(text));
    }
}
