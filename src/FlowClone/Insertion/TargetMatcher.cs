namespace FlowClone.Insertion;

public enum InsertionBlockReason
{
    None,
    NoTarget,
    FocusChanged,
    SecureField,
}

/// <summary>Pure focus/secure-field policy, unit tested without OS interaction.</summary>
public static class TargetMatcher
{
    public static InsertionBlockReason Validate(
        ForegroundTarget? captured,
        ForegroundTarget? current,
        bool isPasswordField)
    {
        if (captured is null || current is null)
        {
            return InsertionBlockReason.NoTarget;
        }

        if (current.IsOwnProcess)
        {
            return InsertionBlockReason.FocusChanged;
        }

        if (current.ProcessId != captured.ProcessId || current.WindowHandle != captured.WindowHandle)
        {
            return InsertionBlockReason.FocusChanged;
        }

        if (captured.FocusHandle != nint.Zero &&
            current.FocusHandle != nint.Zero &&
            captured.FocusHandle != current.FocusHandle)
        {
            return InsertionBlockReason.FocusChanged;
        }

        if (ForegroundTarget.RootOf(captured.WindowHandle) != ForegroundTarget.RootOf(current.WindowHandle))
        {
            return InsertionBlockReason.FocusChanged;
        }

        return isPasswordField ? InsertionBlockReason.SecureField : InsertionBlockReason.None;
    }
}
