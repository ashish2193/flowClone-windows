using System.Windows;
using System.Windows.Threading;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;
using FlowClone.Audio;
using FlowClone.Core;
using FlowClone.Diagnostics;
using FlowClone.Hotkeys;
using FlowClone.Insertion;
using FlowClone.OpenRouter;
using FlowClone.Security;
using FlowClone.Settings;
using FlowClone.UI;

namespace FlowClone;

public partial class App : Application
{
    private Mutex? _mutex;
    private SettingsStore? _store;
    private AppSettings? _settings;
    private CredentialSecretStore? _secrets;
    private AudioDeviceService? _devices;
    private AudioRecorder? _recorder;
    private OpenRouterClient? _client;
    private TextInsertionService? _insertion;
    private OverlayManager? _overlay;
    private DictationController? _controller;
    private HotkeyManager? _hotkeys;
    private TrayService? _tray;
    private SettingsWindow? _settingsWindow;
    private DispatcherTimer? _micSettleTimer;
    private bool _shuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(initiallyOwned: true, "FlowClone.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "FlowClone is already running. Look for the microphone icon in the system tray.",
                "FlowClone",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            SafeLog.Error("Unhandled application exception: " + (args.ExceptionObject as Exception)?.GetType().Name);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            SafeLog.Error("Unobserved task exception: " + args.Exception.GetType().Name);
            args.SetObserved();
        };

        try
        {
            StartServices();
        }
        catch (Exception ex)
        {
            SafeLog.Error("FlowClone failed to start.", ex);
            MessageBox.Show(
                "FlowClone could not start: " + ex.Message,
                "FlowClone",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void StartServices()
    {
        AppPaths.EnsureCreated();
        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        SafeLog.Info($"FlowClone {version} starting on Windows {Environment.OSVersion.Version}.");

        _store = new SettingsStore();
        _settings = _store.Load();
        ThemeManager.Apply(_settings.Theme);

        _secrets = new CredentialSecretStore();
        _devices = new AudioDeviceService();
        _recorder = new AudioRecorder();
        _client = new OpenRouterClient(() => _secrets.GetApiKey(), () => _settings!.Glossary);

        // Warm the WASAPI engine while the app is waking up so the first hotkey
        // press starts capture immediately. No audio is kept.
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
        {
            try
            {
                await _recorder.WarmUpAsync(_devices, _settings.MicrophoneDeviceId);
            }
            catch (Exception ex)
            {
                SafeLog.Warn("Audio warm-up unavailable: " + ex.GetType().Name);
            }
        }));
        _insertion = new TextInsertionService(
            () => _hotkeys?.IsAnyModifierDown ?? false,
            () => _hotkeys?.ReleaseHotkey());
        _overlay = new OverlayManager(_insertion);
        _overlay.Preload();

        _controller = new DictationController(
            _devices,
            _recorder,
            _client,
            _insertion,
            _secrets,
            _overlay,
            () => _settings!,
            settings => _store.Save(settings));
        _controller.StateChanged += (_, state) =>
        {
            _tray?.SetState(state);
            if (state == DictationState.Idle)
            {
                // A device may have changed while the app was busy; re-check now.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(OnDevicesChanged));
            }
        };
        _controller.StartRejected += () => _hotkeys?.RejectStart();
        _controller.MicrophoneChanged += message =>
        {
            _tray?.ShowBalloon("Microphone changed", message);
            _settingsWindow?.RefreshMicrophoneList();
        };

        _overlay.CancelRequested += () => _controller.Cancel();
        _overlay.RetryRequested += () => _ = _controller.RetryAsync();
        _overlay.DismissRequested += () => _controller.Dismiss();
        _overlay.SettingsRequested += () =>
        {
            _controller.Cancel();
            ShowSettings();
        };

        _devices.DeviceRemoved += (_, deviceId) =>
            Dispatcher.BeginInvoke(() => _controller.OnDeviceRemoved(deviceId));

        // When the saved endpoint disappears, wait a moment (a USB re-enumeration
        // can look like a removal) and then adopt the Windows default so the next
        // hotkey press records instead of failing.
        _micSettleTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(2),
        };
        _micSettleTimer.Tick += (_, _) =>
        {
            _micSettleTimer!.Stop();
            _controller.AdoptAvailableMicrophone();
        };

        _devices.DevicesChanged += (_, _) => Dispatcher.BeginInvoke(OnDevicesChanged);

        _hotkeys = new HotkeyManager();
        ApplyHotkeySettings();
        _hotkeys.StartRequested += OnHotkeyStart;
        _hotkeys.StopRequested += OnHotkeyStop;
        _hotkeys.CancelRequested += OnHotkeyCancel;
        _hotkeys.HookFailed += message => _tray?.ShowBalloon("FlowClone", "The global hotkey could not start: " + message);
        _hotkeys.Start();

        _tray = new TrayService();
        _tray.SettingsRequested += () =>
        {
            _controller.Cancel();
            ShowSettings();
        };
        _tray.ToggleRequested += OnTrayToggle;
        _tray.QuitRequested += Quit;
        _tray.SetState(DictationState.Idle);

        if (!_secrets.HasApiKey())
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                ShowSettings();
                _settingsWindow?.NavigateToOpenRouter();
                _tray?.ShowBalloon("Welcome to FlowClone", "Add your OpenRouter API key to start dictating.");
            }));
        }
        else
        {
            var hotkeyName = HotkeyDefinition.Parse(_settings.Hotkey).DisplayName;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                _tray?.ShowBalloon("FlowClone is ready", $"Focus a text field, hold {hotkeyName}, speak, then release.")));
        }

        // The saved endpoint may already be gone at launch (mic unplugged while
        // FlowClone was closed); adopt the current default before the first press.
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(OnDevicesChanged));
    }

    private void ApplyHotkeySettings()
    {
        if (_hotkeys is null || _settings is null)
        {
            return;
        }

        _hotkeys.Hotkey = HotkeyDefinition.Parse(_settings.Hotkey);
        _hotkeys.ToggleMode = _settings.Hotkey.Toggle;
    }

    /// <summary>
    /// Starts the settle timer only while the saved endpoint is missing. The
    /// controller adopts the default endpoint when the timer elapses.
    /// </summary>
    private void OnDevicesChanged()
    {
        if (_controller is null || _settings is null || _devices is null || _micSettleTimer is null)
        {
            return;
        }

        if (_controller.State != DictationState.Idle || string.IsNullOrWhiteSpace(_settings.MicrophoneDeviceId))
        {
            _micSettleTimer.Stop();
            return;
        }

        var devices = _devices.GetCaptureDevices();
        if (_devices.LastEnumerationFailed)
        {
            return;
        }

        var savedId = _settings.MicrophoneDeviceId;
        var savedPresent = devices.Any(device =>
            string.Equals(device.Id, savedId, StringComparison.OrdinalIgnoreCase));

        if (savedPresent || devices.Count == 0)
        {
            _micSettleTimer.Stop();
            return;
        }

        _micSettleTimer.Stop();
        _micSettleTimer.Start();
    }

    private void OnHotkeyStart()
    {
        // Runs inside the keyboard hook: capture the target immediately, then leave
        // the hook thread before creating windows or starting capture.
        var target = ForegroundTarget.Capture();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _ = _controller!.StartAsync(target)));
    }

    private void OnHotkeyStop() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _ = _controller!.StopAsync()));

    private void OnHotkeyCancel() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _controller!.Cancel()));

    private void OnTrayToggle()
    {
        if (_controller is null)
        {
            return;
        }

        switch (_controller.State)
        {
            case DictationState.Idle:
                _ = _controller.StartAsync();
                break;
            case DictationState.Recording:
                _ = _controller.StopAsync();
                break;
        }
    }

    private void ShowSettings()
    {
        if (_store is null || _settings is null || _secrets is null || _devices is null || _client is null)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_store, _settings, _secrets, _devices, _client);
            _settingsWindow.SettingsApplied += OnSettingsApplied;
            _settingsWindow.HotkeyCaptureChanged += capturing => _hotkeys?.SetCaptureMode(capturing);
        }

        _settingsWindow.Show();
        if (_settingsWindow.WindowState == WindowState.Minimized)
        {
            _settingsWindow.WindowState = WindowState.Normal;
        }

        _settingsWindow.Activate();
    }

    private void OnSettingsApplied(AppSettings settings)
    {
        _settings = settings;
        ApplyHotkeySettings();
        ThemeManager.Apply(settings.Theme);
    }

    private void Quit()
    {
        _hotkeys?.Shutdown();
        _controller?.Cancel();
        Shutdown();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        SafeLog.Error("Unhandled UI exception.", e.Exception);
        e.Handled = true;
        _tray?.ShowBalloon("FlowClone", "Something went wrong. Dictation is still available.");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_shuttingDown)
        {
            base.OnExit(e);
            return;
        }

        _shuttingDown = true;

        try
        {
            _hotkeys?.Shutdown();
            _micSettleTimer?.Stop();
            _controller?.Cancel();
            _settingsWindow?.AllowClose();
            _settingsWindow?.Close();
            _controller?.Dispose();
            _hotkeys?.Dispose();
            _overlay?.Dispose();
            _tray?.Dispose();
            _devices?.Dispose();
            _client?.Dispose();
            _recorder?.Dispose();
            _mutex?.ReleaseMutex();
            SafeLog.Info("FlowClone exited.");
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Shutdown cleanup issue: " + ex.GetType().Name);
        }
        finally
        {
            _mutex?.Dispose();
            _mutex = null;
        }

        base.OnExit(e);
    }
}
