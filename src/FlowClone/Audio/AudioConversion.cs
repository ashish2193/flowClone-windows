using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace FlowClone.Audio;

public sealed record AudioStats(
    TimeSpan Duration,
    double PeakDb,
    double RmsDb,
    double FramePeakDb,
    double FrameMeanDb,
    double ZeroCrossingRate,
    int ActiveFrames,
    bool HasSpeech);

public static class AudioConversion
{
    public const int TargetSampleRate = 16000;

    /// <summary>Converts raw capture bytes in the device mix format to a 16 kHz mono PCM16 WAV.</summary>
    public static byte[] ToWav16kMono(byte[] raw, WaveFormat sourceFormat)
    {
        using var input = new MemoryStream(raw, writable: false);
        using var source = new RawSourceWaveStream(input, sourceFormat);

        ISampleProvider samples = source.ToSampleProvider();
        if (samples.WaveFormat.Channels > 1)
        {
            samples = new DownmixSampleProvider(samples);
        }

        if (samples.WaveFormat.SampleRate != TargetSampleRate)
        {
            samples = new WdlResamplingSampleProvider(samples, TargetSampleRate);
        }

        var provider = new SampleToWaveProvider16(samples);
        using var output = new MemoryStream();
        WaveFileWriter.WriteWavFileToStream(output, provider);
        return output.ToArray();
    }

    public static AudioStats Analyze(byte[] wav)
    {
        using var stream = new MemoryStream(wav, writable: false);
        using var reader = new WaveFileReader(stream);

        const int FrameSamples = 320; // 20 ms at 16 kHz
        var buffer = new byte[8192];
        long sampleCount = 0;
        double sumSquares = 0;
        var peak = 0;

        var frameSquares = 0.0;
        var frameCount = 0;
        var frameDbs = new List<double>(256);
        var zeroCrossings = 0;
        short previous = 0;

        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i + 1 < read; i += 2)
            {
                var sample = (short)(buffer[i] | (buffer[i + 1] << 8));
                var magnitude = Math.Abs((int)sample);
                if (magnitude > peak)
                {
                    peak = magnitude;
                }

                if ((sample >= 0) != (previous >= 0))
                {
                    zeroCrossings++;
                }

                previous = sample;
                sumSquares += (double)sample * sample;
                frameSquares += (double)sample * sample;
                sampleCount++;
                frameCount++;

                if (frameCount == FrameSamples)
                {
                    frameDbs.Add(PowerToDb(frameSquares / FrameSamples));
                    frameSquares = 0;
                    frameCount = 0;
                }
            }
        }

        if (frameCount >= FrameSamples / 2)
        {
            frameDbs.Add(PowerToDb(frameSquares / frameCount));
        }

        var peakDb = peak > 0 ? 20 * Math.Log10(peak / 32768.0) : -96;
        var rms = sampleCount > 0 ? Math.Sqrt(sumSquares / sampleCount) : 0;
        var rmsDb = rms > 0 ? 20 * Math.Log10(rms / 32768.0) : -96;

        var framePeakDb = frameDbs.Count > 0 ? frameDbs.Max() : -96;
        var meanPower = frameDbs.Count > 0
            ? frameDbs.Average(db => Math.Pow(10, db / 10))
            : 0;
        var frameMeanDb = meanPower > 0 ? 10 * Math.Log10(meanPower) : -96;
        var activeFrames = frameDbs.Count(db => db > -42);
        var zcr = sampleCount > 0 ? (double)zeroCrossings / sampleCount : 0;

        // Speech has bursts well above the noise floor (frame peak above frame
        // mean) and a low zero-crossing rate. Room hum sits around -45 dBFS and
        // uniform noise crosses zero constantly; both are rejected so the model
        // never invents text for an empty or noisy clip.
        var hasSpeech = framePeakDb > -38
            && activeFrames >= 5
            && framePeakDb - frameMeanDb > 2.0
            && zcr < 0.35;

        return new AudioStats(
            reader.TotalTime,
            peakDb,
            rmsDb,
            framePeakDb,
            frameMeanDb,
            zcr,
            activeFrames,
            hasSpeech);
    }

    private static double PowerToDb(double power) =>
        power > 0 ? 10 * Math.Log10(power / (32768.0 * 32768.0)) : -96;

    private sealed class DownmixSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private float[] _buffer = [];

        public DownmixSampleProvider(ISampleProvider source)
        {
            _source = source;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public int Read(Span<float> buffer)
        {
            var channels = _source.WaveFormat.Channels;
            if (channels <= 1)
            {
                return _source.Read(buffer);
            }

            var needed = buffer.Length * channels;
            if (_buffer.Length < needed)
            {
                _buffer = new float[needed];
            }

            var read = _source.Read(_buffer.AsSpan(0, needed));
            var frames = read / channels;
            for (var frame = 0; frame < frames; frame++)
            {
                var sum = 0f;
                for (var channel = 0; channel < channels; channel++)
                {
                    sum += _buffer[(frame * channels) + channel];
                }

                buffer[frame] = sum / channels;
            }

            return frames;
        }
    }
}
