using FlowClone.Insertion;

namespace FlowClone.Tests;

public class TargetMatcherTests
{
    private static ForegroundTarget Target(nint window = 100, nint focus = 200, uint pid = 42, bool own = false) =>
        new(window, pid, "notepad", focus, own);

    [Fact]
    public void SameTarget_IsAllowed()
    {
        var target = Target();
        Assert.Equal(InsertionBlockReason.None, TargetMatcher.Validate(target, target, isPasswordField: false));
    }

    [Fact]
    public void DifferentWindow_IsRejected()
    {
        var reason = TargetMatcher.Validate(Target(), Target(window: 101), false);
        Assert.Equal(InsertionBlockReason.FocusChanged, reason);
    }

    [Fact]
    public void DifferentProcess_IsRejected()
    {
        var reason = TargetMatcher.Validate(Target(), Target(pid: 43), false);
        Assert.Equal(InsertionBlockReason.FocusChanged, reason);
    }

    [Fact]
    public void ChangedFocusWidget_IsRejected()
    {
        var reason = TargetMatcher.Validate(Target(), Target(focus: 201), false);
        Assert.Equal(InsertionBlockReason.FocusChanged, reason);
    }

    [Fact]
    public void UnknownFocusHandle_IsStillAllowed()
    {
        var reason = TargetMatcher.Validate(Target(focus: 0), Target(focus: 0), false);
        Assert.Equal(InsertionBlockReason.None, reason);
    }

    [Fact]
    public void OwnProcess_IsRejected()
    {
        var reason = TargetMatcher.Validate(Target(), Target(own: true), false);
        Assert.Equal(InsertionBlockReason.FocusChanged, reason);
    }

    [Fact]
    public void PasswordField_IsRejected()
    {
        var reason = TargetMatcher.Validate(Target(), Target(), isPasswordField: true);
        Assert.Equal(InsertionBlockReason.SecureField, reason);
    }

    [Fact]
    public void MissingTarget_IsRejected()
    {
        Assert.Equal(InsertionBlockReason.NoTarget, TargetMatcher.Validate(null, Target(), false));
        Assert.Equal(InsertionBlockReason.NoTarget, TargetMatcher.Validate(Target(), null, false));
    }
}
