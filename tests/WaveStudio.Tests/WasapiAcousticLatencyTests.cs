using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed class WasapiAcousticLatencyTests
{
    [Theory]
    [InlineData(44100, 0, 2871, .008f)]
    [InlineData(48000, 1, 4213, -.002f)]
    [InlineData(48000, 2, 3839, .001f)]
    public void DetectsQuietOrInvertedMarkerAtNonAlignedOffsets(int rate, int marker, int offset, float amplitude)
    {
        var probe = WasapiAcousticSignal.Create(rate, marker);
        var samples = Noise(rate / 5);
        for (int i = 0; i < probe.Length; i++)
            samples[offset + i] += probe[i] * amplitude / .04f + .001f;

        var match = WasapiAcousticSignal.Find(probe, samples, 0, samples.Length - probe.Length, rate, out var score);

        Assert.NotNull(match);
        Assert.InRange(match.Value.Frame, offset - 1, offset + 1);
        Assert.InRange(match.Value.Correlation, .90, 1);
        Assert.Equal(WasapiAcousticDetectionStatus.Accepted, score.Status);
        Assert.Equal(match.Value.Correlation, score.BestCorrelation);
    }

    [Fact]
    public void RejectsSilenceUnrelatedAudioAndAmbiguousCopies()
    {
        const int rate = 48000;
        var probe = WasapiAcousticSignal.Create(rate, 0);
        var samples = Noise(rate / 4);
        Assert.Null(WasapiAcousticSignal.Find(probe, new float[samples.Length], 0, 8000, rate, out var silence));
        Assert.Equal(WasapiAcousticDetectionStatus.NoSignalVariation, silence.Status);
        Assert.Null(silence.BestCorrelation);
        Assert.Null(WasapiAcousticSignal.Find(probe, samples, 0, 8000, rate, out _));

        for (int i = 0; i < probe.Length; i++)
        {
            samples[2207 + i] += probe[i] * .1f;
            samples[5251 + i] += probe[i] * .1f;
        }
        Assert.Null(WasapiAcousticSignal.Find(probe, samples, 0, 8000, rate, out var ambiguous));
        Assert.Equal(WasapiAcousticDetectionStatus.AmbiguousPeak, ambiguous.Status);
        Assert.InRange(ambiguous.BestCorrelation!.Value, .99, 1);
        Assert.InRange(ambiguous.CompetingCorrelation!.Value, .99, 1);
    }

    [Fact]
    public void ReportsMatchedLevelFloorEvenForAWellShapedMarker()
    {
        const int rate = 48000;
        var probe = WasapiAcousticSignal.Create(rate, 1);
        var samples = new float[2000];
        for (int i = 0; i < probe.Length; i++)
            samples[331 + i] = probe[i] * .0005f;

        Assert.Null(WasapiAcousticSignal.Find(probe, samples, 0, 800, rate, out var score));
        Assert.Equal(WasapiAcousticDetectionStatus.MatchedRmsBelowMinimum, score.Status);
        Assert.InRange(score.MaxMatchedRms!.Value, .000010, .000020);
        Assert.Null(score.BestCorrelation);
    }

    [Fact]
    public void ReportsLowCorrelationWhenUnrelatedSignalHasEnoughMatchedEnergy()
    {
        const int rate = 48000;
        var probe = WasapiAcousticSignal.Create(rate, 2);
        var samples = Noise(2000);
        for (int i = 0; i < samples.Length; i++) samples[i] *= 50;

        Assert.Null(WasapiAcousticSignal.Find(probe, samples, 0, 400, rate, out var score));
        Assert.Equal(WasapiAcousticDetectionStatus.CorrelationBelowMinimum, score.Status);
        Assert.InRange(score.BestCorrelation!.Value, .05, .25);
        Assert.InRange(score.BestMatchedRms!.Value, .00004, .002);
    }

    [Fact]
    public void ReportsMissingCoverageSeparatelyFromWeakSignal()
    {
        const int rate = 48000;
        var probe = WasapiAcousticSignal.Create(rate, 0);
        Assert.Null(WasapiAcousticSignal.Find(probe, new float[2000], 0, 2000, rate, out var score));
        Assert.Equal(WasapiAcousticDetectionStatus.InvalidSearchWindow, score.Status);
        Assert.Null(score.MaxMatchedRms);
    }

    [Fact]
    public void AcceptedSignalScoreCannotReplaceAMarkerWithInvalidTiming()
    {
        var timing = new WasapiAcousticTimingResult(60, 59, 61, 75, 74, 76);
        var score = new WasapiAcousticScore(WasapiAcousticDetectionStatus.Accepted, .001, .8, .2, .001);
        var result = new WasapiAcousticReport(true, 3, 200, 96000, true, true, true, null, null,
            [new(1, 1, 0, .8, .2, .001, timing), new(2, 1, 0, .8, .2, .001, timing)],
            [new(1, 1, 0, score, true), new(2, 1, 0, score, true), new(3, 1, 0, score, false)]);

        Assert.False(result.Measured);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void EveryStimulusHasFixedPeakAndDuration(int rate)
    {
        for (int i = 0; i < 3; i++)
        {
            var probe = WasapiAcousticSignal.Create(rate, i);
            Assert.InRange(probe.Length, rate * .017, rate * .019);
            Assert.InRange(probe.Max(MathF.Abs), .035f, .04f);
            Assert.Equal(0f, probe[0]);
            Assert.Equal(0f, probe[^1]);
        }
    }

    [Fact]
    public void ReportsSubmissionAndAvailabilityBoundsOnTheSameClock()
    {
        // Início do marcador 5 ms dentro do pacote. A entrega foi observada 16 ms depois.
        var result = WasapiAcousticTiming.Measure(240, 48000, new(1_000_000, 1_000_100),
            new(0, 480, 1_140_000, 1_180_000, 1_350_000));
        Assert.NotNull(result);
        Assert.Equal(18.995, result.Value.FrameTimestampMs, 3);
        Assert.Equal(18.99, result.Value.FrameTimestampLowerMs, 3);
        Assert.Equal(19.0, result.Value.FrameTimestampUpperMs, 3);
        Assert.Equal(34.995, result.Value.ReadObservedMs, 3);
        Assert.Equal(17.99, result.Value.AvailabilityLowerMs, 3);
        Assert.Equal(35.0, result.Value.AvailabilityUpperMs, 3);
    }

    [Fact]
    public void RejectsCaptureFromBeforeSubmissionOrOutsidePacket()
    {
        var packet = new WasapiAcousticPacket(0, 480, 900_000, 950_000, 1_000_000);
        Assert.Null(WasapiAcousticTiming.Measure(240, 48000, new(1_000_000, 1_000_100), packet));
        Assert.Null(WasapiAcousticTiming.Measure(480, 48000, new(850_000, 850_100), packet));
    }

    private static float[] Noise(int length)
    {
        var random = new Random(8314);
        return Enumerable.Range(0, length).Select(_ => (float)(random.NextDouble() - .5) * .0002f).ToArray();
    }
}
