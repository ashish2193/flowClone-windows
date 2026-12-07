using System.Runtime.InteropServices;

namespace FlowClone.Hotkeys;

/// <summary>
/// Best-effort conflict detection. RegisterHotKey cannot represent a bare modifier,
/// so those are reported as available (they are handled by the low-level hook).
/// </summary>
public static class HotkeyProbe
{
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;
    private const int ProbeId = 0x4643;

    public static bool IsAvailable(HotkeyDefinition definition)
    {
        if (definition.IsBareModifier || !definition.IsValid)
        {
            return true;
        }

        var modifiers = ToWin32(definition.Modifiers) | ModNoRepeat;
        var virtualKey = KeyMapper.ToVirtualKey(definition.Key);
        if (virtualKey == 0)
        {
            return true;
        }

        if (!RegisterHotKey(IntPtr.Zero, ProbeId, modifiers, (uint)virtualKey))
        {
            return false;
        }

        UnregisterHotKey(IntPtr.Zero, ProbeId);
        return true;
    }

    private static uint ToWin32(HotkeyModifiers modifiers)
    {
        uint result = 0;
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) result |= ModAlt;
        if (modifiers.HasFlag(HotkeyModifiers.Control)) result |= ModControl;
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) result |= ModShift;
        if (modifiers.HasFlag(HotkeyModifiers.Windows)) result |= ModWin;
        return result;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
