using System.Windows.Input;
using FlowClone.Settings;

namespace FlowClone.Hotkeys;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Control = 1,
    Alt = 2,
    Shift = 4,
    Windows = 8,
}

public static class HotkeyKeyNames
{
    private static readonly Dictionary<Key, string> DisplayNames = new()
    {
        [Key.RightAlt] = "Right Alt",
        [Key.LeftAlt] = "Left Alt",
        [Key.RightCtrl] = "Right Ctrl",
        [Key.LeftCtrl] = "Left Ctrl",
        [Key.RightShift] = "Right Shift",
        [Key.LeftShift] = "Left Shift",
        [Key.LWin] = "Left Win",
        [Key.RWin] = "Right Win",
        [Key.Space] = "Space",
        [Key.Return] = "Enter",
        [Key.Back] = "Backspace",
        [Key.Escape] = "Esc",
        [Key.PageUp] = "Page Up",
        [Key.PageDown] = "Page Down",
        [Key.Capital] = "Caps Lock",
        [Key.Scroll] = "Scroll Lock",
        [Key.PrintScreen] = "Print Screen",
        [Key.OemPlus] = "+",
        [Key.OemMinus] = "-",
        [Key.OemComma] = ",",
        [Key.OemPeriod] = ".",
        [Key.OemQuestion] = "/",
        [Key.OemSemicolon] = ";",
        [Key.OemOpenBrackets] = "[",
        [Key.OemCloseBrackets] = "]",
        [Key.OemQuotes] = "'",
        [Key.OemPipe] = "\\",
        [Key.OemTilde] = "`",
        [Key.Oem3] = "`",
    };

    public static string Display(Key key) =>
        DisplayNames.TryGetValue(key, out var name) ? name : key.ToString();

    public static string Normalize(string? value) =>
        TryParse(value, out var key) ? key.ToString() : Key.RightAlt.ToString();

    public static bool TryParse(string? value, out Key key)
    {
        key = Key.None;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var cleaned = value.Trim().Replace(" ", string.Empty).Replace("-", string.Empty);

        // Common aliases used by other tools or older settings files.
        cleaned = cleaned switch
        {
            "RAlt" or "AltRight" or "RMenu" => nameof(Key.RightAlt),
            "LAlt" or "AltLeft" or "LMenu" => nameof(Key.LeftAlt),
            "RCtrl" or "CtrlRight" => nameof(Key.RightCtrl),
            "LCtrl" or "CtrlLeft" => nameof(Key.LeftCtrl),
            "RShift" => nameof(Key.RightShift),
            "LShift" => nameof(Key.LeftShift),
            "Win" or "LeftWindows" => nameof(Key.LWin),
            "RightWindows" => nameof(Key.RWin),
            "Esc" => nameof(Key.Escape),
            "Enter" => nameof(Key.Return),
            _ => cleaned,
        };

        return Enum.TryParse(cleaned, ignoreCase: true, out key) && key != Key.None;
    }
}

/// <summary>
/// A global hotkey. Either a bare modifier (e.g. Right Alt) or a chord (e.g. Ctrl+Shift+Space).
/// </summary>
public sealed class HotkeyDefinition : IEquatable<HotkeyDefinition>
{
    public HotkeyDefinition(Key key, HotkeyModifiers modifiers = HotkeyModifiers.None)
    {
        Key = key;
        Modifiers = modifiers;
    }

    public Key Key { get; }

    public HotkeyModifiers Modifiers { get; }

    public static HotkeyDefinition Default => new(Key.RightAlt);

    public static HotkeyDefinition Fallback => new(Key.Space, HotkeyModifiers.Control | HotkeyModifiers.Shift);

    public bool IsBareModifier =>
        Modifiers == HotkeyModifiers.None && IsModifierKey(Key);

    public bool IsValid
    {
        get
        {
            if (Key == Key.None)
            {
                return false;
            }

            if (IsModifierKey(Key))
            {
                return Modifiers == HotkeyModifiers.None;
            }

            if (Modifiers != HotkeyModifiers.None)
            {
                return true;
            }

            return IsFunctionKey(Key) || Key is Key.Pause or Key.Scroll or Key.PrintScreen;
        }
    }

    public string DisplayName
    {
        get
        {
            if (IsBareModifier)
            {
                return HotkeyKeyNames.Display(Key);
            }

            var parts = new List<string>(4);
            if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
            if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
            if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
            if (Modifiers.HasFlag(HotkeyModifiers.Windows)) parts.Add("Win");
            parts.Add(HotkeyKeyNames.Display(Key));
            return string.Join(" + ", parts);
        }
    }

    public static bool IsModifierKey(Key key) => key
        is Key.LeftAlt or Key.RightAlt
        or Key.LeftCtrl or Key.RightCtrl
        or Key.LeftShift or Key.RightShift
        or Key.LWin or Key.RWin;

    public static bool IsFunctionKey(Key key) => key is >= Key.F1 and <= Key.F24;

    public static HotkeyModifiers ModifiersFromKey(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => HotkeyModifiers.Control,
        Key.LeftAlt or Key.RightAlt => HotkeyModifiers.Alt,
        Key.LeftShift or Key.RightShift => HotkeyModifiers.Shift,
        Key.LWin or Key.RWin => HotkeyModifiers.Windows,
        _ => HotkeyModifiers.None,
    };

    public static HotkeyDefinition Parse(HotkeySettings settings)
    {
        HotkeyKeyNames.TryParse(settings.Key, out var key);
        if (key == Key.None)
        {
            key = Key.RightAlt;
        }

        var modifiers = Enum.TryParse<HotkeyModifiers>(settings.Modifiers, ignoreCase: true, out var parsed)
            ? parsed
            : HotkeyModifiers.None;

        var definition = new HotkeyDefinition(key, modifiers);
        return definition.IsValid ? definition : Default;
    }

    public HotkeySettings ToSettings(bool toggle) => new()
    {
        Key = Key.ToString(),
        Modifiers = Modifiers.ToString(),
        Toggle = toggle,
    };

    public bool Equals(HotkeyDefinition? other) =>
        other is not null && other.Key == Key && other.Modifiers == Modifiers;

    public override bool Equals(object? obj) => Equals(obj as HotkeyDefinition);

    public override int GetHashCode() => HashCode.Combine(Key, Modifiers);

    public override string ToString() => DisplayName;
}
