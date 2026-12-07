using System.Windows.Input;

namespace FlowClone.Hotkeys;

public static class KeyMapper
{
    /// <summary>
    /// Converts a low-level keyboard hook event into a WPF key, preserving left/right
    /// modifier identity that virtual-key codes alone do not carry.
    /// </summary>
    public static Key FromHook(int virtualKey, int scanCode, bool extended)
    {
        const int VK_SHIFT = 0x10;
        const int VK_CONTROL = 0x11;
        const int VK_MENU = 0x12;
        const int VK_LSHIFT = 0xA0;
        const int VK_RSHIFT = 0xA1;
        const int VK_LCONTROL = 0xA2;
        const int VK_RCONTROL = 0xA3;
        const int VK_LMENU = 0xA4;
        const int VK_RMENU = 0xA5;

        return virtualKey switch
        {
            VK_MENU => extended ? Key.RightAlt : Key.LeftAlt,
            VK_CONTROL => extended ? Key.RightCtrl : Key.LeftCtrl,
            VK_SHIFT => scanCode == 0x36 ? Key.RightShift : Key.LeftShift,
            VK_LMENU => Key.LeftAlt,
            VK_RMENU => Key.RightAlt,
            VK_LCONTROL => Key.LeftCtrl,
            VK_RCONTROL => Key.RightCtrl,
            VK_LSHIFT => Key.LeftShift,
            VK_RSHIFT => Key.RightShift,
            0x5B => Key.LWin,
            0x5C => Key.RWin,
            0x5D => Key.Apps,
            _ => KeyInterop.KeyFromVirtualKey(virtualKey),
        };
    }

    public static int ToVirtualKey(Key key) => KeyInterop.VirtualKeyFromKey(key);
}
