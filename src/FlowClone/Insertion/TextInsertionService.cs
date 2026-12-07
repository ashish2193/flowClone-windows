using System.Runtime.InteropServices;
using System.Windows;
using FlowClone.Diagnostics;
using FlowClone.Interop;
using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;
using DataObject = System.Windows.DataObject;
using DataFormats = System.Windows.DataFormats;
using IDataObject = System.Windows.IDataObject;

namespace FlowClone.Insertion;

public enum InsertionResult
{
    Inserted,
    FocusChanged,
    SecureField,
    ClipboardUnavailable,
    PasteFailed,
    NoText,
}

public sealed record InsertionOutcome(InsertionResult Result, string? Message)
{
    public bool Success => Result == InsertionResult.Inserted;
}

/// <summary>
/// Unicode-safe clipboard + Ctrl+V insertion. Never presses Enter, never pastes
/// into a different window than the one captured at recording start.
/// </summary>
public sealed class TextInsertionService
{
    private static readonly TimeSpan AutomationTimeout = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan ClipboardRetryDelay = TimeSpan.FromMilliseconds(35);

    private readonly Func<bool>? _modifiersDown;
    private readonly Action? _releaseHotkey;

    public TextInsertionService(Func<bool>? modifiersDown = null, Action? releaseHotkey = null)
    {
        _modifiersDown = modifiersDown;
        _releaseHotkey = releaseHotkey;
    }

    public async Task<InsertionOutcome> InsertAsync(string text, ForegroundTarget target)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new InsertionOutcome(InsertionResult.NoText, "There is no text to insert.");
        }

        if (!OnUiThread())
        {
            var operation = Application.Current!.Dispatcher.InvokeAsync(() => InsertAsync(text, target));
            return await (await operation);
        }

        var before = ForegroundTarget.Capture();
        var focus = await SecureFieldDetector
            .ProbeFocusedAsync(AutomationTimeout)
            .ConfigureAwait(true);

        var password = focus?.IsPassword == true ||
            (focus is null && SecureFieldDetector.HasPasswordStyle(before?.FocusHandle ?? target.FocusHandle));

        SafeLog.Info(
            $"Insertion target focus: {focus?.ControlType ?? "unknown"} " +
            $"(value pattern={focus?.HasValue == true}).");

        var reason = TargetMatcher.Validate(target, before, password);
        if (reason != InsertionBlockReason.None)
        {
            SafeLog.Info($"Insertion blocked: {reason}.");
            return new InsertionOutcome(Map(reason), MessageFor(reason));
        }

        if (!await WaitForModifiersReleasedAsync().ConfigureAwait(true))
        {
            SafeLog.Warn("Insertion deferred because modifier keys were still held.");
            return new InsertionOutcome(
                InsertionResult.PasteFailed,
                "Modifier keys are still held. Release them and use Copy.");
        }

        // The hook suppresses the hotkey key-up, so Windows may still think a bare
        // Alt is held even though the user released it. Clear that state before
        // sending Ctrl+V, otherwise the target sees Ctrl+Alt+V and inserts nothing.
        _releaseHotkey?.Invoke();

        var backup = TryGetClipboardSnapshot();
        if (!await SetClipboardAsync(text).ConfigureAwait(true))
        {
            return new InsertionOutcome(InsertionResult.ClipboardUnavailable, "The clipboard is busy. Use Copy to try again.");
        }

        var after = ForegroundTarget.Capture();
        var afterReason = TargetMatcher.Validate(target, after, isPasswordField: false);
        if (afterReason != InsertionBlockReason.None)
        {
            _ = RestoreClipboardAsync(backup, text);
            return new InsertionOutcome(Map(afterReason), MessageFor(afterReason));
        }

        if (!SendPaste())
        {
            _ = RestoreClipboardAsync(backup, text);
            return new InsertionOutcome(InsertionResult.PasteFailed, "Windows blocked the paste. Use Copy instead.");
        }

        _ = RestoreClipboardAsync(backup, text);
        return new InsertionOutcome(InsertionResult.Inserted, null);
    }

    public async Task<bool> CopyToClipboardAsync(string text)
    {
        if (!OnUiThread())
        {
            var operation = Application.Current!.Dispatcher.InvokeAsync(() => CopyToClipboardAsync(text));
            return await (await operation);
        }

        return await SetClipboardAsync(text).ConfigureAwait(true);
    }

    private static bool OnUiThread() => Application.Current?.Dispatcher.CheckAccess() ?? true;

    private static async Task<bool> SetClipboardAsync(string text)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), copy: true);
                return true;
            }
            catch (Exception ex) when (ex is COMException or ExternalException or InvalidOperationException)
            {
                if (attempt == 5)
                {
                    SafeLog.Warn("Clipboard could not be written: " + ex.GetType().Name);
                    return false;
                }

                await Task.Delay(ClipboardRetryDelay).ConfigureAwait(true);
            }
        }

        return false;
    }

    private static object? TryGetClipboardSnapshot()
    {
        try
        {
            var source = Clipboard.GetDataObject();
            if (source is null)
            {
                return null;
            }

            // Copy every format eagerly: a live OLE reference becomes unusable once
            // the clipboard is replaced by our inserted text.
            var clone = new DataObject();
            foreach (var format in source.GetFormats(autoConvert: false))
            {
                if (string.IsNullOrWhiteSpace(format))
                {
                    continue;
                }

                try
                {
                    var value = source.GetData(format, autoConvert: false);
                    if (value is not null)
                    {
                        clone.SetData(format, value);
                    }
                }
                catch
                {
                    // Some formats cannot be copied; skip them.
                }
            }

            return clone.GetFormats(autoConvert: false).Length > 0 ? clone : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task RestoreClipboardAsync(object? backup, string insertedText)
    {
        try
        {
            // Long enough that a busy app has finished reading the paste.
            await Task.Delay(1000).ConfigureAwait(true);

            if (!Clipboard.ContainsText() || Clipboard.GetText() != insertedText)
            {
                // The clipboard no longer holds our text: the user copied something
                // else, so do not clobber it.
                return;
            }

            if (backup is IDataObject dataObject)
            {
                Clipboard.SetDataObject(dataObject, copy: true);
            }
            // With no snapshot, leave the transcript in the clipboard rather than
            // destroying whatever the user had.
        }
        catch
        {
            // Clipboard restoration is best effort.
        }
    }

    private async Task<bool> WaitForModifiersReleasedAsync()
    {
        // A chord hotkey (e.g. Ctrl+Shift+Space) is often still held when transcription
        // finishes; pasting while modifiers are down would become Ctrl+Shift+V.
        // Prefer the hook's own state: GetAsyncKeyState can keep reporting a
        // suppressed hotkey key as down after its key-up.
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var down = _modifiersDown?.Invoke() ?? AnyModifierDown();
            if (!down)
            {
                return true;
            }

            await Task.Delay(30).ConfigureAwait(true);
        }

        return false;
    }

    private static bool AnyModifierDown()
    {
        const int VK_LSHIFT = 0xA0;
        const int VK_RSHIFT = 0xA1;
        const int VK_LCONTROL = 0xA2;
        const int VK_RCONTROL = 0xA3;
        const int VK_LMENU = 0xA4;
        const int VK_RMENU = 0xA5;
        const int VK_LWIN = 0x5B;
        const int VK_RWIN = 0x5C;

        foreach (var key in new[] { VK_LSHIFT, VK_RSHIFT, VK_LCONTROL, VK_RCONTROL, VK_LMENU, VK_RMENU, VK_LWIN, VK_RWIN })
        {
            if ((GetAsyncKeyState(key) & 0x8000) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool SendPaste()
    {
        var size = Marshal.SizeOf<NativeMethods.Input>();
        var inputs = new NativeMethods.Input[4];

        inputs[0].Type = NativeMethods.INPUT_KEYBOARD;
        inputs[0].Data.Keyboard.VirtualKey = NativeMethods.VK_CONTROL;

        inputs[1].Type = NativeMethods.INPUT_KEYBOARD;
        inputs[1].Data.Keyboard.VirtualKey = NativeMethods.VK_V;

        inputs[2].Type = NativeMethods.INPUT_KEYBOARD;
        inputs[2].Data.Keyboard.VirtualKey = NativeMethods.VK_V;
        inputs[2].Data.Keyboard.Flags = NativeMethods.KEYEVENTF_KEYUP;

        inputs[3].Type = NativeMethods.INPUT_KEYBOARD;
        inputs[3].Data.Keyboard.VirtualKey = NativeMethods.VK_CONTROL;
        inputs[3].Data.Keyboard.Flags = NativeMethods.KEYEVENTF_KEYUP;

        var sent = NativeMethods.SendInput((uint)inputs.Length, inputs, size);
        if (sent == (uint)inputs.Length)
        {
            return true;
        }

        // A partial send could leave Ctrl logically down; release it explicitly.
        var release = new NativeMethods.Input[1];
        release[0].Type = NativeMethods.INPUT_KEYBOARD;
        release[0].Data.Keyboard.VirtualKey = NativeMethods.VK_CONTROL;
        release[0].Data.Keyboard.Flags = NativeMethods.KEYEVENTF_KEYUP;
        NativeMethods.SendInput(1, release, size);
        return false;
    }

    private static InsertionResult Map(InsertionBlockReason reason) => reason switch
    {
        InsertionBlockReason.FocusChanged => InsertionResult.FocusChanged,
        InsertionBlockReason.SecureField => InsertionResult.SecureField,
        InsertionBlockReason.NoTarget => InsertionResult.FocusChanged,
        _ => InsertionResult.PasteFailed,
    };

    private static string MessageFor(InsertionBlockReason reason) => reason switch
    {
        InsertionBlockReason.FocusChanged => "The target window changed, so the text was not inserted.",
        InsertionBlockReason.SecureField => "This looks like a password field, so the text was not inserted.",
        InsertionBlockReason.NoTarget => "No text field is focused.",
        _ => "The text could not be inserted.",
    };

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
