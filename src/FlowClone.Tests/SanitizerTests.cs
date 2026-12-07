using FlowClone.Diagnostics;

namespace FlowClone.Tests;

public class SanitizerTests
{
    [Fact]
    public void RedactsOpenRouterKeys()
    {
        var text = Sanitizer.Redact("request failed for sk-or-v1-0123456789abcdef0123456789abcdef");
        Assert.DoesNotContain("0123456789abcdef", text);
        Assert.Contains("sk-or-v1-***", text);
    }

    [Fact]
    public void RedactsBearerTokens()
    {
        var text = Sanitizer.Redact("Authorization: Bearer abcdef1234567890abcdef");
        Assert.DoesNotContain("abcdef1234567890abcdef", text);
    }

    [Fact]
    public void RedactsJsonAuthorizationFields()
    {
        var text = Sanitizer.Redact("""{"authorization":"secret-value","other":1}""");
        Assert.DoesNotContain("secret-value", text);
    }

    [Fact]
    public void LeavesOrdinaryTextAlone()
    {
        const string message = "Recording stopped: 3.2s, peak -12 dBFS.";
        Assert.Equal(message, Sanitizer.Redact(message));
    }
}
