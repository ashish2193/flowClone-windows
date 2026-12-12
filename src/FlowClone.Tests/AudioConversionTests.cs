using System.Text;
using FlowClone.Audio;
using NAudio.Wave;

namespace FlowClone.Tests;

public class AudioConversionTests
{
    [Fact]
    public void Analyze_Silence_ReportsVeryLowPeak()
    {
        var wav = BuildWav(new short[16000]);

        var stats = AudioConversion.Analyze(wav);

        Assert.Equal(1.0, stats.Duration.TotalSeconds, precision: 1);
        Assert.True(stats.PeakDb < -45, $"Peak was {stats.PeakDb} dBFS");
        Assert.True(stats.RmsDb < -45);
        Assert.False(stats.HasSpeech);
    }

    [Fact]
    public void Analyze_UniformNoise_IsNotSpeech()
    {
        var random = new Random(42);
        var samples = new short[16000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)random.Next(-300, 300);
        }

        var stats = AudioConversion.Analyze(BuildWav(samples));

        Assert.False(stats.HasSpeech);
        Assert.True(stats.ZeroCrossingRate > 0.35, $"ZCR was {stats.ZeroCrossingRate:F2}");
    }

    [Fact]
    public void Analyze_QuietHum_IsNotSpeech()
    {
        var samples = new short[16000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(Math.Sin(2 * Math.PI * 120 * i / 16000.0) * 300);
        }

        var stats = AudioConversion.Analyze(BuildWav(samples));

        Assert.False(stats.HasSpeech);
        Assert.True(stats.FramePeakDb < -38, $"framePeak={stats.FramePeakDb:F1}");
    }

    [Fact]
    public void Analyze_GatedTone_IsSpeechLike()
    {
        var samples = new short[16000];
        for (var i = 0; i < samples.Length; i++)
        {
            var on = (i / 3200) % 2 == 0; // 200 ms on, 200 ms off
            samples[i] = on
                ? (short)(Math.Sin(2 * Math.PI * 440 * i / 16000.0) * 8000)
                : (short)0;
        }

        var stats = AudioConversion.Analyze(BuildWav(samples));

        Assert.True(stats.HasSpeech, $"framePeak={stats.FramePeakDb:F1} frameMean={stats.FrameMeanDb:F1} zcr={stats.ZeroCrossingRate:F2}");
    }

    [Fact]
    public void Analyze_Tone_ReportsExpectedPeak()
    {
        var samples = new short[8000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / 16000.0) * 16384);
        }

        var stats = AudioConversion.Analyze(BuildWav(samples));

        Assert.InRange(stats.PeakDb, -7.0, -5.5);
        Assert.InRange(stats.RmsDb, -11.0, -8.0);
    }

    [Fact]
    public void Convert_48kStereoFloat_Produces16kMonoPcm16()
    {
        const int sourceRate = 48000;
        const double seconds = 0.5;
        var frames = (int)(sourceRate * seconds);
        var samples = new float[frames * 2];
        for (var frame = 0; frame < frames; frame++)
        {
            var value = (float)(Math.Sin(2 * Math.PI * 220 * frame / sourceRate) * 0.4);
            samples[(frame * 2) + 0] = value;
            samples[(frame * 2) + 1] = value;
        }

        var raw = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, raw, 0, raw.Length);

        var wav = AudioConversion.ToWav16kMono(raw, WaveFormat.CreateIeeeFloatWaveFormat(sourceRate, 2));

        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal(16000, reader.WaveFormat.SampleRate);
        Assert.Equal(1, reader.WaveFormat.Channels);
        Assert.Equal(16, reader.WaveFormat.BitsPerSample);
        Assert.InRange(reader.TotalTime.TotalSeconds, 0.45, 0.55);

        var stats = AudioConversion.Analyze(wav);
        Assert.True(stats.PeakDb > -20);
    }

    [Fact]
    public void Convert_AlreadyTargetFormat_PreservesDuration()
    {
        var samples = new short[16000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(Math.Sin(2 * Math.PI * 300 * i / 16000.0) * 8000);
        }

        var source = BuildWav(samples);
        var raw = source.AsSpan(44).ToArray(); // strip 44-byte RIFF header

        var wav = AudioConversion.ToWav16kMono(raw, new WaveFormat(16000, 16, 1));

        using var reader = new WaveFileReader(new MemoryStream(wav));
        Assert.Equal(16000, reader.WaveFormat.SampleRate);
        Assert.Equal(1, reader.WaveFormat.Channels);
        Assert.InRange(reader.TotalTime.TotalSeconds, 0.97, 1.03);
    }

    [Fact]
    public void ApplySpeechGain_QuietSpeech_IsRaisedAndPassesTheGate()
    {
        // ~-34 dBFS peaks, like the quiet USB microphone.
        var samples = new short[16000];
        for (var i = 0; i < samples.Length; i++)
        {
            var on = (i / 3200) % 2 == 0;
            samples[i] = on
                ? (short)(Math.Sin(2 * Math.PI * 440 * i / 16000.0) * 600)
                : (short)0;
        }

        var gain = AudioConversion.ApplySpeechGain(BuildWav(samples));
        var stats = AudioConversion.Analyze(gain.Wav);

        Assert.InRange(gain.GainDb, 20, 30);
        Assert.InRange(stats.PeakDb, -8.0, -4.0);
        Assert.True(stats.HasSpeech, $"framePeak={stats.FramePeakDb:F1} frameMean={stats.FrameMeanDb:F1}");
    }

    [Fact]
    public void ApplySpeechGain_LoudAudio_IsUnchanged()
    {
        var samples = new short[8000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / 16000.0) * 20000);
        }

        var wav = BuildWav(samples);
        var gain = AudioConversion.ApplySpeechGain(wav);

        Assert.Equal(0, gain.GainDb);
        Assert.Same(wav, gain.Wav);
    }

    [Fact]
    public void ApplySpeechGain_Silence_IsUnchanged()
    {
        var wav = BuildWav(new short[8000]);
        var gain = AudioConversion.ApplySpeechGain(wav);

        Assert.Equal(0, gain.GainDb);
        Assert.Same(wav, gain.Wav);
    }

    [Fact]
    public void ApplySpeechGain_DeadMicrophone_IsNotAmplified()
    {
        var samples = new short[8000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = 5;
        }

        var gain = AudioConversion.ApplySpeechGain(BuildWav(samples));

        Assert.Equal(0, gain.GainDb);
    }

    [Fact]
    public void ApplySpeechGain_IsCappedAtThirtyDecibels()
    {
        var samples = new short[8000];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / 16000.0) * 200);
        }

        var gain = AudioConversion.ApplySpeechGain(BuildWav(samples));
        var stats = AudioConversion.Analyze(gain.Wav);

        Assert.InRange(gain.GainDb, 29.9, 30.1);
        Assert.InRange(stats.PeakDb, -15.5, -13.0);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.001f, 0f)]
    [InlineData(0.01f, 0.333f)]
    [InlineData(1f, 1f)]
    public void ToMeterLevel_UsesDecibelScale(float amplitude, float expected)
    {
        Assert.InRange(AudioConversion.ToMeterLevel(amplitude), expected - 0.03f, expected + 0.03f);
    }

    private static byte[] BuildWav(short[] samples, int sampleRate = 16000, short channels = 1, short bits = 16)
    {
        var dataSize = samples.Length * sizeof(short);
        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * bits / 8);
        writer.Write((short)(channels * bits / 8));
        writer.Write(bits);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);

        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
