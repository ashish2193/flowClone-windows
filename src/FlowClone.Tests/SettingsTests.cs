using FlowClone.OpenRouter;
using FlowClone.Settings;

namespace FlowClone.Tests;

public class SettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "FlowCloneTests", Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_directory, "settings.json");

    public SettingsTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void RoundTrip_PreservesPreferences()
    {
        var store = new SettingsStore(SettingsPath);
        var settings = new AppSettings
        {
            MicrophoneDeviceId = "{0.0.1.00000000}.{abc}",
            MicrophoneDisplayName = "USB Mic",
            ModelId = "google/gemini-3.5-flash-lite",
            FormattingMode = FormattingModes.Email,
            Theme = ThemeModes.Light,
            MaxRecordingSeconds = 90,
            Glossary = ["FlowClone", "Kubernetes"],
        };
        settings.Hotkey.Key = "Space";
        settings.Hotkey.Modifiers = "Control, Shift";
        settings.Hotkey.Toggle = true;

        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(settings.MicrophoneDeviceId, loaded.MicrophoneDeviceId);
        Assert.Equal("google/gemini-3.5-flash-lite", loaded.ModelId);
        Assert.Equal(FormattingModes.Email, loaded.FormattingMode);
        Assert.Equal(ThemeModes.Light, loaded.Theme);
        Assert.Equal(90, loaded.MaxRecordingSeconds);
        Assert.Equal(["FlowClone", "Kubernetes"], loaded.Glossary);
        Assert.Equal("Space", loaded.Hotkey.Key);
        Assert.Equal("Control, Shift", loaded.Hotkey.Modifiers);
        Assert.True(loaded.Hotkey.Toggle);
    }

    [Fact]
    public void SettingsFile_ContainsNoSecret()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings());

        var json = File.ReadAllText(SettingsPath);
        Assert.DoesNotContain("sk-", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("apiKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Bearer", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CorruptFile_FallsBackToDefaultsAndIsMovedAside()
    {
        File.WriteAllText(SettingsPath, "{not valid json");

        var store = new SettingsStore(SettingsPath);
        var settings = store.Load();

        Assert.Equal(OpenRouterCatalog.DefaultModelId, settings.ModelId);
        Assert.Equal("RightAlt", settings.Hotkey.Key);
        Assert.False(File.Exists(SettingsPath));
        Assert.NotEmpty(Directory.GetFiles(_directory, "settings.json.corrupt-*"));
    }

    [Fact]
    public void Sanitize_RepairsInvalidValues()
    {
        var settings = new AppSettings
        {
            ModelId = "some/unverified-model",
            FormattingMode = "Shouty",
            Theme = "Neon",
            MaxRecordingSeconds = 9999,
        };
        settings.Hotkey.Key = "RAlt";
        settings.Hotkey.Modifiers = "Garbage";
        settings.Glossary = ["", "FlowClone", "flowclone", new string('x', 100)];

        settings.Sanitize();

        Assert.Equal(OpenRouterCatalog.DefaultModelId, settings.ModelId);
        Assert.Equal(FormattingModes.Natural, settings.FormattingMode);
        Assert.Equal(ThemeModes.System, settings.Theme);
        Assert.Equal(300, settings.MaxRecordingSeconds);
        Assert.Equal("RightAlt", settings.Hotkey.Key);
        Assert.Equal("None", settings.Hotkey.Modifiers);
        Assert.Equal(2, settings.Glossary.Count);
        Assert.Equal(64, settings.Glossary[1].Length);
    }

    [Fact]
    public void MissingFile_ReturnsDefaults()
    {
        var settings = new SettingsStore(SettingsPath).Load();

        Assert.Equal("RightAlt", settings.Hotkey.Key);
        Assert.Equal(120, settings.MaxRecordingSeconds);
        Assert.Null(settings.MicrophoneDeviceId);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Ignore cleanup failures.
        }
    }
}
