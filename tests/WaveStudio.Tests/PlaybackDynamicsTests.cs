using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

public sealed class PlaybackDynamicsTests
{
    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void CompressorFollowsHardKneeAndTracksTheLouderChannel(int rate)
    {
        var compressor = new PeakCompressor(rate, new(true, thresholdDb: -20, ratio: 4, attackMs: 5));
        float left = .05f, right = -.08f;
        compressor.ProcessFrame(ref left, ref right);
        Assert.Equal(.05f, left);
        Assert.Equal(-.08f, right);
        Assert.Equal(0, compressor.GainReductionDb);

        for (int i = 0; i < rate; i++)
        {
            left = .1f;
            right = -.5f;
            compressor.ProcessFrame(ref left, ref right);
        }

        double expectedReduction = (20 * Math.Log10(.5) + 20) * .75;
        var expectedRight = (float)(-.5 * Math.Pow(10, -expectedReduction / 20));
        Assert.InRange(compressor.GainReductionDb, expectedReduction - .005, expectedReduction + .005);
        Assert.InRange(right, expectedRight - .0001f, expectedRight + .0001f);
        Assert.InRange(left / right, -.200001f, -.199999f);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void CompressorAttackAndReleaseUseTimeConstantsInMilliseconds(int rate)
    {
        var compressor = new PeakCompressor(rate, new(true, thresholdDb: -20, ratio: 2, attackMs: 20, releaseMs: 100));
        float left = 1, right = 0;
        compressor.ProcessFrame(ref left, ref right);
        Assert.InRange(left, .99f, 1);
        for (int i = 1; i < rate / 50; i++)
        {
            left = 1;
            compressor.ProcessFrame(ref left, ref right);
        }
        Assert.InRange(compressor.GainReductionDb, 6.31, 6.33);

        for (int i = 0; i < rate / 10; i++)
        {
            left = 0;
            compressor.ProcessFrame(ref left, ref right);
        }
        Assert.InRange(compressor.GainReductionDb, 2.32, 2.34);
        Assert.Equal(0, right);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void LimiterCatchesImmediatePeaksAndReleasesWithStereoLinkedGain(int rate)
    {
        var limiter = new PeakLimiter(rate, new(true, ceilingDb: -1, releaseMs: 20));
        float left = .5f, right = -2;
        limiter.ProcessFrame(ref left, ref right);

        float ceiling = (float)Math.Pow(10, -1d / 20);
        Assert.Equal(-ceiling, right);
        Assert.Equal(ceiling / 4, left);
        Assert.Equal(1, limiter.LimitedFrames);

        left = .5f;
        right = -.25f;
        limiter.ProcessFrame(ref left, ref right);
        Assert.InRange(left, ceiling / 4, ceiling / 4 + .001f);
        Assert.Equal(-left / 2, right);

        for (int i = 1; i < rate / 50; i++)
        {
            left = .5f;
            right = 0;
            limiter.ProcessFrame(ref left, ref right);
        }
        Assert.InRange(left, .397f, .399f);
        Assert.Equal(1, limiter.LimitedFrames);
    }

    [Fact]
    public void RatioOneAndBypassedDynamicsAreNeutral()
    {
        var ratioOne = new PeakCompressor(48000, new(true, thresholdDb: -60, ratio: 1));
        var disabled = new PeakCompressor(48000, CompressorSettings.Off);
        var limiter = new PeakLimiter(48000, LimiterSettings.Off);

        float left = -0f, right = 2;
        ratioOne.ProcessFrame(ref left, ref right);
        disabled.ProcessFrame(ref left, ref right);
        limiter.ProcessFrame(ref left, ref right);

        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(left));
        Assert.Equal(2, right);
        Assert.Equal(0, ratioOne.GainReductionDb);
        Assert.Equal(0, disabled.GainReductionDb);
        Assert.Equal(0, limiter.LimitedFrames);
    }

    [Fact]
    public void InvalidSamplesDoNotPoisonDynamicsState()
    {
        var compressor = new PeakCompressor(48000, new(true));
        var limiter = new PeakLimiter(48000, new(true));

        float left = float.NaN, right = float.PositiveInfinity;
        compressor.ProcessFrame(ref left, ref right);
        Assert.Equal(0, left);
        Assert.Equal(0, right);

        left = float.NegativeInfinity;
        right = .05f;
        limiter.ProcessFrame(ref left, ref right);
        compressor.ProcessFrame(ref left, ref right);
        Assert.Equal(0, left);
        Assert.Equal(.05f, right);
        Assert.Equal(0, compressor.GainReductionDb);
        Assert.Equal(0, limiter.LimitedFrames);
    }

    [Fact]
    public void PublicSettingsValidateLimits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompressorSettings(true, thresholdDb: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompressorSettings(true, thresholdDb: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompressorSettings(true, ratio: .99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompressorSettings(true, attackMs: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompressorSettings(true, releaseMs: 1001));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(true, ceilingDb: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(true, releaseMs: double.PositiveInfinity));
        Assert.Throws<NotSupportedException>(() => new PeakCompressor(16000, CompressorSettings.Off));
        Assert.Throws<NotSupportedException>(() => new PeakLimiter(16000, LimiterSettings.Off));
    }

    [Fact]
    public Task ProcessingFrameAllocatesNothing() =>
        AllocationIsolation.Run<PlaybackDynamicsTests>(MeasureAllocation, TestContext.Current.CancellationToken);

    private static void MeasureAllocation()
    {
        var equalizer = new ParametricEqualizer(48000, 2, new(true, [new(ParametricFilterType.Peak, 1000, 9)]));
        var compressor = new PeakCompressor(48000, new(true));
        var limiter = new PeakLimiter(48000, new(true, ceilingDb: -6));

        void ProcessFrames()
        {
            for (int i = 0; i < 4096; i++)
            {
                float left = equalizer.Process(i % 2 == 0 ? 2 : -2, 0);
                float right = equalizer.Process(.25f, 1);
                compressor.ProcessFrame(ref left, ref right);
                limiter.ProcessFrame(ref left, ref right);
            }
        }

        ProcessFrames();
        long before = GC.GetAllocatedBytesForCurrentThread();
        ProcessFrames();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.True(compressor.GainReductionDb > 0);
        Assert.True(limiter.LimitedFrames > 0);
    }
}
