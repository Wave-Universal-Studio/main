using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

public sealed class LivePlaybackEffectsTests
{
    private const int Rate = 48000;
    private const int FadeFrames = 240;

    [Fact]
    public void StartsNeutralAndProtectsTheFloatOutput()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        float[] audio = [-0f, float.Epsilon, -.75f, .5f, float.NaN, -.25f, .3f, float.PositiveInfinity,
            float.MaxValue, .1f, -2f, .5f];

        effects.Process(audio);

        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(audio[0]));
        Assert.Equal(new[] { -0f, float.Epsilon, -.75f, .5f, 0f, -.25f, .3f, 0f, 0f, .1f, -1f, .25f }, audio);
    }

    [Theory]
    [InlineData(44100, 1, GraphicEqualizerMode.Basic)]
    [InlineData(48000, 2, GraphicEqualizerMode.Advanced)]
    public void AttenuatesTheSelectedGraphicBand(int rate, int channels, GraphicEqualizerMode mode)
    {
        var effects = new LivePlaybackEffects(rate, channels);
        int bands = mode == GraphicEqualizerMode.Basic ? 10 : 31;
        double[] gains = new double[bands];
        gains[mode == GraphicEqualizerMode.Basic ? 5 : 17] = -12;
        effects.Publish(new(true, gains, 0, mode), null, bypass: false);

        Assert.InRange(MeasureGain(effects, rate, channels, 1000), -12.1, -11.9);
        Assert.InRange(MeasureGain(effects, rate, channels, 200), -.5, 0);
    }

    [Fact]
    public void AppliesParametricFiltersWithoutCrossingStereoChannels()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)]);
        effects.Publish(null, new(equalizer, CompressorSettings.Off, LimiterSettings.Off), bypass: false);

        Assert.InRange(MeasureGain(effects, Rate, 2, 1000), 5.99, 6.01);
    }

    [Fact]
    public void CompressesStereoWithGainLinkedToTheLouderChannel()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        effects.Publish(null, new(ParametricEqualizerSettings.Off,
            new CompressorSettings(true, thresholdDb: -20, ratio: 4, attackMs: 1), LimiterSettings.Off), bypass: false);

        var audio = StereoConstant(Rate, .8f, -.2f);
        effects.Process(audio);

        Assert.InRange(audio[^2], .16f, .18f);
        Assert.Equal(-audio[^2] / 4, audio[^1], 6);
    }

    [Fact]
    public void AppliesLimiterAfterTheGraphicEqualizer()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        var dynamics = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            new LimiterSettings(true, ceilingDb: -6));
        effects.Publish(GraphicPreamp(-3), dynamics, bypass: false);

        var signal = StereoConstant(FadeFrames + 2, .8f, -.2f);
        effects.Process(signal);
        Assert.InRange(signal[^2], .50118f, .50120f);
        Assert.Equal(-signal[^2] / 4, signal[^1], 6);

        effects.Publish(GraphicPreamp(-12), dynamics, bypass: false);
        signal = StereoConstant(FadeFrames + 2, .8f, -.2f);
        effects.Process(signal);
        Assert.InRange(signal[^2], .20094f, .20096f);
        Assert.Equal(-signal[^2] / 4, signal[^1], 6);
    }

    [Fact]
    public void CrossfadeSpansFiveMillisecondsAndUsesOneWeightPerFrame()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        effects.Process([0f, 0f]);
        effects.Publish(GraphicPreamp(-12), null, bypass: false);
        var audio = StereoConstant(FadeFrames + 1, .8f, -.2f);

        effects.Process(audio.AsSpan(0, 154));
        effects.Process(audio.AsSpan(154));

        Assert.Equal(.8f, audio[0]);
        Assert.Equal(-.2f, audio[1]);
        Assert.InRange(audio[2 * 120], .498f, .500f);
        Assert.InRange(audio[^4], .20094f, .20096f);
        Assert.Equal(audio[^4], audio[^2]);
        for (int frame = 0; frame < audio.Length / 2; frame++)
            Assert.Equal(-audio[2 * frame] / 4, audio[2 * frame + 1], 6);

        effects.Publish(GraphicPreamp(-12), null, bypass: true);
        audio = StereoConstant(FadeFrames + 1, .8f, -.2f);
        effects.Process(audio);
        Assert.InRange(audio[0], .20094f, .20096f);
        Assert.Equal(.8f, audio[^2]);
        Assert.Equal(-.2f, audio[^1]);
    }

    [Fact]
    public async Task PublicationDuringFadePreservesTransitionAndAppliesTheNewestSnapshot()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        effects.Process([0f, 0f]);
        effects.Publish(GraphicPreamp(-12), null, bypass: false);
        var audio = StereoConstant(2 * FadeFrames + 1, .8f, -.2f);
        effects.Process(audio.AsSpan(0, 2 * 120));

        await Task.Run(() =>
        {
            effects.Publish(GraphicPreamp(-30), null, bypass: false);
            effects.Publish(GraphicPreamp(-6), null, bypass: false);
        }, TestContext.Current.CancellationToken);
        effects.Process(audio.AsSpan(2 * 120));

        Assert.InRange(audio[2 * 120], .498f, .500f);
        Assert.InRange(audio[2 * (FadeFrames - 1)], .20094f, .20096f);
        Assert.Equal(audio[2 * (FadeFrames - 1)], audio[2 * FadeFrames]);
        Assert.InRange(audio[2 * 360], .300f, .303f);
        Assert.InRange(audio[^2], .40094f, .40096f);
    }

    [Fact]
    public void InvalidPublicationPreservesThePreviouslyPublishedEffect()
    {
        var effects = new LivePlaybackEffects(Rate, 1);
        effects.Publish(GraphicPreamp(-6), null, bypass: false);
        var equalizer = new ParametricEqualizerSettings(true, [], -12);
        Assert.Throws<ArgumentException>(() => effects.Publish(GraphicPreamp(-12),
            new(equalizer, CompressorSettings.Off, LimiterSettings.Off), bypass: false));

        var audio = StereoConstant(FadeFrames + 1, .8f, .8f);
        effects.Process(audio);

        Assert.InRange(audio[^1], .40094f, .40096f);
    }

    [Fact]
    public void RejectsAPartialStereoFrameBeforeEditingSamplesOrAdvancingFade()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        effects.Publish(GraphicPreamp(-12), null, bypass: false);
        float[] partial = [.8f, -.2f, .6f];

        Assert.Throws<ArgumentException>(() => effects.Process(partial));
        Assert.Equal(new[] { .8f, -.2f, .6f }, partial);
        effects.Process(partial.AsSpan(0, 2));
        Assert.InRange(partial[0], .20094f, .20096f);
        Assert.Equal(-partial[0] / 4, partial[1], 6);
        Assert.Equal(.6f, partial[2]);
    }

    [Fact]
    public void LimitsAnOverloadedReplacementBeforeMixingTheFade()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        effects.Process([0f, 0f]);
        var equalizer = new ParametricEqualizerSettings(true,
            Enumerable.Repeat(new ParametricFilterSettings(ParametricFilterType.LowShelf, 1000, 15), 16));
        effects.Publish(null, new(equalizer, CompressorSettings.Off, LimiterSettings.Off), bypass: false);
        var audio = StereoConstant(Rate, .75f, -.1875f);

        effects.Process(audio);

        Assert.Equal(.75f, audio[0]);
        for (int frame = 1; frame < FadeFrames; frame++)
        {
            float previous = audio[2 * (frame - 1)];
            float current = audio[2 * frame];
            Assert.InRange(Math.Abs(current - previous), 0, .016f);
        }
        for (int frame = 0; frame < audio.Length / 2; frame++)
        {
            float left = audio[2 * frame];
            Assert.InRange(left, -1, 1);
            Assert.Equal(-left / 4, audio[2 * frame + 1], 6);
        }
        Assert.InRange(audio[^2], .99999f, 1);
    }

    // A medição exata roda isolada em subprocesso, como as demais afetadas pela supercontagem do CoreCLR 10 sob BGC.
    [Fact]
    public Task ProcessDoesNotAllocateWhenAdoptingASnapshotFadingOrRunningSteady() =>
        AllocationIsolation.Run<LivePlaybackEffectsTests>(MeasureAllocation, TestContext.Current.CancellationToken);

    private static void MeasureAllocation()
    {
        var effects = new LivePlaybackEffects(Rate, 2);
        var settings = new GraphicEqualizerSettings(true, Enumerable.Repeat(-1d, 31), 0, GraphicEqualizerMode.Advanced);
        var dynamics = new PreviewEffectsSettings(ParametricEqualizerSettings.Off,
            new CompressorSettings(true), new LimiterSettings(true));
        var audio = StereoConstant(128, .2f, -.05f);
        effects.Publish(settings, dynamics, bypass: false);
        for (int iteration = 0; iteration < 128; iteration++)
            effects.Process(audio);

        effects.Publish(settings, dynamics, bypass: false);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int iteration = 0; iteration < 256; iteration++)
            effects.Process(audio);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static GraphicEqualizerSettings GraphicPreamp(double db) => new(true, new double[10], db);

    private static float[] StereoConstant(int frames, float left, float right)
    {
        var audio = new float[frames * 2];
        for (int frame = 0; frame < audio.Length; frame += 2)
        {
            audio[frame] = left;
            audio[frame + 1] = right;
        }
        return audio;
    }

    private static double MeasureGain(LivePlaybackEffects effects, int rate, int channels, int frequency)
    {
        var audio = new float[rate * channels];
        for (int frame = 0; frame < rate; frame++)
            audio[frame * channels] = (float)(.05 * Math.Sin(2 * Math.PI * frequency * frame / rate));

        effects.Process(audio);

        double energy = 0;
        for (int frame = rate / 2; frame < rate; frame++)
        {
            float left = audio[frame * channels];
            energy += left * (double)left;
            if (channels == 2)
                Assert.Equal(0f, audio[frame * channels + 1]);
        }

        double expectedInputEnergy = (.05 * .05 / 2) * (rate / 2);
        return 10 * Math.Log10(energy / expectedInputEnergy);
    }
}
