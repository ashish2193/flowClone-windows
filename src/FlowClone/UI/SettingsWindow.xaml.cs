using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using FlowClone.Audio;
using FlowClone.Diagnostics;
using FlowClone.Hotkeys;
using FlowClone.OpenRouter;
using FlowClone.Security;
using FlowClone.Settings;
using Brush = System.Windows.Media.Brush;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;

namespace FlowClone.UI;

public partial class SettingsWindow : Window
{
    private readonly SettingsStore _store;
    private readonly AppSettings _settings;
    private readonly ISecretStore _secrets;
    private readonly AudioDeviceService _devices;
    private readonly ITranscriptionClient _client;
    private readonly AudioRecorder _testRecorder = new();
    private readonly AudioPlayer _player = new();

    private bool _loading = true;
    private bool _capturingHotkey;
    private bool _testingMicrophone;
    private Key _pendingModifier = Key.None;
    private List<ThemeChoice> _themes = [];

    public SettingsWindow(
        SettingsStore store,
        AppSettings settings,
        ISecretStore secrets,
        AudioDeviceService devices,
        ITranscriptionClient client)
    {
        _store = store;
        _settings = settings;
        _secrets = secrets;
        _devices = devices;
        _client = client;

        InitializeComponent();
        _loading = true;

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !_loading)
            {
                // Devices may have changed while the window was hidden.
                LoadMicrophones();
            }
        };

        VersionText.Text = "FlowClone " + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");

        _themes =
        [
            new ThemeChoice("System", ThemeModes.System),
            new ThemeChoice("Light", ThemeModes.Light),
            new ThemeChoice("Dark", ThemeModes.Dark),
        ];
        ThemeCombo.ItemsSource = _themes;
        ThemeCombo.SelectedItem = _themes.FirstOrDefault(t => t.Value == _settings.Theme) ?? _themes[0];

        FormattingCombo.ItemsSource = FormattingModes.All;
        FormattingCombo.SelectedItem = _settings.FormattingMode;
        GlossaryBox.Text = string.Join(Environment.NewLine, _settings.Glossary);
        ModelCombo.ItemsSource = OpenRouterCatalog.AudioModels;
        ModelCombo.SelectedItem = OpenRouterCatalog.AudioModels.FirstOrDefault(m => m.Id == _settings.ModelId)
            ?? OpenRouterCatalog.AudioModels[0];

        HkRefreshMode();
        UpdateHotkeyBox();
        LoadMicrophones();
        UpdateKeyStatus();
        UpdateModelNote();

        _testRecorder.LevelChanged += OnTestLevelChanged;
        _devices.DevicesChanged += OnDevicesChanged;

        _loading = false;
    }

    public event Action<AppSettings>? SettingsApplied;

    public event Action<bool>? HotkeyCaptureChanged;

    public void NavigateToMicrophone()
    {
        NavMicrophone.IsChecked = true;
    }

    public void NavigateToOpenRouter()
    {
        NavOpenRouter.IsChecked = true;
    }

    /// <summary>Re-reads the endpoint list after the selection changed elsewhere.</summary>
    public void RefreshMicrophoneList()
    {
        if (IsVisible)
        {
            LoadMicrophones();
        }
    }

    public void AllowClose() => _allowClose = true;

    private bool _allowClose;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            EndHotkeyCapture(restore: true);
            Hide();
            return;
        }

        _testRecorder.LevelChanged -= OnTestLevelChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
        _testRecorder.Dispose();
        _player.Dispose();
        base.OnClosing(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_capturingHotkey)
        {
            Hide();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch
            {
                // DragMove can throw if the button was released mid-drag.
            }
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        EndHotkeyCapture(restore: true);
        Hide();
    }

    private void OnNavChanged(object sender, RoutedEventArgs e)
    {
        if (DictationPanel is null)
        {
            return;
        }

        var dictation = NavDictation.IsChecked == true;
        DictationPanel.Visibility = dictation ? Visibility.Visible : Visibility.Collapsed;
        MicrophonePanel.Visibility = NavMicrophone.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        OpenRouterPanel.Visibility = NavOpenRouter.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PrivacyPanel.Visibility = NavPrivacy.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------------- Hotkey ----------------

    private void OnHotkeyFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        BeginHotkeyCapture();
    }

    private void OnHotkeyLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_capturingHotkey)
        {
            EndHotkeyCapture(restore: true);
        }
    }

    private void BeginHotkeyCapture()
    {
        _capturingHotkey = true;
        _pendingModifier = Key.None;
        HotkeyBox.Text = "Press a shortcut…";
        HotkeyBox.BorderBrush = (Brush)FindResource("AccentBrush");
        HotkeyHint.Text = "Listening. Press a chord, or tap a single modifier such as Right Alt. Esc cancels.";
        HotkeyCaptureChanged?.Invoke(true);
    }

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
        {
            BeginHotkeyCapture();
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            EndHotkeyCapture(restore: true);
            return;
        }

        if (HotkeyDefinition.IsModifierKey(key))
        {
            _pendingModifier = key;
            HotkeyBox.Text = HotkeyKeyNames.Display(key) + " …";
            return;
        }

        var definition = new HotkeyDefinition(key, CurrentModifiers());
        if (!definition.IsValid)
        {
            HotkeyHint.Text = "Add Ctrl, Alt, Shift or Win, or use a function key.";
            return;
        }

        CommitHotkey(definition);
    }

    private void OnHotkeyKeyUp(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
        {
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == _pendingModifier && _pendingModifier != Key.None)
        {
            var definition = new HotkeyDefinition(key);
            _pendingModifier = Key.None;
            if (definition.IsValid)
            {
                CommitHotkey(definition);
            }
        }
    }

    private void CommitHotkey(HotkeyDefinition definition)
    {
        EndHotkeyCapture(restore: false);

        if (!HotkeyProbe.IsAvailable(definition))
        {
            HotkeyStatus.Text = "Warning: another app already registered this shortcut. It may not work everywhere.";
            HotkeyStatus.Foreground = (Brush)FindResource("WarningBrush");
        }
        else
        {
            HotkeyStatus.Text = "Shortcut updated.";
            HotkeyStatus.Foreground = (Brush)FindResource("SuccessBrush");
        }

        _settings.Hotkey.Key = definition.Key.ToString();
        _settings.Hotkey.Modifiers = definition.Modifiers.ToString();
        Apply();
        UpdateHotkeyBox();
    }

    private void EndHotkeyCapture(bool restore)
    {
        if (!_capturingHotkey)
        {
            return;
        }

        _capturingHotkey = false;
        _pendingModifier = Key.None;
        HotkeyBox.BorderBrush = (Brush)FindResource("BorderBrushSoft");
        HotkeyHint.Text = "Default is Right Alt (not Left Alt). Click the field and press Left Alt if that is more comfortable — a bare modifier is supported.";
        HotkeyCaptureChanged?.Invoke(false);

        if (restore)
        {
            UpdateHotkeyBox();
        }
    }

    private void UpdateHotkeyBox()
    {
        HotkeyBox.Text = HotkeyDefinition.Parse(_settings.Hotkey).DisplayName;
        HkRefreshMode();
    }

    private void HkRefreshMode()
    {
        HoldMode.IsChecked = !_settings.Hotkey.Toggle;
        ToggleMode.IsChecked = _settings.Hotkey.Toggle;
    }

    private void OnResetHotkey(object sender, RoutedEventArgs e)
    {
        EndHotkeyCapture(restore: true);
        _settings.Hotkey.Key = Key.RightAlt.ToString();
        _settings.Hotkey.Modifiers = HotkeyModifiers.None.ToString();
        _settings.Hotkey.Toggle = false;
        HkRefreshMode();
        UpdateHotkeyBox();
        Apply();
        HotkeyStatus.Text = "Shortcut reset to Right Alt (hold to talk).";
        HotkeyStatus.Foreground = (Brush)FindResource("SuccessBrush");
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || HotkeyBox is null)
        {
            return;
        }

        _settings.Hotkey.Toggle = ToggleMode.IsChecked == true;
        Apply();
        HotkeyStatus.Text = _settings.Hotkey.Toggle
            ? "Press once to start and again to stop."
            : "Hold to record, release to insert.";
        HotkeyStatus.Foreground = (Brush)FindResource("TextMutedBrush");
    }

    private static HotkeyModifiers CurrentModifiers()
    {
        var result = HotkeyModifiers.None;
        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Control)) result |= HotkeyModifiers.Control;
        if (modifiers.HasFlag(ModifierKeys.Alt)) result |= HotkeyModifiers.Alt;
        if (modifiers.HasFlag(ModifierKeys.Shift)) result |= HotkeyModifiers.Shift;
        if (modifiers.HasFlag(ModifierKeys.Windows)) result |= HotkeyModifiers.Windows;
        return result;
    }

    // ---------------- Microphone ----------------

    private void LoadMicrophones()
    {
        _loading = true;
        try
        {
            var selectedId = _settings.MicrophoneDeviceId;
            var choices = new List<MicChoice> { new(null, "System default (Windows)") };
            choices.AddRange(_devices.GetCaptureDevices()
                .Select(device => new MicChoice(device.Id, device.IsDefault ? device.Name + "  (default)" : device.Name)));

            var selected = choices.FirstOrDefault(choice => string.Equals(choice.Id, selectedId, StringComparison.OrdinalIgnoreCase));

            if (selected is null)
            {
                // Keep the saved endpoint visible as a disconnected entry; never
                // pretend "System default" was chosen.
                var savedName = string.IsNullOrWhiteSpace(_settings.MicrophoneDisplayName)
                    ? "Saved microphone"
                    : _settings.MicrophoneDisplayName;
                selected = new MicChoice(selectedId, savedName + "  (not connected)");
                choices.Insert(1, selected);
                MicWarning.Text = "The saved microphone is not connected. FlowClone will use the Windows default microphone until you choose one here.";
                MicWarning.Visibility = Visibility.Visible;
            }
            else
            {
                MicWarning.Visibility = Visibility.Collapsed;
            }

            MicCombo.ItemsSource = choices;
            MicCombo.SelectedItem = selected;
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnMicrophoneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || MicCombo.SelectedItem is not MicChoice choice)
        {
            return;
        }

        _settings.MicrophoneDeviceId = choice.Id;
        _settings.MicrophoneDisplayName = choice.Name;
        Apply();
    }

    private void OnRefreshMicrophones(object sender, RoutedEventArgs e)
    {
        LoadMicrophones();
    }

    private void OnDevicesChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible)
            {
                LoadMicrophones();
            }
        });
    }

    private void OnTestLevelChanged(object? sender, float level)
    {
        Dispatcher.BeginInvoke(() =>
        {
            LevelMeter.Value = Math.Max(AudioConversion.ToMeterLevel(level), LevelMeter.Value * 0.65);
        });
    }

    private async void OnTestMicrophone(object sender, RoutedEventArgs e)
    {
        if (_testingMicrophone)
        {
            return;
        }

        _testingMicrophone = true;
        TestMicButton.IsEnabled = false;
        LevelMeter.Value = 0;
        TestStatus.Foreground = (Brush)FindResource("TextMutedBrush");
        TestStatus.Text = "Recording 3 seconds…";

        try
        {
            var choice = MicCombo.SelectedItem as MicChoice;
            _testRecorder.Start(_devices, choice?.Id);
            await Task.Delay(3000);
            var audio = await _testRecorder.StopAsync();

            if (!audio.HasSpeech && audio.PeakDb < -45)
            {
                TestStatus.Text = "No sound detected. Check the device and Windows input level.";
                TestStatus.Foreground = (Brush)FindResource("WarningBrush");
            }
            else
            {
                TestStatus.Text = audio.GainDb >= 3
                    ? $"Playing back… (very quiet input, boosted {audio.GainDb:F0} dB)"
                    : "Playing back…";
                _player.Play(audio.Wav);
            }
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Microphone test failed: " + ex.GetType().Name);
            TestStatus.Text = ex is AudioDeviceUnavailableException or AudioCaptureException
                ? ex.Message
                : "The microphone could not be tested.";
            TestStatus.Foreground = (Brush)FindResource("DangerBrush");
        }
        finally
        {
            _testingMicrophone = false;
            TestMicButton.IsEnabled = true;
            LevelMeter.Value = 0;
        }
    }

    // ---------------- OpenRouter ----------------

    private void UpdateKeyStatus()
    {
        var hasKey = _secrets.HasApiKey();
        KeyStatus.Text = hasKey
            ? "A key is saved in Windows Credential Manager."
            : "No key saved yet. Dictation stays disabled until a key is added.";
        KeyStatus.Foreground = (Brush)FindResource(hasKey ? "TextSecondaryBrush" : "WarningBrush");
        RemoveKeyButton.IsEnabled = hasKey;
        TestKeyButton.IsEnabled = hasKey;
    }

    private void OnSaveKey(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        if (key.Length < 12)
        {
            KeyTestStatus.Text = "That key looks too short.";
            KeyTestStatus.Foreground = (Brush)FindResource("DangerBrush");
            return;
        }

        try
        {
            _secrets.SetApiKey(key);
            KeyBox.Clear();
            UpdateKeyStatus();
            KeyTestStatus.Text = "Saved.";
            KeyTestStatus.Foreground = (Brush)FindResource("SuccessBrush");
            SafeLog.Info("OpenRouter key updated by user.");
        }
        catch (Exception ex)
        {
            SafeLog.Error("API key could not be stored.", ex);
            KeyTestStatus.Text = "The key could not be saved.";
            KeyTestStatus.Foreground = (Brush)FindResource("DangerBrush");
        }
    }

    private async void OnTestKey(object sender, RoutedEventArgs e)
    {
        TestKeyButton.IsEnabled = false;
        KeyTestStatus.Text = "Testing…";
        KeyTestStatus.Foreground = (Brush)FindResource("TextMutedBrush");

        try
        {
            var result = await _client.CheckKeyAsync(CancellationToken.None);
            KeyTestStatus.Text = result.Message;
            KeyTestStatus.Foreground = (Brush)FindResource(result.Ok ? "SuccessBrush" : "DangerBrush");
        }
        finally
        {
            TestKeyButton.IsEnabled = true;
        }
    }

    private void OnRemoveKey(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "Remove the saved OpenRouter API key from Windows Credential Manager?",
            "FlowClone",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        _secrets.DeleteApiKey();
        UpdateKeyStatus();
        KeyTestStatus.Text = "Key removed.";
        KeyTestStatus.Foreground = (Brush)FindResource("TextMutedBrush");
    }

    private void UpdateModelNote()
    {
        var model = ModelCombo.SelectedItem as AudioModelInfo ?? OpenRouterCatalog.AudioModels[0];
        ModelNote.Text = $"{model.Id} · {model.Note}. Audio is sent as base64 WAV with one request per recording.";
    }

    private void OnModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ModelCombo.SelectedItem is not AudioModelInfo model)
        {
            return;
        }

        _settings.ModelId = model.Id;
        UpdateModelNote();
        Apply();
    }

    private void OnFormattingChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || FormattingCombo.SelectedItem is not string mode)
        {
            return;
        }

        _settings.FormattingMode = mode;
        Apply();
    }

    private void OnSaveGlossary(object sender, RoutedEventArgs e)
    {
        var terms = Glossary.Normalize(
            GlossaryBox.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        _settings.Glossary = terms.ToList();
        GlossaryBox.Text = string.Join(Environment.NewLine, terms);
        Apply();

        GlossaryStatus.Text = terms.Count == 0
            ? "No custom terms. Built-in product names still apply."
            : $"{terms.Count} term{(terms.Count == 1 ? string.Empty : "s")} saved.";
        GlossaryStatus.Foreground = (Brush)FindResource("SuccessBrush");
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeCombo.SelectedItem is not ThemeChoice choice)
        {
            return;
        }

        _settings.Theme = choice.Value;
        Apply();
    }

    private void OnOpenKeysPage(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell failures.
        }

        e.Handled = true;
    }

    private void OnOpenDataFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.DataDir) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell failures.
        }
    }

    private void Apply()
    {
        try
        {
            _store.Save(_settings);
            SettingsApplied?.Invoke(_settings);
        }
        catch (Exception ex)
        {
            SafeLog.Error("Settings could not be saved.", ex);
            HotkeyStatus.Text = "Settings could not be saved.";
            HotkeyStatus.Foreground = (Brush)FindResource("DangerBrush");
        }
    }

    private sealed record MicChoice(string? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record ThemeChoice(string Name, string Value)
    {
        public override string ToString() => Name;
    }
}
