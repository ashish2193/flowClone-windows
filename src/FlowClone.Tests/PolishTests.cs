using FlowClone.OpenRouter;

namespace FlowClone.Tests;

public class GrammarPolishTests
{
    [Theory]
    [InlineData("I did workout my chest.", "I worked out my chest.")]
    [InlineData("This is a transcribe tool.", "This is a transcription tool.")]
    [InlineData("One of the difference matters.", "One of the differences matters.")]
    [InlineData("I found out a big bug.", "I found a big bug.")]
    [InlineData("I recorded it on a video.", "I recorded it in a video.")]
    [InlineData("I think screen should be bigger.", "I think the screen should be bigger.")]
    [InlineData("Most of the times it works.", "Most of the time it works.")]
    [InlineData("A AI product manager needs this.", "An AI product manager needs this.")]
    public void FixesObservedGrammarPatterns(string input, string expected)
    {
        Assert.Equal(expected, GrammarPolish.Apply(input));
    }

    [Theory]
    [InlineData("I did workout planning.")]
    [InlineData("Join the video call on a video call.")]
    [InlineData("I think screen time matters.")]
    [InlineData("The tailgate is open.")]
    public void LeavesUnrelatedOrCorrectTextAlone(string input)
    {
        Assert.Equal(input, GrammarPolish.Apply(input));
    }
}

public class CorrectionPolishTests
{
    [Fact]
    public void RemovesRetractedPhraseBeforeSorry()
    {
        const string input = "I can use one of the APIs from OpenRouter, sorry, one of the models from OpenRouter API that supports it.";
        Assert.Equal(
            "I can use one of the models from OpenRouter API that supports it.",
            CorrectionPolish.Apply(input));
    }

    [Fact]
    public void HandlesTextToSpeechCorrection()
    {
        const string input = "which have text-to-speech, sorry, speech-to-text kind of capability";
        Assert.Equal("which have speech-to-text kind of capability", CorrectionPolish.Apply(input));
    }

    [Fact]
    public void DoesNotRewriteAnApology()
    {
        const string input = "I am sorry, I forgot the file.";
        Assert.Equal(input, CorrectionPolish.Apply(input));
    }

    [Fact]
    public void HandlesSimpleNounCorrection()
    {
        Assert.Equal("I bought a blue car.", CorrectionPolish.Apply("I bought a red car, sorry, a blue car."));
    }
}

public class ParagraphPolishTests
{
    [Fact]
    public void InsertsParagraphBeforeStrongTopicShift()
    {
        const string input = "The report must be deep. It should be clear. It should be readable. For example, use concrete examples. It should be useful.";

        var result = ParagraphPolish.Apply(input);

        Assert.Contains("readable.\r\n\r\nFor example", result);
    }

    [Fact]
    public void DoesNotSplitShortText()
    {
        const string input = "The build passed. For example, tests ran.";
        Assert.Equal(input, ParagraphPolish.Apply(input));
    }

    [Fact]
    public void DoesNotSplitExistingParagraphs()
    {
        const string input = "First paragraph.\r\n\r\nSecond paragraph. For example, this stays.";
        Assert.Equal(input, ParagraphPolish.Apply(input));
    }

    [Fact]
    public void DoesNotSplitWithoutATopicShiftMarker()
    {
        const string input = "When I press the button, it expands. It keeps expanding. The window is too big.";
        Assert.Equal(input, ParagraphPolish.Apply(input));
    }

    [Fact]
    public void SplitsAtMoreThanOneMarker()
    {
        const string input = "The app is slow. The audio goes to the laptop. Currently it is routed through the laptop. I'm thinking of a direct call. What do you think?";

        var result = ParagraphPolish.Apply(input);

        Assert.Contains("laptop.\r\n\r\nCurrently", result);
        Assert.Contains("laptop.\r\n\r\nI'm thinking", result);
        Assert.Contains("call.\r\n\r\nWhat do you think", result);
    }
}
