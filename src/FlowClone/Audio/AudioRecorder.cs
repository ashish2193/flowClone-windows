using System.Runtime.InteropServices;
using FlowClone.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace FlowClone.Audio;

public sealed class AudioCaptureException : Exception
{
    public AudioCaptureException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

public sealed record RecordedAudio(
    byte[] Wav,
    TimeSpan Duration,
    double PeakDb,
    double RmsDb,
    bool HasSpeech,
    string DeviceId,
    string DeviceName,
    double GainDb);

/// <summary>Result of starting capture: the endpoint actually used.</summary>
public sealed record MicrophoneStart(
    string DeviceId,
    string DeviceName,
    bool UsedFallback,
    string? FallbackNote);

/// <summary>
/// Captures a single microphone stream with WASAPI shared mode, entirely in memory.
/// No temporary audio file is ever written.
/// </summary>
public sealed class AudioRecorder : IDisposable
{
    private const int MaxRawBytes = 64 * 1024 * 1024;

    private readonly object _gate = new();
    private readonly MemoryStream _buffer = new();
    private WasapiRecorder? _capture;
    private WasapiRecorder? _prepared;
    private MMDevice? _preparedDevice;
    private string _preparedDeviceId = string.Empty;
    private string _preparedDeviceName = string.Empty;
    private TaskCompletionSource? _stopped;
    private Exception? _captureError;
    private long _lastLevelTicks;
    private bool _oversized;
    private bool _disposed;

    public event EventHandler<float>? LevelChanged;

    /// <summary>Raised when an active capture stops because of a device error.</summary>
    public event EventHandler<Exception>? CaptureFailed;

    public bool IsRecording => _capture is not null;

    public string ResolvedDeviceId { get; private set; } = string.Empty;

    public string ResolvedDeviceName { get; private set; } = string.Empty;

    /// <summary>
    /// Builds the WASAPI client ahead of time so the first hotkey press does not
    /// spend ~300 ms initialising the audio engine before capture can start.
    /// </summary>
    public void Prepare(AudioDeviceService devices, string? deviceId)
    {
        if (_disposed)
        {
            return;
        }

        CaptureEndpoint endpoint;
        try
        {
            endpoint = devices.OpenCaptureEndpoint(deviceId);
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Microphone prepare failed: " + ex.GetType().Name);
            return;
        }

        PrepareEndpoint(endpoint);
    }

    /// <summary>Builds (or reuses) the WASAPI client for the resolved endpoint.</summary>
    private void PrepareEndpoint(CaptureEndpoint endpoint)
    {
        if (_prepared is not null &&
            string.Equals(_preparedDeviceId, endpoint.Id, StringComparison.OrdinalIgnoreCase))
        {
            endpoint.Device.Dispose();
            return;
        }

        try
        {
            DisposePrepared();

            var capture = new WasapiRecorderBuilder()
                .WithDevice(endpoint.Device)
                .WithSharedMode()
                .WithEventSync()
                .WithBufferLength(20)
                .Build();

            _prepared = capture;
            _preparedDevice = endpoint.Device;
            _preparedDeviceId = endpoint.Id;
            _preparedDeviceName = endpoint.Name;
            SafeLog.Info($"Microphone prepared on endpoint {ShortId(_preparedDeviceId)}.");
        }
        catch (Exception ex)
        {
            endpoint.Device.Dispose();
            DisposePrepared();
            SafeLog.Warn("Microphone prepare failed: " + ex.GetType().Name);
        }
    }

    /// <summary>
    /// Starts and immediately stops a short capture once at startup. The first
    /// WASAPI start costs several hundred milliseconds; this moves that cost off
    /// the first real dictation. No audio is kept.
    /// </summary>
    public async Task WarmUpAsync(AudioDeviceService devices, string? deviceId)
    {
        if (_disposed || _capture is not null)
        {
            return;
        }

        Prepare(devices, deviceId);
        var capture = _prepared;
        if (capture is null)
        {
            return;
        }

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _stopped = stopped;
        _captureError = null;

        try
        {
            _capture = capture;
            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
            await Task.Delay(150).ConfigureAwait(true);
            capture.StopRecording();
            await Task.WhenAny(stopped.Task, Task.Delay(2000)).ConfigureAwait(true);
            SafeLog.Info("Microphone audio engine warmed up.");
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Microphone warm-up failed: " + ex.GetType().Name);
            DetachCapture(disposePrepared: true);
            return;
        }

        DetachCapture(disposePrepared: false);
        lock (_gate)
        {
            _buffer.SetLength(0);
        }
    }

    public MicrophoneStart Start(AudioDeviceService devices, string? deviceId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_capture is not null)
        {
            throw new InvalidOperationException("Recording is already in progress.");
        }

        CaptureEndpoint endpoint;
        try
        {
            endpoint = devices.OpenCaptureEndpoint(deviceId);
        }
        catch (AudioDeviceUnavailableException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AudioDeviceUnavailableException("The selected microphone is not available. " + ex.Message);
        }

        MMDevice? ownedDevice = endpoint.Device;
        try
        {
            var inputProblem = devices.EnsureInputAvailable(endpoint.Device);
            if (inputProblem is not null)
            {
                throw new AudioDeviceUnavailableException(inputProblem);
            }

            if (_prepared is null ||
                !string.Equals(_preparedDeviceId, endpoint.Id, StringComparison.OrdinalIgnoreCase))
            {
                PrepareEndpoint(endpoint);
                ownedDevice = null;
            }
            else
            {
                endpoint.Device.Dispose();
                ownedDevice = null;
            }

            var capture = _prepared;
            if (capture is null)
            {
                throw new AudioDeviceUnavailableException("The microphone could not be initialized. Choose another microphone in Settings.");
            }

            ResolvedDeviceId = _preparedDeviceId;
            ResolvedDeviceName = _preparedDeviceName;

            lock (_gate)
            {
                _buffer.SetLength(0);
            }

            _captureError = null;
            _oversized = false;
            _stopped = null;

            try
            {
                _capture = capture;
                capture.DataAvailable += OnDataAvailable;
                capture.RecordingStopped += OnRecordingStopped;
                capture.StartRecording();
                SafeLog.Info($"Recording started on endpoint {ShortId(ResolvedDeviceId)}.");
            }
            catch (Exception ex)
            {
                SafeLog.Error("Microphone capture could not start.", ex);
                DetachCapture(disposePrepared: true);
                throw new AudioCaptureException("The microphone could not be started. It may be in use or disconnected.", ex);
            }

            return new MicrophoneStart(ResolvedDeviceId, ResolvedDeviceName, endpoint.UsedFallback, endpoint.FallbackNote);
        }
        finally
        {
            ownedDevice?.Dispose();
        }
    }

    public async Task<RecordedAudio> StopAsync()
    {
        var capture = _capture;
        if (capture is null)
        {
            throw new InvalidOperationException("No recording is in progress.");
        }

        var format = capture.WaveFormat;
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _stopped = stopped;

        try
        {
            capture.StopRecording();
        }
        catch (Exception ex)
        {
            SafeLog.Warn("StopRecording raised: " + ex.GetType().Name);
        }

        await Task.WhenAny(stopped.Task, Task.Delay(3000)).ConfigureAwait(true);

        DetachCapture(disposePrepared: false);
        var error = _captureError;
        _captureError = null;

        byte[] raw;
        lock (_gate)
        {
            raw = _buffer.ToArray();
            _buffer.SetLength(0);
        }

        if (_oversized)
        {
            _oversized = false;
            DisposePrepared();
            throw new AudioCaptureException("The recording exceeded the maximum size and was discarded.");
        }

        if (error is not null)
        {
            DisposePrepared();
            throw new AudioCaptureException("Recording failed: " + error.Message, error);
        }

        if (raw.Length == 0)
        {
            throw new AudioCaptureException("No audio was captured from the microphone.");
        }

        byte[] wav;
        AudioStats stats;
        double gainDb;
        try
        {
            (wav, stats, gainDb) = await Task.Run(() =>
            {
                var converted = AudioConversion.ToWav16kMono(raw, format);
                // Decide on speech from the natural level, then boost only the
                // audio sent to the model and played back.
                var analyzed = AudioConversion.Analyze(converted);
                var gain = AudioConversion.ApplySpeechGain(converted);
                return (gain.Wav, analyzed, gain.GainDb);
            }).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            throw new AudioCaptureException("The captured audio could not be converted.", ex);
        }

        SafeLog.Info(
            $"Recording stopped: {stats.Duration.TotalSeconds:F1}s, peak {stats.PeakDb:F0} dBFS, " +
            $"frame {stats.FramePeakDb:F0}/{stats.FrameMeanDb:F0} dB, zcr {stats.ZeroCrossingRate:F2}, " +
            $"speech={stats.HasSpeech}, input gain +{gainDb:F0} dB.");

        return new RecordedAudio(
            wav,
            stats.Duration,
            stats.PeakDb,
            stats.RmsDb,
            stats.HasSpeech,
            ResolvedDeviceId,
            ResolvedDeviceName,
            gainDb);
    }

    /// <summary>Stops capture and discards the audio (cancel path).</summary>
    public void Abort()
    {
        // A capture that failed may leave the prepared client unusable; rebuild
        // it on the next start instead of reusing a broken one.
        var disposePrepared = _captureError is not null;
        _captureError = null;

        var capture = _capture;
        if (capture is not null)
        {
            try
            {
                capture.StopRecording();
            }
            catch
            {
                // Ignore stop failures on abort.
            }

            DetachCapture(disposePrepared);
        }

        lock (_gate)
        {
            _buffer.SetLength(0);
        }
    }

    private void DetachCapture(bool disposePrepared)
    {
        var capture = _capture;
        _capture = null;
        _stopped = null;

        if (capture is not null)
        {
            capture.DataAvailable -= OnDataAvailable;
            capture.RecordingStopped -= OnRecordingStopped;
        }

        if (disposePrepared)
        {
            DisposePrepared();
        }
    }

    private void DisposePrepared()
    {
        try
        {
            _prepared?.Dispose();
        }
        catch
        {
            // Ignore disposal failures.
        }

        _prepared = null;

        try
        {
            _preparedDevice?.Dispose();
        }
        catch
        {
            // Ignore disposal failures.
        }

        _preparedDevice = null;
        _preparedDeviceId = string.Empty;
        _preparedDeviceName = string.Empty;
    }

    private void OnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        if (buffer.Length <= 0)
        {
            return;
        }

        lock (_gate)
        {
            if (_buffer.Length + buffer.Length > MaxRawBytes)
            {
                _oversized = true;
                return;
            }

            _buffer.Write(buffer);
        }

        var now = Environment.TickCount64;
        if (now - _lastLevelTicks < 33)
        {
            return;
        }

        _lastLevelTicks = now;

        var capture = _capture;
        if (capture is null)
        {
            return;
        }

        try
        {
            LevelChanged?.Invoke(this, ComputeLevel(buffer, capture.WaveFormat));
        }
        catch
        {
            // Level metering must never break capture.
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            _captureError = e.Exception;
            SafeLog.Warn("Capture stopped with error: " + e.Exception.GetType().Name);
            CaptureFailed?.Invoke(this, e.Exception);
        }

        _stopped?.TrySetResult();
    }

    private static float ComputeLevel(ReadOnlySpan<byte> buffer, WaveFormat format)
    {
        var span = buffer;
        var peak = 0f;

        if (format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32)
        {
            var samples = MemoryMarshal.Cast<byte, float>(span);
            foreach (var sample in samples)
            {
                var magnitude = Math.Abs(sample);
                if (magnitude > peak)
                {
                    peak = magnitude;
                }
            }
        }
        else if (format.BitsPerSample == 16)
        {
            var samples = MemoryMarshal.Cast<byte, short>(span);
            foreach (var sample in samples)
            {
                var magnitude = Math.Abs((int)sample) / 32768f;
                if (magnitude > peak)
                {
                    peak = magnitude;
                }
            }
        }
        else if (format.BitsPerSample == 32)
        {
            var samples = MemoryMarshal.Cast<byte, int>(span);
            foreach (var sample in samples)
            {
                var magnitude = (float)(Math.Abs((long)sample) / 2147483648.0);
                if (magnitude > peak)
                {
                    peak = magnitude;
                }
            }
        }

        return Math.Clamp(peak, 0f, 1f);
    }

    private static string ShortId(string id) =>
        id.Length <= 8 ? id : id[..4] + "…" + id[^4..];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Abort();
        DisposePrepared();
    }
}
