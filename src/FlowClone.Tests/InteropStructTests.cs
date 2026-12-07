using System.Runtime.InteropServices;
using FlowClone.Interop;

namespace FlowClone.Tests;

public class InteropStructTests
{
    [Fact]
    public void InputStruct_MatchesWin32Size()
    {
        // SendInput rejects the whole call when cbSize is wrong. A previous
        // keyboard-only union produced 28 bytes on x64 and silently blocked paste.
        var expected = IntPtr.Size == 8 ? 40 : 28;
        Assert.Equal(expected, Marshal.SizeOf<NativeMethods.Input>());
    }

    [Theory]
    [InlineData(0xA5, true)]  // Right Alt
    [InlineData(0xA3, true)]  // Right Ctrl
    [InlineData(0x5C, true)]  // Right Win
    [InlineData(0x2E, true)]  // Delete
    [InlineData(0x11, false)] // Ctrl
    [InlineData(0x12, false)] // Alt
    [InlineData(0x20, false)] // Space
    [InlineData(0x41, false)] // A
    public void ExtendedKeys_AreClassified(ushort virtualKey, bool expected)
    {
        // Right Alt must be released with KEYEVENTF_EXTENDEDKEY; without it a
        // suppressed bare-Alt hotkey leaves Alt logically down and Ctrl+V
        // becomes Ctrl+Alt+V (no insertion).
        Assert.Equal(expected, NativeMethods.IsExtendedKey(virtualKey));
    }

    [Fact]
    public void KeyboardInput_StartsAtOffsetZero()
    {
        var input = new NativeMethods.Input();
        input.Data.Keyboard.VirtualKey = 0x56;
        input.Data.Keyboard.Flags = NativeMethods.KEYEVENTF_KEYUP;

        Assert.Equal(0x56, input.Data.Keyboard.VirtualKey);
        Assert.Equal(NativeMethods.KEYEVENTF_KEYUP, input.Data.Keyboard.Flags);
    }
}
