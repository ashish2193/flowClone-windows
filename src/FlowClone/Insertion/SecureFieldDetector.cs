using System.Windows.Automation;
using FlowClone.Interop;

namespace FlowClone.Insertion;

/// <summary>Snapshot of the element that currently has keyboard focus.</summary>
public sealed record FocusedElementInfo(
    int ProcessId,
    string ControlType,
    bool IsPassword,
    bool HasValue);

public static class SecureFieldDetector
{
    /// <summary>
    /// Probes the focused UI Automation element on a background thread. Browser
    /// password boxes are not detectable through the window class, so the
    /// focused element is the reliable place to check.
    /// </summary>
    public static async Task<FocusedElementInfo?> ProbeFocusedAsync(TimeSpan timeout)
    {
        try
        {
            var probe = Task.Run(ProbeFocused);
            return await probe.WaitAsync(timeout).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch
        {
            return null;
        }
    }

    public static FocusedElementInfo? ProbeFocused()
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element is null)
            {
                return null;
            }

            var current = element.Current;
            var hasValue = element.TryGetCurrentPattern(ValuePattern.Pattern, out _);

            return new FocusedElementInfo(
                current.ProcessId,
                current.ControlType.ProgrammaticName,
                current.IsPassword,
                hasValue);
        }
        catch
        {
            return null;
        }
    }

    public static bool HasPasswordStyle(nint windowHandle)
    {
        if (windowHandle == nint.Zero)
        {
            return false;
        }

        try
        {
            var buffer = new char[64];
            var length = NativeMethods.GetClassName(windowHandle, buffer, buffer.Length);
            if (length <= 0)
            {
                return false;
            }

            var className = new string(buffer, 0, length);
            if (!className.Equals("Edit", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var style = NativeMethods.GetWindowLong(windowHandle, NativeMethods.GWL_STYLE);
            return (style & NativeMethods.ES_PASSWORD) != 0;
        }
        catch
        {
            return false;
        }
    }
}
