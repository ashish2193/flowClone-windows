using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace FlowClone.Hotkeys;

public sealed class HookKeyEventArgs : EventArgs
{
    public HookKeyEventArgs(Key key, bool isDown, bool isInjected, bool isRepeat, int virtualKey)
    {
        Key = key;
        IsDown = isDown;
        IsInjected = isInjected;
        IsRepeat = isRepeat;
        VirtualKey = virtualKey;
    }

    public Key Key { get; }

    public bool IsDown { get; }

    public bool IsInjected { get; }

    public bool IsRepeat { get; }

    public int VirtualKey { get; }

    /// <summary>Set to true to prevent the key from reaching the foreground application.</summary>
    public bool Suppress { get; set; }
}

/// <summary>
/// Process-wide low-level keyboard hook. Events are delivered on the thread that
/// installed the hook; handlers must return quickly.
/// </summary>
public sealed class LowLevelKeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int LLKHF_INJECTED = 0x10;
    private const int LLKHF_EXTENDED = 0x01;

    private readonly LowLevelKeyboardProc _callback;
    private readonly HashSet<Key> _down = [];
    private readonly object _downLock = new();
    private IntPtr _hook;
    private bool _disposed;

#if DEBUG
    // Debug builds only: lets an automated harness exercise the real hook with
    // SendInput. Release builds always ignore injected keyboard events.
    private static readonly bool AllowInjectedForTests =
        Environment.GetEnvironmentVariable("FLOWCLONE_DEBUG_INJECTED") == "1";
#else
    private const bool AllowInjectedForTests = false;
#endif

    public LowLevelKeyboardHook()
    {
        _callback = HookCallback;
    }

    public event EventHandler<HookKeyEventArgs>? KeyDown;

    public event EventHandler<HookKeyEventArgs>? KeyUp;

    public bool IsRunning => _hook != IntPtr.Zero;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_hook != IntPtr.Zero)
        {
            return;
        }

        lock (_downLock)
        {
            _down.Clear();
        }

        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        var moduleHandle = GetModuleHandle(module?.ModuleName);

        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _callback, moduleHandle, 0);
        if (_hook == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not install the global keyboard hook.");
        }

#if DEBUG
        Diagnostics.SafeLog.Info($"Debug injected input allowed: {AllowInjectedForTests}.");
#endif
    }

    public void Stop()
    {
        if (_hook == IntPtr.Zero)
        {
            return;
        }

        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        lock (_downLock)
        {
            _down.Clear();
        }
    }

    /// <summary>Drops keys that the OS reports as released (missed key-up recovery).</summary>
    public void PruneKeys(Func<Key, bool> isPhysicallyDown)
    {
        lock (_downLock)
        {
            foreach (var key in _down.ToList())
            {
                if (!isPhysicallyDown(key))
                {
                    _down.Remove(key);
                }
            }
        }
    }

    /// <summary>Forgets a key whose key-up was lost so the next press is not treated as repeat.</summary>
    public void ForgetKey(Key key)
    {
        lock (_downLock)
        {
            _down.Remove(key);
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var message = wParam.ToInt32();
            var isDown = message is WM_KEYDOWN or WM_SYSKEYDOWN;
            var isUp = message is WM_KEYUP or WM_SYSKEYUP;

            if (isDown || isUp)
            {
                var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                var injected = (data.Flags & LLKHF_INJECTED) != 0 && !AllowInjectedForTests;
                var key = KeyMapper.FromHook(data.VkCode, data.ScanCode, (data.Flags & LLKHF_EXTENDED) != 0);

                if (key != Key.None)
                {
                    var repeat = false;
                    if (!injected)
                    {
                        lock (_downLock)
                        {
                            repeat = isDown && !_down.Add(key);
                            if (isUp)
                            {
                                _down.Remove(key);
                            }
                        }
                    }

                    var args = new HookKeyEventArgs(key, isDown, injected, repeat, data.VkCode);
#if DEBUG
                    if (AllowInjectedForTests)
                    {
                        Diagnostics.SafeLog.Info($"Debug hook key {(isDown ? "down" : "up")}: {key} (injected flag={(data.Flags & LLKHF_INJECTED) != 0}).");
                    }
#endif
                    try
                    {
                        if (isDown)
                        {
                            KeyDown?.Invoke(this, args);
                        }
                        else
                        {
                            KeyUp?.Invoke(this, args);
                        }
                    }
                    catch
                    {
                        // A hook handler must never take down the keyboard input pipeline.
                    }

                    if (args.Suppress && !injected)
                    {
                        return 1;
                    }
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public int VkCode;
        public int ScanCode;
        public int Flags;
        public int Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr hMod, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
}
