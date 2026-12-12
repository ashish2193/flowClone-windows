using System.Text;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace FlowClone.Audio;

public sealed record GainResult(byte[] Wav, double GainDb);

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

    /// <summary>
    /// Raises a very quiet microphone to a usable level. USB headsets and some
    /// laptop arrays can peak 25-30 dB below normal speech even at 100% Windows
    /// volume; the fixed speech gate then rejects real words, and the model gets
    /// an almost silent clip. Gain is capped and never applied to near-silence,
    /// so dead microphones and loud inputs are left untouched.
    /// </summary>
    public static GainResult ApplySpeechGain(
        byte[] wav,
        double targetPeakDb = -6.0,
        double maxGainDb = 30.0,
        double minPeakDb = -70.0)
    {
        if (!TryFindPcm16Mono(wav, out var dataOffset, out var dataLength))
        {
            return new GainResult(wav, 0);
        }

        var peak = 0;
        for (var i = 0; i + 1 < dataLength; i += 2)
        {
            var sample = (short)(wav[dataOffset + i] | (wav[dataOffset + i + 1] << 8));
            var magnitude = Math.Abs((int)sample);
            if (magnitude > peak)
            {
                peak = magnitude;
            }
        }

        if (peak == 0)
        {
            return new GainResult(wav, 0);
        }

        var peakDb = 20 * Math.Log10(peak / 32768.0);
        if (peakDb >= targetPeakDb || peakDb < minPeakDb)
        {
            return new GainResult(wav, 0);
        }

        var gain = Math.Min(
            Math.Pow(10, (targetPeakDb - peakDb) / 20),
            Math.Pow(10, maxGainDb / 20));

        var result = (byte[])wav.Clone();
        for (var i = 0; i + 1 < dataLength; i += 2)
        {
            var sample = (short)(wav[dataOffset + i] | (wav[dataOffset + i + 1] << 8));
            var scaled = (int)Math.Round(sample * gain);
            var clamped = (short)Math.Clamp(scaled, short.MinValue, short.MaxValue);
            result[dataOffset + i] = (byte)(clamped & 0xFF);
            result[dataOffset + i + 1] = (byte)((clamped >> 8) & 0xFF);
        }

        return new GainResult(result, 20 * Math.Log10(gain));
    }

    /// <summary>Maps a linear 0..1 peak to a -60..0 dBFS meter scale.</summary>
    public static float ToMeterLevel(float amplitude)
    {
        if (amplitude <= 0f)
        {
            return 0f;
        }

        var db = 20 * Math.Log10(amplitude);
        return (float)Math.Clamp((db + 60) / 60, 0, 1);
    }

    private static bool TryFindPcm16Mono(byte[] wav, out int dataOffset, out int dataLength)
    {
        dataOffset = 0;
        dataLength = 0;

        if (wav.Length < 44 ||
            wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F' ||
            wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E')
        {
            return false;
        }

        var isPcm16Mono = false;
        var position = 12;
        while (position + 8 <= wav.Length)
        {
            var id = Encoding.ASCII.GetString(wav, position, 4);
            var size = BitConverter.ToInt32(wav, position + 4);
            var body = position + 8;

            if (id == "fmt ")
            {
                if (size < 16 || body + 16 > wav.Length)
                {
                    return false;
                }

                var format = BitConverter.ToInt16(wav, body);
                var channels = BitConverter.ToInt16(wav, body + 2);
                var bits = BitConverter.ToInt16(wav, body + 14);
                isPcm16Mono = format == 1 && channels == 1 && bits == 16;
            }
            else if (id == "data")
            {
                if (!isPcm16Mono)
                {
                    return false;
                }

                dataOffset = body;
                dataLength = Math.Min(size, wav.Length - body);
                return dataLength > 0;
            }

            position = body + size + (size & 1);
        }

        return false;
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

        // Speech is a burst above the recording's own noise floor. Using a
        // relative floor (20th percentile) instead of a fixed -38 dBFS gate
        // keeps very quiet USB microphones working while still rejecting room
        // hum, steady noise and a lone click. Uniform noise is rejected by ZCR.
        var sortedFrames = frameDbs.OrderBy(db => db).ToList();
        var noiseFloorDb = sortedFrames.Count > 0
            ? sortedFrames[Math.Clamp((int)(sortedFrames.Count * 0.2), 0, sortedFrames.Count - 1)]
            : -96;
        var speechFrames = frameDbs.Count(db => db > noiseFloorDb + 6);
        var peakOverMean = framePeakDb - frameMeanDb;

        var hasSpeech = (framePeakDb > -38 || framePeakDb - noiseFloorDb > 8)
            && speechFrames >= 5
            && peakOverMean > 2.0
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
