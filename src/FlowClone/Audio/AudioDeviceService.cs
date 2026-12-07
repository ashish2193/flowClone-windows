using FlowClone.Diagnostics;
using NAudio.CoreAudioApi;

namespace FlowClone.Audio;

public sealed record AudioDeviceInfo(string Id, string Name, bool IsDefault);

/// <summary>
/// A capture endpoint opened for recording. The caller owns <see cref="Device"/>
/// and must dispose it. <see cref="UsedFallback"/> is true when the requested
/// endpoint was unavailable and another active endpoint was substituted.
/// </summary>
public sealed record CaptureEndpoint(
    MMDevice Device,
    string Id,
    string Name,
    bool UsedFallback,
    string? FallbackNote);

public sealed class AudioDeviceUnavailableException : Exception
{
    public AudioDeviceUnavailableException(string message) : base(message)
    {
    }
}

/// <summary>
/// Enumerates Core Audio capture endpoints and resolves the Windows default.
/// NAudio 3 makes IMMNotificationClient internal, so endpoint changes are detected
/// with a lightweight 3 second snapshot poll (IDs + default endpoint).
/// </summary>
public sealed class AudioDeviceService : IDisposable
{
    private readonly System.Threading.Timer _pollTimer;
    private HashSet<string> _knownIds = new(StringComparer.OrdinalIgnoreCase);
    private string _fingerprint = string.Empty;
    private int _polling;
    private bool _disposed;

    public AudioDeviceService()
    {
        var initial = GetCaptureDevices();
        _knownIds = new HashSet<string>(initial.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
        _fingerprint = Fingerprint(initial);

        _pollTimer = new System.Threading.Timer(PollDevices, null, 3000, 3000);
    }

    public event EventHandler? DevicesChanged;

    public event EventHandler<string>? DeviceRemoved;

    /// <summary>True when the last <see cref="GetCaptureDevices"/> call failed (transient COM error).</summary>
    public bool LastEnumerationFailed { get; private set; }

    public IReadOnlyList<AudioDeviceInfo> GetCaptureDevices()
    {
        var devices = new List<AudioDeviceInfo>();
        LastEnumerationFailed = false;

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var defaultId = TryGetDefaultDeviceId(enumerator);

            using var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var device in collection)
            {
                using (device)
                {
                    var id = device.ID;
                    devices.Add(new AudioDeviceInfo(
                        id,
                        device.FriendlyName,
                        string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)));
                }
            }
        }
        catch (Exception ex)
        {
            LastEnumerationFailed = true;
            SafeLog.Warn("Capture device enumeration failed: " + ex.GetType().Name);
        }

        return devices
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public string? TryGetDefaultDeviceId()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            return TryGetDefaultDeviceId(enumerator);
        }
        catch
        {
            return null;
        }
    }

    public MMDevice ResolveDevice(string? deviceId)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = string.IsNullOrWhiteSpace(deviceId)
                ? enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console)
                : enumerator.GetDevice(deviceId);

            if (device.State != DeviceState.Active)
            {
                device.Dispose();
                throw new AudioDeviceUnavailableException("The selected microphone is disabled or disconnected.");
            }

            return device;
        }
        catch (AudioDeviceUnavailableException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AudioDeviceUnavailableException("The selected microphone is not available. " + ex.Message);
        }
    }

    /// <summary>
    /// Opens the requested capture endpoint for recording. If the saved endpoint
    /// has disappeared (unplugged, re-enumerated or disabled), the Windows default
    /// or another active endpoint is used instead and the switch is reported via
    /// <see cref="CaptureEndpoint.FallbackNote"/> so the caller can tell the user
    /// and update the saved selection. Only fails when no capture endpoint exists.
    /// </summary>
    public CaptureEndpoint OpenCaptureEndpoint(string? deviceId)
    {
        MMDeviceEnumerator enumerator;
        try
        {
            enumerator = new MMDeviceEnumerator();
        }
        catch (Exception ex)
        {
            throw new AudioDeviceUnavailableException("The microphone is not available. " + ex.Message);
        }

        using (enumerator)
        {
            var wantsExplicit = !string.IsNullOrWhiteSpace(deviceId);

            if (wantsExplicit)
            {
                var saved = TryOpenActiveDevice(enumerator, deviceId!);
                if (saved is not null)
                {
                    return new CaptureEndpoint(saved, saved.ID, saved.FriendlyName, false, null);
                }
            }
            else
            {
                var preferred = TryOpenDefaultEndpoint(enumerator);
                if (preferred is not null)
                {
                    return new CaptureEndpoint(preferred, preferred.ID, preferred.FriendlyName, false, null);
                }
            }

            var fallback = TryOpenDefaultEndpoint(enumerator) ?? TryOpenFirstActiveEndpoint(enumerator);
            if (fallback is null)
            {
                throw new AudioDeviceUnavailableException(wantsExplicit
                    ? "Your saved microphone is not connected and no other microphone is available. Connect a microphone and try again."
                    : "No microphone is connected. Connect a microphone and try again.");
            }

            var note = wantsExplicit
                ? $"Your saved microphone is not connected. Using {fallback.FriendlyName}."
                : $"No Windows default microphone is set. Using {fallback.FriendlyName}.";

            SafeLog.Warn("Microphone fallback: " + note);
            return new CaptureEndpoint(fallback, fallback.ID, fallback.FriendlyName, true, note);
        }
    }

    public string DescribeDevice(string? deviceId)
    {
        try
        {
            using var device = ResolveDevice(deviceId);
            return device.FriendlyName;
        }
        catch
        {
            return string.IsNullOrWhiteSpace(deviceId) ? "System default" : "Unavailable microphone";
        }
    }

    /// <summary>
    /// Checks the Windows input level before capture. Some USB headsets expose a
    /// valid capture endpoint with the input volume at 0%; the stream then delivers
    /// digital silence even though the selected endpoint is correct. Raise that
    /// exact state to a usable level so the user does not get a misleading
    /// "No speech detected" error. A genuinely muted endpoint is reported instead
    /// of being unmuted behind the user's back.
    /// </summary>
    public string? EnsureInputAvailable(MMDevice device)
    {
        try
        {
            var volume = device.AudioEndpointVolume;

            var problem = CheckInputVolume(volume.Mute, volume.MasterVolumeLevelScalar, out var needsRaise);
            if (problem is not null || !needsRaise)
            {
                return problem;
            }

            volume.MasterVolumeLevelScalar = 1f;
            if (volume.MasterVolumeLevelScalar <= 0.001f)
            {
                return "The selected microphone input volume is 0% in Windows. Raise it and try again.";
            }

            SafeLog.Info("Microphone input level was 0%; raised it to 100%.");
            return null;
        }
        catch (Exception ex)
        {
            // Volume control is optional on some endpoints; do not block capture
            // just because it cannot be queried.
            SafeLog.Warn("Microphone input-level check failed: " + ex.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Decides whether a capture endpoint needs a volume repair. Kept pure so the
    /// zero-volume case can be tested without touching real hardware.
    /// </summary>
    public static string? CheckInputVolume(bool muted, float volume, out bool needsRaise)
    {
        needsRaise = false;

        if (muted)
        {
            return "The selected microphone is muted in Windows. Unmute it and try again.";
        }

        if (volume > 0.001f)
        {
            return null;
        }

        needsRaise = true;
        return null;
    }

    private static MMDevice? TryOpenActiveDevice(MMDeviceEnumerator enumerator, string deviceId)
    {
        try
        {
            var device = enumerator.GetDevice(deviceId);
            if (device.State == DeviceState.Active)
            {
                return device;
            }

            device.Dispose();
        }
        catch
        {
            // Missing, disabled or re-enumerated endpoint; the caller falls back.
        }

        return null;
    }

    private static MMDevice? TryOpenDefaultEndpoint(MMDeviceEnumerator enumerator)
    {
        try
        {
            var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            if (device.State == DeviceState.Active)
            {
                return device;
            }

            device.Dispose();
        }
        catch
        {
            // No default capture endpoint.
        }

        return null;
    }

    private static MMDevice? TryOpenFirstActiveEndpoint(MMDeviceEnumerator enumerator)
    {
        string? id = null;
        try
        {
            using var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var device in collection)
            {
                id = device.ID;
                break;
            }
        }
        catch
        {
            return null;
        }

        return id is null ? null : TryOpenActiveDevice(enumerator, id);
    }

    private static string? TryGetDefaultDeviceId(MMDeviceEnumerator enumerator)
    {
        try
        {
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return device.ID;
        }
        catch
        {
            return null;
        }
    }

    private static string Fingerprint(IReadOnlyList<AudioDeviceInfo> devices) =>
        string.Join("|", devices.Select(d => (d.IsDefault ? "*" : string.Empty) + d.Id));

    private void PollDevices(object? state)
    {
        if (_disposed || Interlocked.Exchange(ref _polling, 1) == 1)
        {
            return;
        }

        try
        {
            var devices = GetCaptureDevices();
            if (LastEnumerationFailed)
            {
                // A transient COM failure must not look like every device was unplugged.
                return;
            }

            var fingerprint = Fingerprint(devices);
            if (fingerprint == _fingerprint)
            {
                return;
            }

            var removed = _knownIds
                .Where(id => !devices.Any(device => string.Equals(device.Id, id, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            _knownIds = new HashSet<string>(devices.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);
            _fingerprint = fingerprint;

            foreach (var id in removed)
            {
                DeviceRemoved?.Invoke(this, id);
            }

            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Audio endpoint poll failed: " + ex.GetType().Name);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pollTimer.Dispose();
    }
}
