using System.Diagnostics;
using FlowClone.Interop;

namespace FlowClone.Insertion;

/// <summary>
/// The window that owned focus when recording started. Insertion is only allowed
/// if the same target still owns focus.
/// </summary>
public sealed record ForegroundTarget(
    nint WindowHandle,
    uint ProcessId,
    string ProcessName,
    nint FocusHandle,
    bool IsOwnProcess)
{
    public static ForegroundTarget? Capture()
    {
        var window = NativeMethods.GetForegroundWindow();
        if (window == nint.Zero)
        {
            return null;
        }

        NativeMethods.GetWindowThreadProcessId(window, out var processId);
        var threadId = NativeMethods.GetWindowThreadProcessId(window, out _);

        var focus = nint.Zero;
        var info = new NativeMethods.GuiThreadInfo
        {
            cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.GuiThreadInfo>(),
        };

        if (NativeMethods.GetGUIThreadInfo(threadId, ref info))
        {
            focus = info.hwndFocus != nint.Zero ? info.hwndFocus : info.hwndCaret;
        }

        return new ForegroundTarget(
            window,
            processId,
            ProcessNameOf(processId),
            focus,
            processId == (uint)Environment.ProcessId);
    }

    public static nint RootOf(nint window) =>
        window == nint.Zero ? nint.Zero : NativeMethods.GetAncestor(window, NativeMethods.GA_ROOT);

    private static string ProcessNameOf(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }
}
