using System.Windows.Input;
using FlowClone.Diagnostics;

namespace FlowClone.Hotkeys;

public enum DictationTrigger
{
    Start,
    Stop,
    Cancel,
}

/// <summary>
/// Pure hotkey state machine: hold-to-talk, toggle, key-repeat filtering, tap
/// rejection, stuck-key recovery and shutdown cancellation. No OS access, fully testable.
/// </summary>
public sealed class HotkeyStateMachine
{
    private readonly HashSet<Key> _downKeys = [];
    private HotkeyDefinition _hotkey = HotkeyDefinition.Default;
    private bool _hotkeyDown;
    private bool _recording;
    private bool _cancelled;
    private long _downAt;

    public HotkeyDefinition Hotkey
    {
        get => _hotkey;
        set
        {
            _hotkey = value;
            ResetGesture();
        }
    }

    public bool ToggleMode { get; set; }

    public int TapThresholdMs { get; set; } = 250;

    public bool IsRecording => _recording;

    /// <summary>
    /// True while any modifier is still held according to hook events. This is more
    /// reliable than GetAsyncKeyState for the hotkey itself, whose key-up is
    /// suppressed by the hook and may still appear down to the OS.
    /// </summary>
    public bool IsAnyModifierDown => _downKeys.Any(HotkeyDefinition.IsModifierKey);

    public event Action<DictationTrigger>? Triggered;

    /// <summary>Returns true when the key event should be swallowed.</summary>
    public bool OnKeyDown(Key key, bool isRepeat, bool isInjected, long nowMs)
    {
        if (isInjected)
        {
            return false;
        }

        // Auto-repeat: the key is already logically down. While the hotkey gesture
        // is active, repeated key-down events must stay suppressed or they leak into
        // the focused app (spaces from a held chord, menu activation from Alt).
        var alreadyDown = !_downKeys.Add(key);
        if (isRepeat || alreadyDown)
        {
            return _hotkeyDown && key == _hotkey.Key;
        }

        if (key == Key.Escape && _recording)
        {
            _cancelled = true;
            _recording = false;
            Trigger(DictationTrigger.Cancel);
            return false;
        }

        if (_hotkey.IsBareModifier)
        {
            if (key == _hotkey.Key)
            {
                // Ignore the hotkey only while a real (non-modifier) key is held,
                // i.e. the user is typing. Modifier companions are allowed because
                // Windows synthesizes a LeftCtrl down before Right Alt (AltGr) on
                // many layouts; rejecting that made bare Right Alt look dead.
                var typingKeyHeld = _downKeys.Any(other => other != key && !HotkeyDefinition.IsModifierKey(other));
                if (typingKeyHeld || _hotkeyDown)
                {
                    return false;
                }

                StartGesture(nowMs);
                return true;
            }

            if (_hotkeyDown && !HotkeyDefinition.IsModifierKey(key))
            {
                _cancelled = true;
                if (_recording)
                {
                    _recording = false;
                    Trigger(DictationTrigger.Cancel);
                }
            }

            return false;
        }

        if (key == _hotkey.Key && !_hotkeyDown && ModifiersMatch())
        {
            StartGesture(nowMs);
            return true;
        }

        return false;
    }

    /// <summary>Returns true when the key event should be swallowed.</summary>
    public bool OnKeyUp(Key key, bool isInjected, long nowMs)
    {
        if (isInjected)
        {
            return false;
        }

        var wasDown = _downKeys.Remove(key);
        if (!wasDown)
        {
            return false;
        }

        if (key != _hotkey.Key)
        {
            return false;
        }

        if (!_hotkeyDown)
        {
            return false;
        }

        _hotkeyDown = false;
        var cancelled = _cancelled;
        _cancelled = false;

        if (ToggleMode || !_recording)
        {
            return true;
        }

        _recording = false;

        if (!cancelled)
        {
            if (nowMs - _downAt < TapThresholdMs)
            {
                Trigger(DictationTrigger.Cancel);
            }
            else
            {
                Trigger(DictationTrigger.Stop);
            }
        }

        return true;
    }

    public void Shutdown()
    {
        if (_recording)
        {
            _recording = false;
            Trigger(DictationTrigger.Cancel);
        }

        ResetGesture();
        _downKeys.Clear();
    }

    public void Reset()
    {
        ResetGesture();
        _downKeys.Clear();
    }

    /// <summary>
    /// The controller refused to start (no key, no focus, device error). Keep the
    /// physical key state so key-up is still swallowed, but stop mirroring a recording.
    /// </summary>
    public void RejectRecording()
    {
        _recording = false;
        _cancelled = false;
    }

    /// <summary>
    /// Reconciles held helper keys with the real keyboard state. The hotkey key is
    /// excluded because suppressed key events are not reflected by GetAsyncKeyState;
    /// using it there would cancel every live hold. Missed key-ups are handled by
    /// <see cref="RecoverStaleGesture"/> instead.
    /// </summary>
    public void PruneKeys(Func<Key, bool> isPhysicallyDown, Key protectedKey)
    {
        foreach (var key in _downKeys.ToList())
        {
            if (key == protectedKey)
            {
                continue;
            }

            if (!isPhysicallyDown(key))
            {
                _downKeys.Remove(key);
            }
        }
    }

    /// <summary>
    /// Clears a gesture whose key-up was lost (secure desktop, session switch) once
    /// it is no longer recording. Never interrupts an active recording.
    /// </summary>
    public bool RecoverStaleGesture(long nowMs, int idleMilliseconds = 2000)
    {
        if (!_hotkeyDown || _recording || nowMs - _downAt <= idleMilliseconds)
        {
            return false;
        }

        SafeLog.Warn($"Resync: stale {_hotkey.Key} gesture cleared after missed key-up.");
        _hotkeyDown = false;
        _cancelled = false;
        return true;
    }

    private void StartGesture(long nowMs)
    {
        _hotkeyDown = true;
        _downAt = nowMs;
        _cancelled = false;

        if (ToggleMode && _recording)
        {
            _recording = false;
            Trigger(DictationTrigger.Stop);
            return;
        }

        _recording = true;
        Trigger(DictationTrigger.Start);
    }

    private bool ModifiersMatch()
    {
        var current = HotkeyModifiers.None;
        foreach (var key in _downKeys)
        {
            current |= HotkeyDefinition.ModifiersFromKey(key);
        }

        return current == _hotkey.Modifiers;
    }

    private void ResetGesture()
    {
        _hotkeyDown = false;
        _cancelled = false;
        if (_recording)
        {
            _recording = false;
            Trigger(DictationTrigger.Cancel);
        }
    }

    private void Trigger(DictationTrigger trigger) => Triggered?.Invoke(trigger);
}
