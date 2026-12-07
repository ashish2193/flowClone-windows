using NAudio.Wave;

namespace FlowClone.Audio;

/// <summary>Small helper for the Settings microphone test playback.</summary>
public sealed class AudioPlayer : IDisposable
{
    private WaveOut? _output;
    private MemoryStream? _stream;
    private WaveFileReader? _reader;
    private bool _disposed;

    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;

    public event EventHandler? PlaybackEnded;

    public void Play(byte[] wav)
    {
        Stop();

        _stream = new MemoryStream(wav, writable: false);
        _reader = new WaveFileReader(_stream);
        _output = new WaveOut();
        _output.PlaybackStopped += (_, _) => PlaybackEnded?.Invoke(this, EventArgs.Empty);
        _output.Init(_reader);
        _output.Play();
    }

    public void Stop()
    {
        try
        {
            _output?.Stop();
        }
        catch
        {
            // Ignore playback stop failures.
        }

        _output?.Dispose();
        _output = null;
        _reader?.Dispose();
        _reader = null;
        _stream?.Dispose();
        _stream = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
