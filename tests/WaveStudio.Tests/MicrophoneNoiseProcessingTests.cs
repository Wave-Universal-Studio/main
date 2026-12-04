using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

public sealed class MicrophoneNoiseProcessingTests
{
    private const int Rate = 48_000;

    [Fact]
    public void DeEsserAttenuatesSibilanceBandAndRetainsLowVoiceComponent()
    {
        var effect = new MicrophoneDeEsser(Rate, frequencyHz: 6_000, q: 2, thresholdDb: -30, maximumReductionDb: 12);
        var samples = Tone(Rate / 4, 500, .20);
        for (int i = 0; i < samples.Length; i++) samples[i] += Sine(i, 6_000, .30);
        effect.Process(samples);

        ReadOnlySpan<float> settled = samples.AsSpan(Rate / 8);
        Assert.InRange(ToneAmplitude(settled, 500), .19, .21);
        Assert.InRange(ToneAmplitude(settled, 6_000), .07, .13);
        Assert.InRange(effect.GainReductionDb, 10, 12.001);
    }

    [Fact]
    public void DeEsserLeavesQuietSibilanceIntactAndResetsItsDetector()
    {
        var effect = new MicrophoneDeEsser(Rate);
        effect.Process(Tone(4_800, 6_000, .5));
        Assert.True(effect.GainReductionDb > 3);
        effect.Reset();
        var quiet = Tone(4_800, 6_000, .005);
        var original = (float[])quiet.Clone();

        effect.Process(quiet);

        Assert.Equal(original, quiet);
        Assert.Equal(0, effect.GainReductionDb);
    }

    [Fact]
    public void AutomaticGainMovesQuietVoiceTowardTargetAndBoundsBoost()
    {
        var effect = new MicrophoneAutomaticGain(Rate, targetDb: -18, maximumBoostDb: 12);
        var voice = Tone(2 * Rate, 300, .05);
        effect.Process(voice);
        Assert.InRange(RootMeanSquare(voice.AsSpan(Rate)), .115, .133);

        effect.Reset();
        var quieterVoice = Tone(2 * Rate, 300, .012);
        effect.Process(quieterVoice);
        Assert.InRange(RootMeanSquare(quieterVoice.AsSpan(Rate)), .033, .035);
        Assert.InRange(effect.AppliedGainDb, 11.8, 12.001);
    }

    [Fact]
    public void AutomaticGainNeverBoostsSettledLowNoiseAndBoundsSamplePeaks()
    {
        var effect = new MicrophoneAutomaticGain(Rate, ceilingDb: -1);
        effect.Process(Tone(2 * Rate, 300, .05));
        var noise = Tone(Rate, 300, .0005);
        effect.Process(noise);
        Assert.InRange(ToneAmplitude(noise.AsSpan(Rate / 2), 300), .00049, .00051);

        float[] peaks = [1, -1, float.NaN, float.PositiveInfinity];
        effect.Process(peaks);
        float ceiling = (float)Math.Pow(10, -1 / 20d);
        Assert.InRange(peaks[0], 0, ceiling);
        Assert.InRange(peaks[1], -ceiling, 0);
        Assert.Equal(0, peaks[2]);
        Assert.Equal(0, peaks[3]);
    }

    [Fact]
    public void AutomaticGainBoundsAttenuationForSustainedLoudInput()
    {
        var effect = new MicrophoneAutomaticGain(Rate, maximumAttenuationDb: 6);
        var loud = Tone(Rate, 300, .8);
        effect.Process(loud);

        Assert.InRange(RootMeanSquare(loud.AsSpan(Rate / 2)), .280, .290);
        Assert.InRange(effect.AppliedGainDb, -6.001, -5.99);
    }

    [Fact]
    public void StationaryNoiseSuppressionLearnsNoiseOnlyAndRetainsUncorrelatedTone()
    {
        var effect = new MicrophoneStationaryNoiseSuppressor(Rate, maximumReductionDb: 15);
        var noise = Tone(Rate / 3, 1_500, .10);
        effect.LearnNoise(noise.AsSpan(0, 937));
        Assert.False(effect.HasNoiseProfile);
        effect.LearnNoise(noise.AsSpan(937));
        Assert.True(effect.HasNoiseProfile);

        var mixed = Tone(Rate / 2, 1_500, .10);
        for (int i = 0; i < mixed.Length; i++) mixed[i] += Sine(i, 4_000, .25);
        ProcessInBlocks(mixed, effect.Process, 317);

        Assert.All(mixed.Take(effect.LatencyFrames), sample => Assert.Equal(0, sample));
        ReadOnlySpan<float> settled = mixed.AsSpan(Rate / 4);
        Assert.InRange(ToneAmplitude(settled, 1_500), 0, .035);
        Assert.InRange(ToneAmplitude(settled, 4_000), .24, .26);

        effect.Reset();
        Assert.False(effect.HasNoiseProfile);
    }

    [Fact]
    public void StationaryNoiseSuppressionReducesIndependentBroadbandNoise()
    {
        var effect = new MicrophoneStationaryNoiseSuppressor(Rate);
        effect.LearnNoise(Playback(Rate));
        var noise = Playback(Rate, seed: 789);
        double original = RootMeanSquare(noise.AsSpan(Rate / 2));
        effect.Process(noise);

        Assert.InRange(RootMeanSquare(noise.AsSpan(Rate / 2)) / original, .2, .7);
    }

    [Theory]
    [InlineData(16_000)]
    [InlineData(48_000)]
    [InlineData(192_000)]
    public void StationaryNoiseSuppressionWithoutProfileOnlyDelaysAudio(int sampleRate)
    {
        var effect = new MicrophoneStationaryNoiseSuppressor(sampleRate);
        float[] original = new float[effect.LatencyFrames * 4];
        var random = new Random(226);
        for (int i = 0; i < original.Length; i++) original[i] = (float)(random.NextDouble() * .4 - .2);
        var samples = (float[])original.Clone();

        ProcessInBlocks(samples, effect.Process, 137);

        Assert.All(samples.Take(effect.LatencyFrames), sample => Assert.InRange(sample, -.000002, .000002));
        for (int i = effect.LatencyFrames; i < samples.Length; i++)
            Assert.InRange(samples[i] - original[i - effect.LatencyFrames], -.000002, .000002);
    }

    [Fact]
    public void EchoCancellationLearnsAlignedPlaybackPathAndPreservesNearEndSpeech()
    {
        const int delay = 541;
        var effect = new MicrophoneEchoCanceller(Rate, delay, filterLength: 64);
        var playback = Playback(12_000);
        int firstCapture = delay;

        for (int frame = 0; frame < 6_000; frame += 240)
        {
            var captured = Echo(playback, frame, 240);
            Assert.True(effect.Process(captured, firstCapture + frame, playback.AsSpan(frame, 240), frame,
                calibrateEchoPath: true));
        }

        Assert.True(effect.IsCalibrated);
        var nearEnd = Tone(2_400, 350, .18);
        var echo = Echo(playback, 6_000, nearEnd.Length);
        for (int i = 0; i < echo.Length; i++) echo[i] += nearEnd[i];

        Assert.True(effect.Process(echo, firstCapture + 6_000, playback.AsSpan(6_000, echo.Length), 6_000));

        for (int i = 480; i < echo.Length; i++)
            Assert.InRange(echo[i] - nearEnd[i], -.003, .003);
    }

    [Fact]
    public void EchoCancellationPassesDryAudioOnMissingOrMisalignedPlaybackAndClearsLearnedPath()
    {
        const int delay = 11;
        var effect = new MicrophoneEchoCanceller(Rate, delay, filterLength: 64);
        var playback = Playback(8_000);
        var calibration = Echo(playback, 0, 6_000);
        Assert.True(effect.Process(calibration, delay, playback.AsSpan(0, 6_000), 0, calibrateEchoPath: true));
        Assert.True(effect.IsCalibrated);
        var dry = Tone(240, 80, .2);

        foreach ((int startFrame, int frameCount) in new[] { (6_000, 0), (6_000, 239), (6_001, 240) })
        {
            var captured = (float[])dry.Clone();
            Assert.False(effect.Process(captured, 6_000 + delay, playback.AsSpan(startFrame, frameCount), startFrame));
            Assert.Equal(dry, captured);
            Assert.False(effect.IsCalibrated);
        }

        var pairedAgain = (float[])dry.Clone();
        Assert.True(effect.Process(pairedAgain, 6_240 + delay, playback.AsSpan(6_240, 240), 6_240));
        Assert.Equal(dry, pairedAgain);
        Assert.False(effect.IsCalibrated);
    }

    [Fact]
    public void EchoCancellationRejectsCaptureGapsAndDoesNotLearnFromSilentPlayback()
    {
        var effect = new MicrophoneEchoCanceller(Rate, alignmentDelayFrames: 0, filterLength: 64);
        var silentPlayback = new float[2_000];
        var nearEnd = Tone(2_000, 250, .2);
        var captured = (float[])nearEnd.Clone();

        Assert.True(effect.Process(captured, 0, silentPlayback, 0, calibrateEchoPath: true));
        Assert.False(effect.IsCalibrated);
        Assert.False(effect.Process(captured, 2_001, silentPlayback, 2_001, calibrateEchoPath: true));
        Assert.Equal(nearEnd, captured);
    }

    [Fact]
    public void EchoCancellationDoesNotActivateForUncorrelatedSignals()
    {
        var effect = new MicrophoneEchoCanceller(Rate, alignmentDelayFrames: 0, filterLength: 64);
        var playback = Playback(8_000);
        var captured = Playback(8_000, seed: 789);
        var original = (float[])captured.Clone();

        Assert.True(effect.Process(captured, 0, playback, 0, calibrateEchoPath: true));
        Assert.False(effect.IsCalibrated);
        Assert.Equal(original, captured);
    }

    [Fact]
    public Task ProcessingDoesNotAllocateOnTheAudioThread() =>
        AllocationIsolation.Run<MicrophoneNoiseProcessingTests>(
            MeasureProcessingAllocations, TestContext.Current.CancellationToken);

    private static void MeasureProcessingAllocations()
    {
        const int blockSize = 256;
        var samples = new float[blockSize];
        var playback = Playback(blockSize);
        var deEsser = new MicrophoneDeEsser(Rate);
        var agc = new MicrophoneAutomaticGain(Rate);
        var noise = new MicrophoneStationaryNoiseSuppressor(Rate);
        var echo = new MicrophoneEchoCanceller(Rate, alignmentDelayFrames: 0);
        noise.LearnNoise(Playback(Rate / 2));

        void ProcessBlock(int block)
        {
            playback.CopyTo(samples, 0);
            long frame = (long)block * blockSize;
            echo.Process(samples, frame, playback, frame, calibrateEchoPath: true);
            noise.Process(samples);
            deEsser.Process(samples);
            agc.Process(samples);
        }

        for (int i = 0; i < 128; i++) ProcessBlock(i);
        Assert.True(echo.IsCalibrated);
        Assert.True(noise.HasNoiseProfile);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 128; i < 256; i++) ProcessBlock(i);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private delegate void Effect(Span<float> samples);

    private static void ProcessInBlocks(float[] samples, Effect process, int blockSize)
    {
        for (int offset = 0; offset < samples.Length; offset += blockSize)
            process(samples.AsSpan(offset, Math.Min(blockSize, samples.Length - offset)));
    }

    private static float[] Echo(float[] playback, int offset, int count)
    {
        var result = new float[count];
        for (int i = 0; i < count; i++)
        {
            int frame = offset + i;
            if (frame >= 3) result[i] += .62f * playback[frame - 3];
            if (frame >= 19) result[i] -= .21f * playback[frame - 19];
        }
        return result;
    }

    private static float[] Playback(int count, int seed = 9817)
    {
        var random = new Random(seed);
        var result = new float[count];
        for (int i = 0; i < count; i++) result[i] = (float)(random.NextDouble() * .8 - .4);
        return result;
    }

    private static float[] Tone(int count, double frequency, double amplitude)
    {
        var result = new float[count];
        for (int i = 0; i < count; i++) result[i] = Sine(i, frequency, amplitude);
        return result;
    }

    private static float Sine(int frame, double frequency, double amplitude) =>
        (float)(amplitude * Math.Sin(2 * Math.PI * frequency * frame / Rate));

    private static double ToneAmplitude(ReadOnlySpan<float> samples, double frequency)
    {
        double real = 0;
        double imaginary = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double phase = 2 * Math.PI * frequency * i / Rate;
            real += samples[i] * Math.Cos(phase);
            imaginary += samples[i] * Math.Sin(phase);
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / samples.Length;
    }

    private static double RootMeanSquare(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (float sample in samples) sum += sample * sample;
        return Math.Sqrt(sum / samples.Length);
    }
}
