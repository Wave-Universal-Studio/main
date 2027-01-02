using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Som de teste de canal do surround virtual (F10-I11): só PCM em memória.
public sealed class SurroundChannelTestTests
{
    [Fact]
    public void FrontLeftSoundsMostlyOnTheLeftAndIsDeterministic()
    {
        var settings = SpeakerShifterSettings.Default(SurroundLayout.Surround51);
        var samples = Samples(SurroundChannelTest.Create(settings, 0)!);

        var (left, right) = SpeakerShifter.PanGains(-30);
        float peakLeft = Peak(samples, 0), peakRight = Peak(samples, 1);
        // Um só canal: o nível é o do canal, sem a divisão da normalização.
        Assert.InRange(peakLeft, SurroundChannelTest.NoiseAmplitude * left * .9, SurroundChannelTest.NoiseAmplitude * left * 1.0001);
        Assert.Equal(right / left, peakRight / peakLeft, 4);
        Assert.Equal(samples, Samples(SurroundChannelTest.Create(settings, 0)!));
    }

    [Fact]
    public void DistanceDelaysAndAttenuatesWithoutCuttingTheTail()
    {
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround51);
        var near = Samples(SurroundChannelTest.Create(new(SurroundLayout.Surround51, placements), 0)!);
        placements[0] = new SpeakerPlacement(-30, distanceMeters: 10);
        var far = Samples(SurroundChannelTest.Create(new(SurroundLayout.Surround51, placements), 0)!);

        int delay = SpeakerShifter.DelayFramesFor(10, SurroundChannelTest.SampleRate);
        Assert.Equal(near.Length + delay * 2, far.Length);
        Assert.All(far[..(delay * 2)], sample => Assert.Equal(0, sample));
        for (int index = 0; index < near.Length; index += 997)
            Assert.Equal(near[index] / 10, far[index + delay * 2], 5);
    }

    [Fact]
    public void RotationMovesTheSoundToTheOtherSide()
    {
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround71);
        var turned = Samples(SurroundChannelTest.Create(
            new(SurroundLayout.Surround71, placements, listenerRotationDegrees: -90), 0)!);
        Assert.True(Peak(turned, 1) > Peak(turned, 0));
    }

    [Fact]
    public void MutedOrSilentChannelHasNothingToPlayAndLfeIsCentered()
    {
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround51);
        Assert.Null(SurroundChannelTest.Create(new(SurroundLayout.Surround51, placements), 3)); // LFE começa em volume 0.
        placements[1] = new SpeakerPlacement(30, muted: true);
        Assert.Null(SurroundChannelTest.Create(new(SurroundLayout.Surround51, placements), 1));

        placements[3] = new SpeakerPlacement(0, volume: 1);
        var low = Samples(SurroundChannelTest.Create(new(SurroundLayout.Surround51, placements), 3)!);
        Assert.True(Peak(low, 0) > .2f);
        Assert.Equal(Peak(low, 0), Peak(low, 1), 5);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SurroundChannelTest.Create(new(SurroundLayout.Surround51, placements), 6));
    }

    private static float[] Samples(SoundboardClip clip)
    {
        Assert.Equal(2, clip.Channels);
        Assert.Equal(SurroundChannelTest.SampleRate, clip.SampleRate);
        var samples = new float[clip.SampleCount];
        clip.CopySamples(samples);
        return samples;
    }

    private static float Peak(float[] stereo, int side)
    {
        float peak = 0;
        for (int index = side; index < stereo.Length; index += 2) peak = Math.Max(peak, Math.Abs(stereo[index]));
        return peak;
    }
}
