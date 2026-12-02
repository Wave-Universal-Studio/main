using System.Buffers.Binary;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

public sealed class AdvancedPreviewPlaybackTests
{
    [Fact]
    public async Task AdvancedPlaybackUsesTheDiagnosticSessionAndSelectedOutput()
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        backend.Capture.Format = new WaveFormat(48000, 16, 1);
        await using var session = new MicrophoneTestSession(backend);
        await session.SelectAsync("input", "output");
        await session.RecordAsync();
        var bytes = new byte[backend.Capture.Format.BlockAlign * 16];
        for (int offset = 0; offset < bytes.Length; offset += 2)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset), 16000);
        backend.Capture.Receive!(bytes);
        await session.StopAsync();

        await session.PlayWithEffectsAsync(1,
            new(ParametricEqualizerSettings.Off, CompressorSettings.Off, new(true, -12)));
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Contains(backend.Calls, call => call.Operation == "playback" && call.Id == "output");
        Assert.Equal(bytes.Length, backend.Source!.Read(bytes));
        Assert.InRange(BinaryPrimitives.ReadInt16LittleEndian(bytes), (short)8229, (short)8232);
        await session.StopAsync();
        Assert.Equal(0, backend.Source.Read(bytes));
    }

    [Fact]
    public void AParametricHighPassProcessesTheRealPcm16Preview()
    {
        using var clip = new BoundedTestAudio(new WaveFormat(48000, 16, 1));
        var tone = new byte[96000];
        for (int frame = 0; frame < 48000; frame++)
            BinaryPrimitives.WriteInt16LittleEndian(tone.AsSpan(2 * frame),
                (short)Math.Round(16000 * Math.Sin(2 * Math.PI * 125 * frame / 48000)));
        clip.Append(tone);
        var settings = new PreviewEffectsSettings(
            new(true, [new(ParametricFilterType.HighPass, 1000)]), CompressorSettings.Off, LimiterSettings.Off);
        var processed = new byte[tone.Length];

        Assert.Equal(processed.Length, clip.CreatePlayback(1, () => true, effects: settings).Read(processed));

        double actual = Energy(processed.AsSpan(processed.Length / 2));
        double original = Energy(tone.AsSpan(tone.Length / 2));
        Assert.InRange(actual / original, 0.0001, 0.001);

        static double Energy(ReadOnlySpan<byte> frames)
        {
            double sum = 0;
            for (int offset = 0; offset < frames.Length; offset += 2)
            {
                double sample = BinaryPrimitives.ReadInt16LittleEndian(frames[offset..]);
                sum += sample * sample;
            }
            return sum;
        }
    }

    [Fact]
    public void PreviewLimiterKeepsStereoBalanceAfterTheDigitalLevel()
    {
        using var clip = new BoundedTestAudio(WaveFormat.CreateIeeeFloatWaveFormat(48000, 2));
        Span<byte> stereo = stackalloc byte[8];
        BinaryPrimitives.WriteSingleLittleEndian(stereo, 1f);
        BinaryPrimitives.WriteSingleLittleEndian(stereo[4..], .25f);
        clip.Append(stereo);
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, new(true, -12));

        var playback = clip.CreatePlayback(.5f, () => true, effects: settings);
        Assert.Equal(8, playback.Read(stereo));
        Assert.Equal(1, playback.LimiterFrames);
        Assert.Equal(0, playback.LimitedSamples);

        float left = BinaryPrimitives.ReadSingleLittleEndian(stereo);
        float right = BinaryPrimitives.ReadSingleLittleEndian(stereo[4..]);
        Assert.InRange(left, .2511f, .2512f);
        Assert.InRange(right / left, .2499f, .2501f);
    }

    [Fact]
    public void CompressorChangesPreviewPcmWithoutChangingTheOriginalClip()
    {
        using var clip = new BoundedTestAudio(WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        var original = new byte[4800];
        for (int offset = 0; offset < original.Length; offset += 4)
            BinaryPrimitives.WriteSingleLittleEndian(original.AsSpan(offset), .8f);
        clip.Append(original);
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, new(true, -24, 4, .1), LimiterSettings.Off);
        var processed = new byte[original.Length];
        Assert.Equal(processed.Length, clip.CreatePlayback(1, () => true, effects: settings).Read(processed));
        Assert.InRange(BinaryPrimitives.ReadSingleLittleEndian(processed.AsSpan(processed.Length - 4)), .09f, .15f);
        Assert.Equal(processed.Length, clip.CreatePlayback(1, () => true).Read(processed));
        Assert.Equal(original, processed);
    }

    [Fact]
    public void CancelingDuringPreviewReadClearsThePacketAndBypassPreservesOriginal()
    {
        using var clip = new BoundedTestAudio(new WaveFormat(48000, 16, 1));
        var bytes = new byte[] { 37, 0, 127, 7 };
        clip.Append(bytes);
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off);
        var output = new byte[bytes.Length];
        Assert.Equal(bytes.Length, clip.CreatePlayback(1, () => true, effects: settings).Read(output));
        Assert.Equal(bytes, output);

        int checks = 0;
        settings = settings with { Limiter = new(true, -12) };
        Assert.Equal(0, clip.CreatePlayback(1, () => ++checks == 1, effects: settings).Read(output));
        Assert.All(output, sample => Assert.Equal(0, sample));
    }
}
