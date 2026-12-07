using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;
using FlowClone.Diagnostics;
using FlowClone.Interop;

namespace FlowClone.Hotkeys;

/// <summary>
/// Wires the low-level hook to the state machine and exposes dictation triggers.
/// Events are raised on the hook thread (the UI thread that installed the hook).
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly LowLevelKeyboardHook _hook;
    private readonly HotkeyStateMachine _machine;
    private readonly DispatcherTimer _resyncTimer;
    private bool _suppressTriggers;
    private volatile bool _captureMode;

    public HotkeyManager()
    {
        _machine = new HotkeyStateMachine();
        _machine.Triggered += OnTriggered;

        _hook = new LowLevelKeyboardHook();
        _hook.KeyDown += OnHookKeyDown;
        _hook.KeyUp += OnHookKeyUp;

        _resyncTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _resyncTimer.Tick += (_, _) => ResyncKeys();
    }

    public event Action? StartRequested;

    public event Action? StopRequested;

    public event Action? CancelRequested;

    public event Action<string>? HookFailed;

    public HotkeyDefinition Hotkey
    {
        get => _machine.Hotkey;
        set
        {
            if (_machine.Hotkey.Equals(value))
            {
                return;
            }

            _machine.Hotkey = value;
            SafeLog.Info($"Hotkey set to {value.DisplayName}.");
        }
    }

    public bool ToggleMode
    {
        get => _machine.ToggleMode;
        set => _machine.ToggleMode = value;
    }

    public bool IsRunning => _hook.IsRunning;

    /// <summary>
    /// Modifier state from the low-level hook, plus physical modifiers the hook may
    /// not have seen (for example one already held when FlowClone started). The
    /// hotkey key itself is checked through the hook only: a suppressed key-up can
    /// still look down through GetAsyncKeyState, which used to block insertion.
    /// </summary>
    public bool IsAnyModifierDown =>
        _machine.IsAnyModifierDown || AnyPhysicalModifierDown(_machine.Hotkey.Key);

    /// <summary>
    /// Clears the hotkey's key from the OS keyboard state. The hook suppresses the
    /// real key-up, so Windows can still treat a bare Alt hotkey as held; that turns
    /// the following Ctrl+V into Ctrl+Alt+V. Injecting the matching key-up is
    /// ignored by our own hook (injected) but clears the state for the target.
    /// </summary>
    public bool ReleaseHotkey()
    {
        var virtualKey = KeyMapper.ToVirtualKey(_machine.Hotkey.Key);
        if (virtualKey == 0)
        {
            return false;
        }

        var size = Marshal.SizeOf<NativeMethods.Input>();
        var release = new NativeMethods.Input[1];
        release[0].Type = NativeMethods.INPUT_KEYBOARD;
        release[0].Data.Keyboard.VirtualKey = (ushort)virtualKey;
        release[0].Data.Keyboard.Flags = NativeMethods.KEYEVENTF_KEYUP |
            (NativeMethods.IsExtendedKey((ushort)virtualKey) ? NativeMethods.KEYEVENTF_EXTENDEDKEY : 0);

        var sent = NativeMethods.SendInput(1, release, size);
        if (sent != 1)
        {
            SafeLog.Warn("Hotkey release injection failed.");
            return false;
        }

        return true;
    }

    private static bool AnyPhysicalModifierDown(Key hotkeyKey)
    {
        foreach (var key in new[]
        {
            Key.LeftShift, Key.RightShift,
            Key.LeftCtrl, Key.RightCtrl,
            Key.LeftAlt, Key.RightAlt,
            Key.LWin, Key.RWin,
        })
        {
            if (key == hotkeyKey)
            {
                continue;
            }

            var virtualKey = KeyMapper.ToVirtualKey(key);
            if (virtualKey != 0 && (GetAsyncKeyState(virtualKey) & 0x8000) != 0)
            {
                return true;
            }
        }

        return false;
    }

    public void Start()
    {
        try
        {
            _hook.Start();
            _resyncTimer.Start();
            SafeLog.Info("Global keyboard hook installed.");
        }
        catch (Exception ex)
        {
            SafeLog.Error("Global keyboard hook could not be installed.", ex);
            HookFailed?.Invoke(ex.Message);
        }
    }

    /// <summary>
    /// While settings captures a hotkey, the hook passes every key through untouched
    /// (no suppression and no state-machine updates).
    /// </summary>
    public void SetCaptureMode(bool capturing)
    {
        _captureMode = capturing;

        // Reset first: if a toggle-mode recording is live, its Cancel must still be
        // forwarded before triggers are silenced.
        _machine.Reset();
        _suppressTriggers = capturing;
    }

    /// <summary>The controller refused to start (no key, no focus, device error).</summary>
    public void RejectStart() => _machine.RejectRecording();

    public void Shutdown()
    {
        _resyncTimer.Stop();
        _machine.Shutdown();
    }

    private void ResyncKeys()
    {
        if (!_hook.IsRunning)
        {
            return;
        }

        bool IsPhysicallyDown(Key key)
        {
            var virtualKey = KeyMapper.ToVirtualKey(key);
            return virtualKey == 0 || (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
        }

        var hotkey = _machine.Hotkey.Key;
        _hook.PruneKeys(key => key == hotkey || IsPhysicallyDown(key));
        _machine.PruneKeys(IsPhysicallyDown, hotkey);

        if (_machine.RecoverStaleGesture(Environment.TickCount64))
        {
            _hook.ForgetKey(hotkey);
        }
    }

    private void OnHookKeyDown(object? sender, HookKeyEventArgs e)
    {
        if (_captureMode)
        {
            return;
        }

        e.Suppress = _machine.OnKeyDown(e.Key, e.IsRepeat, e.IsInjected, Environment.TickCount64);
    }

    private void OnHookKeyUp(object? sender, HookKeyEventArgs e)
    {
        if (_captureMode)
        {
            return;
        }

        e.Suppress = _machine.OnKeyUp(e.Key, e.IsInjected, Environment.TickCount64);
    }

    private void OnTriggered(DictationTrigger trigger)
    {
        if (_suppressTriggers)
        {
            return;
        }

        SafeLog.Info($"Hotkey trigger: {trigger} ({_machine.Hotkey.DisplayName}).");

        switch (trigger)
        {
            case DictationTrigger.Start:
                StartRequested?.Invoke();
                break;
            case DictationTrigger.Stop:
                StopRequested?.Invoke();
                break;
            case DictationTrigger.Cancel:
                CancelRequested?.Invoke();
                break;
        }
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    public void Dispose()
    {
        _resyncTimer.Stop();
        _machine.Triggered -= OnTriggered;
        _hook.KeyDown -= OnHookKeyDown;
        _hook.KeyUp -= OnHookKeyUp;
        _hook.Dispose();
    }
}
