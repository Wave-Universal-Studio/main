using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

public sealed class MicrophoneDynamicsTests
{
    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void OffAndBypassPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        var activeButBypassed = new MicrophoneDynamicsSettings(
            new(true), 30, new(true), new(true), ceilingDb: -24, bypass: true);
        var neutralControls = new MicrophoneDynamicsSettings(
            new(true, rangeDb: 0), 0, new(true, ratio: 1), new(true, mix: 0), ceilingDb: -24);
        var neutralIntensity = new MicrophoneDynamicsSettings(saturation: new(true, intensity: 0));
        foreach (var settings in new[] { MicrophoneDynamicsSettings.Off, activeButBypassed, neutralControls, neutralIntensity })
        {
            var processor = new MicrophoneDynamics(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            var meters = processor.Process(pcm);

            Assert.False(settings.IsActive);
            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
            Assert.Equal(new MicrophoneDynamicsMeters(1.25f, 1.25f, 0, 0), meters);
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(12.5)]
    [InlineData(15)]
    [InlineData(20)]
    [InlineData(25)]
    [InlineData(30)]
    public void BoostAppliesLinearGainBeforeTheMeteredOutputCeiling(double db)
    {
        var processor = new MicrophoneDynamics(48000, 2, new(boostDb: db, ceilingDb: -6));
        float[] pcm = [.001f, -.002f, 1, -.25f, .05f, -.1f];

        var meters = processor.Process(pcm);

        var multiplier = (float)Math.Pow(10, db / 20);
        var ceiling = (float)Math.Pow(10, -6d / 20);
        Assert.Equal(.001f * multiplier, pcm[0], 6);
        Assert.Equal(-.002f * multiplier, pcm[1], 6);
        Assert.Equal(ceiling, pcm[2]);
        Assert.Equal(-ceiling / 4, pcm[3]);
        Assert.All(pcm, sample => Assert.InRange(sample, -ceiling, ceiling));
        Assert.Equal(1, meters.InputPeak);
        Assert.Equal(ceiling, meters.OutputPeak);
        Assert.Equal(0, meters.CompressorGainReductionDb);
        Assert.Equal(db >= 15 ? 2 : 1, meters.LimitedFrames);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void GateUsesLinkedDetectionHysteresisHoldAndTimedGainRamps(int rate)
    {
        var processor = new MicrophoneDynamics(rate, 2, new(gate: new(true,
            thresholdDb: -20, attackMs: 10, holdMs: 20, releaseMs: 50, hysteresisDb: 6, rangeDb: 40)));
        float[] betweenThresholds = [.06f, -.03f];
        processor.Process(betweenThresholds);
        Assert.Equal(.0006f, betweenThresholds[0], 7);
        Assert.Equal(-.0003f, betweenThresholds[1], 7);

        float[] opening = Stereo(rate / 100, .02f, -.2f);
        processor.Process(opening);
        Assert.InRange(opening[0], .00023f, .00026f);
        Assert.InRange(opening[^1], -.128f, -.126f);
        Assert.Equal(-opening[^1] / 10, opening[^2], 6);

        float[] hysteresis = Stereo(rate / 10, .06f, -.03f);
        processor.Process(hysteresis);
        Assert.Equal(.06f, hysteresis[^2], 5);

        float[] hold = Stereo(rate / 50, .02f, -.01f);
        processor.Process(hold);
        Assert.Equal(.02f, hold[^2], 5);

        float[] release = Stereo(rate / 20, .02f, -.01f);
        processor.Process(release);
        Assert.InRange(release[^2], .00746f, .00750f);

        float[] closed = Stereo(rate, .02f, -.01f);
        processor.Process(closed);
        Assert.Equal(.0002f, closed[^2], 7);
    }

    [Fact]
    public void GateHoldRestartsAfterLevelRecoversAndZeroHoldClosesImmediately()
    {
        var settings = new MicrophoneGateSettings(true, thresholdDb: -20, attackMs: .1,
            holdMs: 20, releaseMs: 5, hysteresisDb: 6, rangeDb: 40);
        var processor = new MicrophoneDynamics(48000, 1, new(gate: settings));
        processor.Process(Constant(480, .2f));
        processor.Process(Constant(959, .02f));
        processor.Process(Constant(1, .06f));
        var held = Constant(960, .02f);
        processor.Process(held);
        Assert.All(held, sample => Assert.Equal(.02f, sample, 6));
        float[] released = [.02f];
        processor.Process(released);
        Assert.True(released[0] < .01999f);

        var noHold = new MicrophoneDynamics(48000, 1, new(gate: new(true, thresholdDb: -20,
            attackMs: .1, holdMs: 0, releaseMs: 5, hysteresisDb: 0)));
        noHold.Process(Constant(480, .2f));
        float[] single = [.02f];
        noHold.Process(single);
        Assert.True(single[0] < .01999f);
    }

    [Fact]
    public void GateOpensAtThresholdAtPcmPrecision()
    {
        var processor = new MicrophoneDynamics(48000, 1, new(gate: new(true,
            thresholdDb: -40, attackMs: 1, holdMs: 0, hysteresisDb: 0)));
        float[] atThreshold = Constant(960, .01f);
        processor.Process(atThreshold);
        Assert.Equal(.01f, atThreshold[^1], 6);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void CompressorUsesConfiguredRatioKneeAttackReleaseAndMakeup(int rate)
    {
        var processor = new MicrophoneDynamics(rate, 2, new(compressor: new(true,
            thresholdDb: -20, ratio: 4, attackMs: 20, releaseMs: 100, kneeDb: 8, makeupDb: 6)));
        float[] quiet = Stereo(rate / 5, .04f, -.05f);
        var quietMeters = processor.Process(quiet);
        Assert.Equal(0, quietMeters.CompressorGainReductionDb);
        Assert.Equal(-.05f * (float)Math.Pow(10, 6d / 20), quiet[^1], 6);

        float[] atThreshold = Stereo(rate / 5, .05f, -.1f);
        var kneeMeters = processor.Process(atThreshold);
        Assert.InRange(kneeMeters.CompressorGainReductionDb, .749f, .751f);
        Assert.Equal(.1f * (float)Math.Pow(10, (6 - .75) / 20), -atThreshold[^1], 3);

        float[] loud = Stereo(rate / 50, .1f, -.5f);
        var attackMeters = processor.Process(loud);
        double steadyReduction = (20 * Math.Log10(.5) + 20) * .75;
        double expectedAttack = steadyReduction + (.75 - steadyReduction) / Math.E;
        Assert.InRange(attackMeters.CompressorGainReductionDb, expectedAttack - .015, expectedAttack + .015);
        Assert.Equal(-loud[^1] / 5, loud[^2], 6);

        var releaseMeters = processor.Process(new float[rate / 5]);
        var expectedRelease = expectedAttack / Math.E;
        Assert.InRange(releaseMeters.CompressorGainReductionDb, expectedRelease - .015, expectedRelease + .015);
        Assert.Equal(0, releaseMeters.OutputPeak);
    }

    [Fact]
    public void GateMeasuresBeforeBoostAndCompressorMeasuresAfterBoost()
    {
        var processor = new MicrophoneDynamics(48000, 1, new(
            gate: new(true, thresholdDb: -20), boostDb: 20,
            compressor: new(true, thresholdDb: -20, ratio: 4, kneeDb: 0)));

        float[] quiet = Constant(4800, .02f);
        var quietMeters = processor.Process(quiet);
        Assert.Equal(.0002f, quietMeters.OutputPeak, 6);
        Assert.Equal(0, quietMeters.CompressorGainReductionDb);

        float[] loud = Constant(48000, .2f);
        var loudMeters = processor.Process(loud);
        Assert.InRange(loudMeters.CompressorGainReductionDb, 19.50f, 19.53f);
        Assert.InRange(loud[^1], .211f, .212f);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void SaturationAddsOddHarmonicsAndRespondsToIndependentControls(int rate)
    {
        const double frequency = 1000;
        float[] original = Tone(rate, rate, frequency, .35f);
        float[] boost = (float[])original.Clone();
        new MicrophoneDynamics(rate, 1, new(boostDb: 5)).Process(boost);
        float[] warm = Saturate(new(true, driveDb: 14, outputDb: -8));
        float[] gentle = Saturate(new(true, driveDb: 3, outputDb: -8));
        float[] wetMix = Saturate(new(true, driveDb: 14, outputDb: -8, mix: .3));
        float[] intensity = Saturate(new(true, driveDb: 14, outputDb: -8, intensity: .25));
        float[] inputTrim = Saturate(new(true, driveDb: 14, inputDb: -12, outputDb: -8));
        float[] outputTrim = Saturate(new(true, driveDb: 14, outputDb: -14));

        double naturalThird = Magnitude(boost, rate, 3 * frequency);
        double warmThird = Magnitude(warm, rate, 3 * frequency);
        Assert.InRange(naturalThird, 0, .00001);
        Assert.InRange(warmThird, .04, .1);
        Assert.True(warmThird > 4 * Magnitude(gentle, rate, 3 * frequency));
        Assert.InRange(Magnitude(wetMix, rate, 3 * frequency) / warmThird, .29, .31);
        Assert.InRange(Magnitude(intensity, rate, 3 * frequency) / warmThird, .24, .26);
        Assert.True(warmThird > 10 * Magnitude(inputTrim, rate, 3 * frequency));
        Assert.InRange(Magnitude(outputTrim, rate, 3 * frequency) / warmThird, .50, .503);
        Assert.InRange(Magnitude(warm, rate, 2 * frequency), 0, .00001);

        float[] Saturate(MicrophoneSaturationSettings settings)
        {
            float[] result = (float[])original.Clone();
            new MicrophoneDynamics(rate, 1, new(saturation: settings)).Process(result);
            return result;
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void OversamplingReducesTheFoldedThirdHarmonicOfHighFrequencyInput(int rate)
    {
        const int frequency = 10000;
        float[] pcm = Tone(rate, rate, frequency, .3f);
        var unsampled = Array.ConvertAll(pcm, sample => MathF.Tanh(sample * (float)Math.Pow(10, 12d / 20)) * .5f);
        var processor = new MicrophoneDynamics(rate, 1, new(saturation: new(true, driveDb: 12, outputDb: -6)));
        processor.Process(pcm);

        int foldedFrequency = rate - 3 * frequency;
        double withoutOversampling = Magnitude(unsampled, rate, foldedFrequency);
        Assert.True(withoutOversampling > .03);
        Assert.True(Magnitude(pcm, rate, foldedFrequency) < withoutOversampling * .3);
    }

    [Fact]
    public void SaturationTrimsWithZeroIntensityRemainLinearAndPreserveMix()
    {
        var processor = new MicrophoneDynamics(48000, 1,
            new(saturation: new(true, driveDb: 36, inputDb: 9, outputDb: -3, intensity: 0, mix: .5)));
        float[] pcm = [0, -.2f, .3f, 0];
        processor.Process(pcm);
        double gain = (1 + Math.Pow(10, 6d / 20)) / 2;
        Assert.Equal(0, pcm[0]);
        Assert.Equal(-.2 * gain, pcm[1], 6);
        Assert.Equal(.3 * gain, pcm[2], 6);
        Assert.Equal(0, pcm[3]);
    }

    [Fact]
    public void SaturationDoesNotLeakAcrossChannelsAndTheFinalLimiterCatchesItsOutput()
    {
        var processor = new MicrophoneDynamics(48000, 2, new(
            saturation: new(true, driveDb: 24, inputDb: 12, outputDb: 18), ceilingDb: -9));
        float[] pcm = Stereo(512, float.NaN, -.5f);
        pcm[1] = float.NegativeInfinity;
        var meters = processor.Process(pcm);
        var ceiling = (float)Math.Pow(10, -9d / 20);

        Assert.Equal(.5f, meters.InputPeak);
        Assert.Equal(ceiling, meters.OutputPeak);
        Assert.True(meters.LimitedFrames > 450);
        Assert.All(pcm, sample => Assert.InRange(sample, -ceiling, ceiling));
        for (int i = 0; i < pcm.Length; i += 2) Assert.Equal(0, pcm[i]);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void SplittingAStreamPreservesSamplesAndMetersAndResetRestoresNewInstanceState(int rate, int channels)
    {
        MicrophoneDynamicsSettings settings = AllStages();
        float[] original = new float[rate * channels];
        for (int frame = 0; frame < rate; frame++)
        {
            float amplitude = frame % 9600 < 4800 ? .015f : .55f;
            original[frame * channels] = amplitude * (float)Math.Sin(2 * Math.PI * 1000 * frame / rate);
            if (channels == 2) original[frame * channels + 1] = -.2f * original[frame * channels];
        }
        original[395 * channels] = -2;
        original[888 * channels] = float.NaN;
        float[] whole = (float[])original.Clone();
        float[] split = (float[])original.Clone();
        var wholeProcessor = new MicrophoneDynamics(rate, channels, settings);
        var splitProcessor = new MicrophoneDynamics(rate, channels, settings);
        MicrophoneDynamicsMeters expected = wholeProcessor.Process(whole);

        float inputPeak = 0;
        float outputPeak = 0;
        long limitedFrames = 0;
        MicrophoneDynamicsMeters current = default;
        for (int i = 0; i < split.Length; i += 173 * channels)
        {
            Assert.Equal(default, splitProcessor.Process(Span<float>.Empty));
            current = splitProcessor.Process(split.AsSpan(i, Math.Min(173 * channels, split.Length - i)));
            inputPeak = Math.Max(inputPeak, current.InputPeak);
            outputPeak = Math.Max(outputPeak, current.OutputPeak);
            limitedFrames += current.LimitedFrames;
        }

        Assert.Equal(whole, split);
        Assert.Equal(expected, new(inputPeak, outputPeak, current.CompressorGainReductionDb, limitedFrames));
        splitProcessor.Reset();
        Assert.Equal(expected, splitProcessor.Process(original));
        Assert.Equal(whole, original);
    }

    [Fact]
    public void SettingsValidateNonFiniteValuesLimitsAndFormatBeforeProcessing()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDynamicsSettings(boostDb: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDynamicsSettings(boostDb: -.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDynamicsSettings(boostDb: 30.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDynamicsSettings(ceilingDb: .1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDynamicsSettings(limiterReleaseMs: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneGateSettings(true, thresholdDb: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneGateSettings(true, attackMs: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneGateSettings(true, holdMs: -.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneGateSettings(true, releaseMs: 1001));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneGateSettings(true, hysteresisDb: -.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneGateSettings(true, rangeDb: 100.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneCompressorSettings(true, thresholdDb: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneCompressorSettings(true, ratio: .99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneCompressorSettings(true, attackMs: .09));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneCompressorSettings(true, releaseMs: 4.9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneCompressorSettings(true, kneeDb: 24.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneCompressorSettings(true, makeupDb: 24.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneSaturationSettings(true, driveDb: 36.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneSaturationSettings(true, inputDb: -24.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneSaturationSettings(true, outputDb: 24.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneSaturationSettings(true, intensity: double.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneSaturationSettings(true, mix: 1.1));
        Assert.Throws<ArgumentNullException>(() => new MicrophoneDynamics(48000, 1, null!));
        Assert.Throws<NotSupportedException>(() => new MicrophoneDynamics(96000, 2, MicrophoneDynamicsSettings.Off));
        Assert.Throws<NotSupportedException>(() => new MicrophoneDynamics(48000, 3, MicrophoneDynamicsSettings.Off));
        var processor = new MicrophoneDynamics(48000, 2, AllStages());
        float[] partial = [.2f, -.3f, .4f];
        Assert.Throws<ArgumentException>(() => processor.Process(partial));
        Assert.Equal(new[] { .2f, -.3f, .4f }, partial);
    }

    [Fact]
    public Task ProcessingAllStagesAllocatesNothingAfterConstruction() =>
        AllocationIsolation.Run<MicrophoneDynamicsTests>(MeasureAllocation, TestContext.Current.CancellationToken);

    private static void MeasureAllocation()
    {
        var processor = new MicrophoneDynamics(48000, 2, AllStages());
        var block = new float[1024];
        for (int i = 0; i < 128; i++) Process();
        long before = GC.GetAllocatedBytesForCurrentThread();
        MicrophoneDynamicsMeters meters = default;
        for (int i = 0; i < 128; i++) meters = Process();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.True(meters.CompressorGainReductionDb > 0);
        Assert.True(meters.LimitedFrames > 0);

        MicrophoneDynamicsMeters Process()
        {
            for (int i = 0; i < block.Length; i += 2)
            {
                block[i] = i / 64 % 2 == 0 ? .9f : -.9f;
                block[i + 1] = .2f;
            }
            return processor.Process(block);
        }
    }

    private static MicrophoneDynamicsSettings AllStages() => new(new(true), boostDb: 15,
        compressor: new(true, attackMs: 4, makeupDb: 4), saturation: new(true, outputDb: 8, mix: .63), ceilingDb: -9);

    private static float[] Constant(int length, float value)
    {
        var samples = new float[length];
        Array.Fill(samples, value);
        return samples;
    }

    private static float[] Stereo(int frames, float left, float right)
    {
        var samples = new float[frames * 2];
        for (int i = 0; i < samples.Length; i += 2)
        {
            samples[i] = left;
            samples[i + 1] = right;
        }
        return samples;
    }

    private static float[] Tone(int rate, int length, double frequency, float amplitude)
    {
        var samples = new float[length];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = amplitude * (float)Math.Sin(2 * Math.PI * frequency * i / rate);
        return samples;
    }

    private static double Magnitude(float[] samples, int rate, double frequency)
    {
        double real = 0;
        double imaginary = 0;
        int start = rate / 2;
        for (int i = start; i < samples.Length; i++)
        {
            double phase = 2 * Math.PI * frequency * i / rate;
            real += samples[i] * Math.Cos(phase);
            imaginary += samples[i] * Math.Sin(phase);
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / (samples.Length - start);
    }
}
