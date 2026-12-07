using System.Diagnostics;
using System.Windows.Threading;
using FlowClone.Audio;
using FlowClone.Diagnostics;
using FlowClone.Insertion;
using FlowClone.OpenRouter;
using FlowClone.Security;
using FlowClone.Settings;

namespace FlowClone.Core;

public enum DictationState
{
    Idle,
    Recording,
    Processing,
}

/// <summary>
/// Orchestrates one dictation: capture target → record mic → one OpenRouter request
/// → insert or show the clipboard fallback. All state changes are on the UI thread.
/// </summary>
public sealed class DictationController : IDisposable
{
    private readonly AudioDeviceService _devices;
    private readonly AudioRecorder _recorder;
    private readonly ITranscriptionClient _client;
    private readonly TextInsertionService _insertion;
    private readonly ISecretStore _secrets;
    private readonly IDictationPresenter _presenter;
    private readonly Func<AppSettings> _settings;
    private readonly Action<AppSettings> _saveSettings;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _elapsedTimer;
    private readonly DispatcherTimer _maxDurationTimer;
    private readonly DispatcherTimer _hideTimer;
    private readonly Stopwatch _recordingClock = new();

    private ForegroundTarget? _target;
    private RecordedAudio? _lastAudio;
    private CancellationTokenSource? _requestCts;
    private System.Threading.Timer? _maxBackstop;
    private int _generation;
    private bool _disposed;

    public DictationController(
        AudioDeviceService devices,
        AudioRecorder recorder,
        ITranscriptionClient client,
        TextInsertionService insertion,
        ISecretStore secrets,
        IDictationPresenter presenter,
        Func<AppSettings> settings,
        Action<AppSettings> saveSettings)
    {
        _devices = devices;
        _recorder = recorder;
        _client = client;
        _insertion = insertion;
        _secrets = secrets;
        _presenter = presenter;
        _settings = settings;
        _saveSettings = saveSettings;
        _dispatcher = Dispatcher.CurrentDispatcher;

        _elapsedTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _elapsedTimer.Tick += (_, _) => _presenter.UpdateElapsed(_recordingClock.Elapsed);

        _maxDurationTimer = new DispatcherTimer(DispatcherPriority.Normal);
        _maxDurationTimer.Tick += async (_, _) =>
        {
            _maxDurationTimer.Stop();
            if (State == DictationState.Recording)
            {
                SafeLog.Info("Maximum recording length reached.");
                await StopAsync();
            }
        };

        _hideTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1300) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (State == DictationState.Idle)
            {
                _presenter.Hide();
            }
        };

        _recorder.LevelChanged += OnLevelChanged;
        _recorder.CaptureFailed += OnCaptureFailed;
    }

    public event EventHandler<DictationState>? StateChanged;

    /// <summary>Raised when StartAsync declines to record so the hotkey state can resync.</summary>
    public event Action? StartRejected;

    /// <summary>Raised when the microphone selection changed automatically.</summary>
    public event Action<string>? MicrophoneChanged;

    public DictationState State { get; private set; } = DictationState.Idle;

    public bool CanRetry => State == DictationState.Idle && _lastAudio is not null;

    public async Task StartAsync(ForegroundTarget? capturedTarget = null)
    {
        if (State != DictationState.Idle || _disposed)
        {
            if (!_disposed)
            {
                // Keep toggle mode in sync when a press arrives while busy.
                StartRejected?.Invoke();
            }

            return;
        }

        _hideTimer.Stop();

        if (!_secrets.HasApiKey())
        {
            SafeLog.Warn("Dictation start rejected: no API key.");
            _presenter.ShowError("Add your OpenRouter API key in Settings to start dictating.", canRetry: false, showSettings: true);
            StartRejected?.Invoke();
            return;
        }

        // The caller captures the foreground target from the hotkey hook, before the
        // overlay is shown and before any dispatcher queueing.
        var target = capturedTarget ?? ForegroundTarget.Capture();
        if (target is null || target.IsOwnProcess)
        {
            SafeLog.Warn(target is null
                ? "Dictation start rejected: no foreground window."
                : "Dictation start rejected: FlowClone itself is focused.");
            _presenter.ShowError("Focus a text field in another app, then hold the hotkey.", canRetry: false, showSettings: false);
            StartRejected?.Invoke();
            return;
        }

        // Fast Win32 check (no UIA round-trip) so a password box never records.
        if (target.FocusHandle != nint.Zero && SecureFieldDetector.HasPasswordStyle(target.FocusHandle))
        {
            _presenter.ShowError("This looks like a password field, so dictation is disabled here.", canRetry: false, showSettings: false);
            StartRejected?.Invoke();
            return;
        }

        var current = _settings();

        // Show the pill immediately; WASAPI start can take ~200 ms on first use.
        _presenter.ShowRecording(ShortDeviceName(MicrophoneLabel(current)));

        // Open the HTTPS connection to OpenRouter while the user is speaking so
        // the request after key-up does not pay for DNS/TCP/TLS.
        _ = WarmUpConnectionAsync();

        MicrophoneStart started;
        try
        {
            started = _recorder.Start(_devices, current.MicrophoneDeviceId);
        }
        catch (AudioDeviceUnavailableException ex)
        {
            _presenter.ShowError(ex.Message + " Choose another microphone in Settings.", canRetry: false, showSettings: true);
            StartRejected?.Invoke();
            return;
        }
        catch (AudioCaptureException ex)
        {
            _presenter.ShowError(ex.Message + " Choose another microphone in Settings.", canRetry: false, showSettings: true);
            StartRejected?.Invoke();
            return;
        }
        catch (Exception ex)
        {
            SafeLog.Error("Unexpected microphone start failure.", ex);
            _presenter.ShowError("The microphone could not be started.", canRetry: false, showSettings: true);
            StartRejected?.Invoke();
            return;
        }

        _target = target;
        _lastAudio = null;
        _generation++;

        _presenter.UpdateMicrophone(ShortDeviceName(started.DeviceName));
        if (started.UsedFallback)
        {
            AdoptMicrophone(started);
        }

        SafeLog.Info($"Dictation start accepted (pid {target.ProcessId}, focus {(target.FocusHandle == nint.Zero ? "unknown" : "known")}).");
        SetState(DictationState.Recording);
        _recordingClock.Restart();
        _elapsedTimer.Start();

        var maxSeconds = Math.Clamp(current.MaxRecordingSeconds, 10, 300);
        _maxDurationTimer.Interval = TimeSpan.FromSeconds(maxSeconds);
        _maxDurationTimer.Start();

        // Dispatcher-independent backstop in case the UI thread is blocked.
        StopMaxBackstop();
        _maxBackstop = new System.Threading.Timer(
            _ => _dispatcher.BeginInvoke(() => _ = StopAsync()),
            null,
            TimeSpan.FromSeconds(maxSeconds),
            Timeout.InfiniteTimeSpan);
    }

    public async Task StopAsync()
    {
        if (State != DictationState.Recording)
        {
            return;
        }

        var clock = Stopwatch.StartNew();

        _elapsedTimer.Stop();
        _maxDurationTimer.Stop();
        _recordingClock.Stop();
        StopMaxBackstop();

        var target = _target;
        var generation = _generation;
        SetState(DictationState.Processing);
        _presenter.ShowProcessing();

        RecordedAudio audio;
        try
        {
            audio = await _recorder.StopAsync();
        }
        catch (AudioCaptureException ex)
        {
            SafeLog.Warn("Recording failed: " + ex.GetType().Name);
            Fail(ex.Message);
            return;
        }
        catch (Exception ex)
        {
            SafeLog.Error("Unexpected stop failure.", ex);
            Fail("The recording could not be processed.");
            return;
        }

        // The user may have cancelled while the recorder was converting audio.
        if (generation != _generation || State != DictationState.Processing)
        {
            return;
        }

        SafeLog.Info(
            $"Audio ready {clock.ElapsedMilliseconds} ms after key-up " +
            $"({audio.Duration.TotalSeconds:F1}s, {audio.Wav.Length / 1024} KB).");

        if (audio.Duration < TimeSpan.FromMilliseconds(400) || !audio.HasSpeech)
        {
            Fail("No speech was detected. Hold the hotkey and speak a little closer to the microphone.");
            return;
        }

        if (target is null)
        {
            Fail("The target window was lost.");
            return;
        }

        await TranscribeAndInsertAsync(audio, target, generation, clock);
    }

    public void Cancel()
    {
        _generation++;

        switch (State)
        {
            case DictationState.Recording:
                _elapsedTimer.Stop();
                _maxDurationTimer.Stop();
                _recordingClock.Stop();
                StopMaxBackstop();
                _recorder.Abort();
                _lastAudio = null;
                SetState(DictationState.Idle);
                _presenter.Hide();
                break;

            case DictationState.Processing:
                _requestCts?.Cancel();
                _lastAudio = null;
                SetState(DictationState.Idle);
                _presenter.Hide();
                break;
        }
    }

    public async Task RetryAsync()
    {
        if (!CanRetry || _lastAudio is null || _target is null)
        {
            return;
        }

        _generation++;
        var generation = _generation;
        SetState(DictationState.Processing);
        _presenter.ShowProcessing();
        await TranscribeAndInsertAsync(_lastAudio, _target, generation, Stopwatch.StartNew());
    }

    public void Dismiss()
    {
        _lastAudio = null;
        if (State == DictationState.Idle)
        {
            _presenter.Hide();
        }
    }

    public void OnDeviceRemoved(string deviceId)
    {
        if (State != DictationState.Recording)
        {
            return;
        }

        if (!string.Equals(_recorder.ResolvedDeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _elapsedTimer.Stop();
        _maxDurationTimer.Stop();
        _recordingClock.Stop();
        StopMaxBackstop();
        _recorder.Abort();
        _generation++;
        SafeLog.Warn("Active microphone was removed during capture.");
        Fail("The microphone was disconnected, so recording stopped. Choose a microphone in Settings.", showSettings: true);
    }

    /// <summary>
    /// Re-points the saved microphone to the Windows default (or the only active
    /// endpoint) when the saved endpoint is no longer connected. Called by the
    /// device watcher while idle so the next hotkey press records instead of
    /// failing. Returns the adopted device, or null when nothing changed.
    /// </summary>
    public AudioDeviceInfo? AdoptAvailableMicrophone()
    {
        if (State != DictationState.Idle)
        {
            return null;
        }

        var settings = _settings();
        var savedId = settings.MicrophoneDeviceId;
        if (string.IsNullOrWhiteSpace(savedId))
        {
            // "System default" follows Windows automatically.
            return null;
        }

        var devices = _devices.GetCaptureDevices();
        if (_devices.LastEnumerationFailed || devices.Count == 0)
        {
            return null;
        }

        if (devices.Any(device => string.Equals(device.Id, savedId, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var replacement = devices.FirstOrDefault(device => device.IsDefault) ?? devices[0];
        AdoptMicrophone(new MicrophoneStart(
            replacement.Id,
            replacement.Name,
            UsedFallback: true,
            FallbackNote: $"Your saved microphone is not connected. Using {replacement.Name}."));
        return replacement;
    }

    private void AdoptMicrophone(MicrophoneStart started)
    {
        var settings = _settings();
        if (string.Equals(settings.MicrophoneDeviceId, started.DeviceId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        settings.MicrophoneDeviceId = started.DeviceId;
        settings.MicrophoneDisplayName = started.DeviceName;

        try
        {
            _saveSettings(settings);
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Microphone selection could not be saved: " + ex.GetType().Name);
        }

        SafeLog.Warn("Saved microphone was unavailable; switched to another active endpoint.");
        MicrophoneChanged?.Invoke(started.FallbackNote ?? $"Using {started.DeviceName}.");
    }

    private async Task TranscribeAndInsertAsync(
        RecordedAudio audio,
        ForegroundTarget target,
        int generation,
        Stopwatch clock)
    {
        if (generation != _generation || State != DictationState.Processing)
        {
            return;
        }

        _lastAudio = audio;
        var current = _settings();
        var cts = new CancellationTokenSource();
        _requestCts = cts;

        SafeLog.Info($"Transcription request sent ({audio.Wav.Length / 1024} KB, {current.ModelId}).");

        TranscriptionOutcome outcome;
        try
        {
            outcome = await _client.TranscribeAsync(audio.Wav, current.ModelId, current.FormattingMode, cts.Token);
        }
        catch (Exception ex)
        {
            SafeLog.Error("Transcription call failed.", ex);
            Fail("The transcription request failed. Try again.");
            return;
        }
        finally
        {
            if (ReferenceEquals(_requestCts, cts))
            {
                _requestCts = null;
            }

            cts.Dispose();
        }

        if (generation != _generation || State != DictationState.Processing || cts.IsCancellationRequested)
        {
            // A newer dictation (or a cancel) superseded this request.
            return;
        }

        if (!outcome.Success)
        {
            var error = outcome.Error!;
            if (error.Code == TranscriptionErrors.Cancelled)
            {
                SetState(DictationState.Idle);
                _presenter.Hide();
                return;
            }

            SafeLog.Warn($"Transcription failed: {error.Code} (HTTP {outcome.StatusCode?.ToString() ?? "n/a"}).");
            _presenter.ShowError(
                error.UserMessage,
                canRetry: error.Retryable || error.Code == TranscriptionErrors.NoSpeech,
                showSettings: error.Code is TranscriptionErrors.MissingKey or TranscriptionErrors.InvalidKey
                    or TranscriptionErrors.InsufficientCredits or TranscriptionErrors.UnsupportedModel);
            SetState(DictationState.Idle);
            return;
        }

        SafeLog.Info($"Transcription answered in {outcome.Elapsed.TotalMilliseconds:F0} ms.");

        var text = outcome.Text!;
        InsertionOutcome insertion;
        try
        {
            insertion = await _insertion.InsertAsync(text, target);
        }
        catch (Exception ex)
        {
            SafeLog.Error("Insertion failed unexpectedly.", ex);
            insertion = new InsertionOutcome(InsertionResult.PasteFailed, "The text could not be inserted.");
        }

        SafeLog.Info(
            $"Insertion {insertion.Result}; {clock.ElapsedMilliseconds} ms from key-up to insertion.");

        if (insertion.Success)
        {
            _lastAudio = null;
            _presenter.ShowSuccess(text);
            SetState(DictationState.Idle);
            _hideTimer.Stop();
            _hideTimer.Start();
            return;
        }

        SafeLog.Info($"Insertion did not complete: {insertion.Result} ({insertion.Message}).");
        _presenter.ShowFallback(text, insertion.Message ?? "The text could not be inserted.");
        SetState(DictationState.Idle);
    }

    private void Fail(string message, bool showSettings = false)
    {
        _presenter.ShowError(message, canRetry: _lastAudio is not null, showSettings: showSettings);
        SetState(DictationState.Idle);
    }

    /// <summary>
    /// A USB device can be reconfigured mid-recording. Stop immediately and tell
    /// the user instead of waiting for the hotkey release and then failing.
    /// </summary>
    private void OnCaptureFailed(object? sender, Exception exception)
    {
        if (State != DictationState.Recording)
        {
            return;
        }

        void Handle()
        {
            if (State != DictationState.Recording)
            {
                return;
            }

            _elapsedTimer.Stop();
            _maxDurationTimer.Stop();
            _recordingClock.Stop();
            StopMaxBackstop();
            _recorder.Abort();
            _generation++;
            SafeLog.Warn("Recording stopped after a capture error: " + exception.GetType().Name);
            Fail(
                "The microphone disconnected or was reconfigured, so recording stopped. Try again.",
                showSettings: true);
        }

        if (_dispatcher.CheckAccess())
        {
            Handle();
        }
        else
        {
            try
            {
                _dispatcher.BeginInvoke(Handle);
            }
            catch
            {
                // Dispatcher shutdown.
            }
        }
    }

    private async Task WarmUpConnectionAsync()
    {
        try
        {
            await _client.WarmUpAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Warm-up is best effort; the real request reports its own errors.
        }
    }

    private void OnLevelChanged(object? sender, float level)
    {
        if (State != DictationState.Recording)
        {
            return;
        }

        if (_dispatcher.CheckAccess())
        {
            _presenter.UpdateLevel(level);
        }
        else
        {
            try
            {
                _dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    if (State == DictationState.Recording)
                    {
                        _presenter.UpdateLevel(level);
                    }
                });
            }
            catch
            {
                // Dispatcher shutdown.
            }
        }
    }

    private void SetState(DictationState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, state);
    }

    private static string MicrophoneLabel(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.MicrophoneDisplayName))
        {
            return settings.MicrophoneDisplayName;
        }

        return settings.MicrophoneDeviceId is null ? "System default" : "Microphone";
    }

    private static string ShortDeviceName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Microphone";
        }

        return name.Length <= 28 ? name : name[..27] + "…";
    }

    private void StopMaxBackstop()
    {
        _maxBackstop?.Dispose();
        _maxBackstop = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopMaxBackstop();
        _elapsedTimer.Stop();
        _maxDurationTimer.Stop();
        _hideTimer.Stop();
        _requestCts?.Cancel();
        _recorder.LevelChanged -= OnLevelChanged;
        _recorder.CaptureFailed -= OnCaptureFailed;
        _recorder.Dispose();
    }
}
