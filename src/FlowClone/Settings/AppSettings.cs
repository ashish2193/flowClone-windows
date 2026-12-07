using FlowClone.Hotkeys;
using FlowClone.OpenRouter;

namespace FlowClone.Settings;

public sealed class AppSettings
{
    public int Version { get; set; } = 1;

    public HotkeySettings Hotkey { get; set; } = new();

    /// <summary>Core Audio endpoint id, or null for the Windows default device.</summary>
    public string? MicrophoneDeviceId { get; set; }

    public string MicrophoneDisplayName { get; set; } = string.Empty;

    public string ModelId { get; set; } = OpenRouterCatalog.DefaultModelId;

    public string FormattingMode { get; set; } = FormattingModes.Natural;

    /// <summary>Optional product names/technical terms used as prompt spelling hints.</summary>
    public List<string> Glossary { get; set; } = [];

    public string Theme { get; set; } = ThemeModes.System;

    public int MaxRecordingSeconds { get; set; } = 120;

    public AppSettings Clone() => new()
    {
        Version = Version,
        Hotkey = new HotkeySettings
        {
            Key = Hotkey.Key,
            Modifiers = Hotkey.Modifiers,
            Toggle = Hotkey.Toggle,
        },
        MicrophoneDeviceId = MicrophoneDeviceId,
        MicrophoneDisplayName = MicrophoneDisplayName,
        ModelId = ModelId,
        FormattingMode = FormattingMode,
        Glossary = Glossary?.ToList() ?? [],
        Theme = Theme,
        MaxRecordingSeconds = MaxRecordingSeconds,
    };

    public void Sanitize()
    {
        Hotkey ??= new HotkeySettings();
        Hotkey.Key = HotkeyKeyNames.Normalize(Hotkey.Key);
        Hotkey.Modifiers = NormalizeModifiers(Hotkey.Modifiers);

        if (!OpenRouterCatalog.IsVerified(ModelId))
        {
            ModelId = OpenRouterCatalog.DefaultModelId;
        }

        if (!FormattingModes.All.Contains(FormattingMode))
        {
            FormattingMode = FormattingModes.Natural;
        }

        Glossary = FlowClone.OpenRouter.Glossary.Normalize(Glossary).ToList();

        if (!ThemeModes.All.Contains(Theme))
        {
            Theme = ThemeModes.System;
        }

        MaxRecordingSeconds = Math.Clamp(MaxRecordingSeconds, 10, 300);
        MicrophoneDisplayName ??= string.Empty;
    }

    private static string NormalizeModifiers(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return HotkeyModifiers.None.ToString();
        }

        return Enum.TryParse<HotkeyModifiers>(value, ignoreCase: true, out var parsed)
            ? parsed.ToString()
            : HotkeyModifiers.None.ToString();
    }
}

public sealed class HotkeySettings
{
    public string Key { get; set; } = "RightAlt";

    public string Modifiers { get; set; } = "None";

    public bool Toggle { get; set; }
}

public static class ThemeModes
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";

    public static readonly IReadOnlyList<string> All = [System, Light, Dark];
}
