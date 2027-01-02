using System.Buffers.Binary;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Cadeia de voz da Fase 7 no teste de microfone. Somente PCM sintético e backend simulado; nenhum dispositivo real.
public sealed class MicrophoneVoiceChainTests
{
    private static readonly MicrophoneDeEsserSettings DeEsser = new(true, thresholdDb: -40);
    private static readonly MicrophoneAutomaticGainSettings Agc = new(true);
    private static readonly MicrophoneDynamicsSettings Dynamics = new(
        new(true, thresholdDb: -60), 6, new(true, thresholdDb: -24, ratio: 4), ceilingDb: -3);

    [Fact]
    public void FirstOpeningStartsBypassedAndEnabledStagesStayOutUntilTheBypassIsRemoved()
    {
        Assert.True(MicrophoneVoiceChainSettings.Off.Bypass);
        Assert.False(MicrophoneVoiceChainSettings.Off.IsActive);
        Assert.False(MicrophoneVoiceChainSettings.Off.DeEsser.IsActive);
        Assert.False(MicrophoneVoiceChainSettings.Off.AutomaticGain.IsActive);
        Assert.False(MicrophoneVoiceChainSettings.Off.Dynamics.IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(DeEsser, Agc, Dynamics).IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(bypass: false).IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(new(true, maximumReductionDb: 0), bypass: false).IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(dynamics: new(boostDb: 12, bypass: true), bypass: false).IsActive);
        Assert.True(new MicrophoneVoiceChainSettings(automaticGain: Agc, bypass: false).IsActive);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void BypassedChainLeavesThePreviewIdenticalToTheOriginal(bool floatingPoint, int channels)
    {
        var format = floatingPoint ? WaveFormat.CreateIeeeFloatWaveFormat(48000, channels) : new WaveFormat(48000, 16, channels);
        using var clip = new BoundedTestAudio(format);
        clip.Append(Encode(Tone(4800 * channels, .3, 440), floatingPoint));
        var bypassed = new MicrophoneVoiceChainSettings(DeEsser, Agc, Dynamics);
        var original = new byte[clip.Length];
        var preview = new byte[clip.Length];

        Assert.Equal(original.Length, clip.CreatePlayback(.5f, () => true).Read(original));
        var playback = clip.CreatePlayback(.5f, () => true, voice: bypassed);
        Assert.Equal(preview.Length, playback.Read(preview));

        Assert.Equal(original, preview);
        Assert.Equal(0, playback.LimiterFrames);
        Assert.Equal(0, playback.SanitizedSamples);
    }

    [Fact]
    public void ChainAppliesDeEsserThenAgcThenDynamicsAndResetRestartsCleanly()
    {
        var input = Mix(Tone(48000, .2, 300), Tone(48000, .2, 6500));
        var settings = new MicrophoneVoiceChainSettings(DeEsser, Agc, Dynamics, bypass: false);

        var expected = input.ToArray();
        DeEsser.Create(48000).Process(expected);
        Agc.Create(48000).Process(expected);
        new MicrophoneDynamics(48000, 1, Dynamics).Process(expected);

        var chain = new MicrophoneVoiceChain(48000, 1, settings);
        var actual = input.ToArray();
        chain.Process(actual);
        Assert.Equal(expected, actual);
        Assert.NotEqual(input, actual);
        float ceiling = (float)Math.Pow(10, -3d / 20);
        Assert.All(actual, sample => Assert.InRange(sample, -ceiling - 1e-6f, ceiling + 1e-6f));
        Assert.Equal(0, chain.LatencyFrames);

        // A ordem é parte do contrato: dinâmica antes do AGC e do de-esser produz outro resultado.
        var reversed = input.ToArray();
        new MicrophoneDynamics(48000, 1, Dynamics).Process(reversed);
        Agc.Create(48000).Process(reversed);
        DeEsser.Create(48000).Process(reversed);
        Assert.NotEqual(expected, reversed);

        chain.Reset();
        var again = input.ToArray();
        chain.Process(again);
        Assert.Equal(expected, again);
    }

    [Fact]
    public void StereoMonoStagesKeepOneInstancePerChannel()
    {
        var left = Tone(24000, .01, 220);
        var right = Mix(Tone(24000, .4, 330), Tone(24000, .3, 7000));
        var interleaved = new float[left.Length * 2];
        for (int frame = 0; frame < left.Length; frame++)
        {
            interleaved[2 * frame] = left[frame];
            interleaved[2 * frame + 1] = right[frame];
        }
        var settings = new MicrophoneVoiceChainSettings(DeEsser, Agc, bypass: false);

        new MicrophoneVoiceChain(48000, 2, settings).Process(interleaved);

        var expectedLeft = left.ToArray();
        DeEsser.Create(48000).Process(expectedLeft);
        Agc.Create(48000).Process(expectedLeft);
        var expectedRight = right.ToArray();
        DeEsser.Create(48000).Process(expectedRight);
        Agc.Create(48000).Process(expectedRight);
        for (int frame = 0; frame < left.Length; frame++)
        {
            Assert.Equal(expectedLeft[frame], interleaved[2 * frame]);
            Assert.Equal(expectedRight[frame], interleaved[2 * frame + 1]);
        }
        Assert.Throws<ArgumentException>(() => new MicrophoneVoiceChain(48000, 2, settings).Process(new float[3]));
    }

    [Theory]
    [InlineData(VoiceEffectPreset.Robot, 1)]
    [InlineData(VoiceEffectPreset.Radio, 2)]
    [InlineData(VoiceEffectPreset.Telephone, 1)]
    [InlineData(VoiceEffectPreset.Megaphone, 2)]
    public void EffectAloneMakesTheChainActiveOnlyOutOfBypass(VoiceEffectPreset preset, int channels)
    {
        Assert.False(new MicrophoneVoiceChainSettings(effect: preset).IsActive);
        var settings = new MicrophoneVoiceChainSettings(bypass: false, effect: preset);
        Assert.True(settings.IsActive);

        var input = Tone(4800 * channels, .3, 440);
        var expected = input.ToArray();
        new VoicePresetChain(48000, channels, preset).Process(expected);
        var chain = new MicrophoneVoiceChain(48000, channels, settings);
        var actual = input.ToArray();
        chain.Process(actual);
        Assert.Equal(expected, actual);
        Assert.NotEqual(input, actual);

        chain.Reset();
        var again = input.ToArray();
        chain.Process(again);
        Assert.Equal(expected, again);
    }

    [Fact]
    public void EffectComesBeforeTheDynamicsAndSurvivesDroppingTheNoiseReduction()
    {
        var input = Mix(Tone(48000, .4, 500), Tone(48000, .4, 2000));
        var settings = new MicrophoneVoiceChainSettings(DeEsser, Agc, Dynamics, bypass: false,
            effect: VoiceEffectPreset.Megaphone);

        var expected = input.ToArray();
        DeEsser.Create(48000).Process(expected);
        Agc.Create(48000).Process(expected);
        new VoicePresetChain(48000, 1, VoiceEffectPreset.Megaphone).Process(expected);
        new MicrophoneDynamics(48000, 1, Dynamics).Process(expected);
        var actual = input.ToArray();
        new MicrophoneVoiceChain(48000, 1, settings).Process(actual);
        Assert.Equal(expected, actual);

        var noisy = new MicrophoneVoiceChainSettings(bypass: false, noiseSuppression: new(true),
            effect: VoiceEffectPreset.Robot);
        var withoutNoise = noisy.WithoutNoiseSuppression();
        Assert.Equal(VoiceEffectPreset.Robot, withoutNoise.Effect);
        Assert.False(withoutNoise.NoiseSuppression.Enabled);
        Assert.True(withoutNoise.IsActive);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneVoiceChainSettings(effect: (VoiceEffectPreset)99));
    }

    [Theory]
    [InlineData(-12, 1)]
    [InlineData(-.5, 2)]
    [InlineData(5, 1)]
    [InlineData(12, 2)]
    public void PitchAloneMakesTheChainActiveOnlyOutOfBypass(double semitones, int channels)
    {
        Assert.False(new MicrophoneVoiceChainSettings(pitchSemitones: semitones).IsActive);
        var settings = new MicrophoneVoiceChainSettings(bypass: false, pitchSemitones: semitones);
        Assert.True(settings.IsActive);

        var input = Tone(4800 * channels, .3, 440);
        var expected = input.ToArray();
        new VoicePitchShifter(48000, channels, new PitchShiftSettings(true, semitones)).Process(expected);
        var chain = new MicrophoneVoiceChain(48000, channels, settings);
        var actual = input.ToArray();
        chain.Process(actual);
        Assert.Equal(expected, actual);
        Assert.NotEqual(input, actual);

        chain.Reset();
        var again = input.ToArray();
        chain.Process(again);
        Assert.Equal(expected, again);
    }

    [Fact]
    public void PitchComesBeforeTheVoiceEffectAndSurvivesDroppingTheNoiseReduction()
    {
        var input = Tone(9600, .4, 500);
        var expected = input.ToArray();
        new VoicePitchShifter(48000, 1, new PitchShiftSettings(true, 4)).Process(expected);
        new VoicePresetChain(48000, 1, VoiceEffectPreset.Telephone).Process(expected);
        var actual = input.ToArray();
        new MicrophoneVoiceChain(48000, 1, new MicrophoneVoiceChainSettings(bypass: false,
            effect: VoiceEffectPreset.Telephone, pitchSemitones: 4)).Process(actual);
        Assert.Equal(expected, actual);

        var withoutNoise = new MicrophoneVoiceChainSettings(bypass: false, noiseSuppression: new(true),
            pitchSemitones: -3).WithoutNoiseSuppression();
        Assert.Equal(-3, withoutNoise.Pitch.Semitones);
        Assert.True(withoutNoise.IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(bypass: false).IsActive);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneVoiceChainSettings(pitchSemitones: 12.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneVoiceChainSettings(pitchSemitones: -13));
    }

    [Theory]
    [InlineData("chorus", 1)]
    [InlineData("chorus", 2)]
    [InlineData("flanger", 1)]
    [InlineData("flanger", 2)]
    [InlineData("phaser", 1)]
    [InlineData("phaser", 2)]
    public void EachModulationAloneMakesTheChainActiveOnlyOutOfBypass(string modulation, int channels)
    {
        MicrophoneVoiceChainSettings Settings(bool bypass) => new(bypass: bypass,
            chorusMix: modulation == "chorus" ? .5 : 0, flangerMix: modulation == "flanger" ? .5 : 0,
            phaserMix: modulation == "phaser" ? .5 : 0);
        Assert.False(Settings(true).IsActive);
        Assert.True(Settings(false).IsActive);

        var input = Tone(4800 * channels, .3, 440);
        var expected = input.ToArray();
        if (modulation == "chorus") new VoiceChorus(48000, channels, new ChorusSettings(true, mix: .5)).Process(expected);
        else if (modulation == "flanger")
            new VoiceFlanger(48000, channels, new FlangerSettings(true, mix: .5)).Process(expected);
        else new VoicePhaser(48000, channels, new PhaserSettings(true, mix: .5)).Process(expected);

        var chain = new MicrophoneVoiceChain(48000, channels, Settings(false));
        var actual = input.ToArray();
        chain.Process(actual);
        Assert.Equal(expected, actual);
        Assert.NotEqual(input, actual);

        chain.Reset();
        var again = input.ToArray();
        chain.Process(again);
        Assert.Equal(expected, again);
    }

    [Fact]
    public void ModulationsFollowTheEffectInAFixedOrderAndSurviveDroppingTheNoiseReduction()
    {
        var input = Tone(9600, .4, 500);
        var expected = input.ToArray();
        new VoicePresetChain(48000, 1, VoiceEffectPreset.Telephone).Process(expected);
        new VoiceChorus(48000, 1, new ChorusSettings(true, mix: .4)).Process(expected);
        new VoiceFlanger(48000, 1, new FlangerSettings(true, mix: .3)).Process(expected);
        new VoicePhaser(48000, 1, new PhaserSettings(true, mix: .2)).Process(expected);
        for (int i = 0; i < expected.Length; i++) expected[i] = Math.Clamp(expected[i], -1f, 1f);
        var actual = input.ToArray();
        new MicrophoneVoiceChain(48000, 1, new MicrophoneVoiceChainSettings(bypass: false,
            effect: VoiceEffectPreset.Telephone, chorusMix: .4, flangerMix: .3, phaserMix: .2)).Process(actual);
        Assert.Equal(expected, actual);

        var withoutNoise = new MicrophoneVoiceChainSettings(bypass: false, noiseSuppression: new(true),
            chorusMix: .4, flangerMix: .3, phaserMix: .2).WithoutNoiseSuppression();
        Assert.Equal(.4, withoutNoise.Chorus.Mix);
        Assert.Equal(.3, withoutNoise.Flanger.Mix);
        Assert.Equal(.2, withoutNoise.Phaser.Mix);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneVoiceChainSettings(chorusMix: 1.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneVoiceChainSettings(flangerMix: -.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneVoiceChainSettings(phaserMix: 2));
    }

    [Fact]
    public void PhaserWithoutDynamicsKeepsTheDigitalCeiling()
    {
        var random = new Random(7);
        var input = Enumerable.Range(0, 9600).Select(_ => random.Next(2) == 0 ? -1f : 1f).ToArray();
        var raw = input.ToArray();
        new VoicePhaser(48000, 1, new PhaserSettings(true, mix: 1)).Process(raw);
        Assert.Contains(raw, sample => MathF.Abs(sample) > 1); // premissa: sozinho, o phaser passa do teto

        var actual = input.ToArray();
        new MicrophoneVoiceChain(48000, 1, new MicrophoneVoiceChainSettings(bypass: false, phaserMix: 1)).Process(actual);
        Assert.Equal(raw.Select(sample => Math.Clamp(sample, -1f, 1f)).ToArray(), actual);
    }

    [Fact]
    public void ProviderBlocksMatchOneContinuousChainAcrossIrregularReads()
    {
        var format = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        using var clip = new BoundedTestAudio(format);
        var input = Mix(Tone(48000, .05, 200), Tone(48000, .25, 6000));
        clip.Append(Encode(input, true));
        var settings = new MicrophoneVoiceChainSettings(DeEsser, Agc, Dynamics, bypass: false);

        var expected = input.ToArray();
        new MicrophoneVoiceChain(48000, 2, settings).Process(expected);

        var playback = clip.CreatePlayback(1, () => true, voice: settings);
        var output = new byte[clip.Length];
        int position = 0;
        int[] reads = [8, 3000, 40000, 16, 8 * BoundedTestAudio.ClipProvider.VoiceBlockFrames + 8];
        for (int index = 0; position < output.Length; index++)
        {
            int count = Math.Min(reads[index % reads.Length], output.Length - position);
            Assert.Equal(count, playback.Read(output.AsSpan(position, count)));
            position += count;
        }

        Assert.Equal(expected, Decode(output, true));
        Assert.Equal(0, playback.LimitedSamples);
        Assert.Equal(0, playback.Read(output));
    }

    [Fact]
    public void Pcm16PreviewAppliesTheChainBeforeTheDigitalLevelAndKeepsTheOriginalClip()
    {
        using var clip = new BoundedTestAudio(new WaveFormat(48000, 16, 1));
        var original = new byte[960];
        for (int offset = 0; offset < original.Length; offset += 2)
            BinaryPrimitives.WriteInt16LittleEndian(original.AsSpan(offset), 1638);
        clip.Append(original);
        var settings = new MicrophoneVoiceChainSettings(dynamics: new(boostDb: 12, ceilingDb: -6), bypass: false);

        var processed = new byte[original.Length];
        var playback = clip.CreatePlayback(.5f, () => true, voice: settings);
        Assert.Equal(processed.Length, playback.Read(processed));

        // 1638 · 10^(12/20) ≈ 6521, abaixo do teto de −6 dB; o nível digital 0,5 vem depois.
        for (int offset = 0; offset < processed.Length; offset += 2)
            Assert.InRange(BinaryPrimitives.ReadInt16LittleEndian(processed.AsSpan(offset)), (short)3259, (short)3261);
        Assert.Equal(0, playback.LimiterFrames);
        Assert.Equal(0, playback.LimitedSamples);

        Assert.Equal(processed.Length, clip.CreatePlayback(1, () => true).Read(processed));
        Assert.Equal(original, processed);
    }

    [Fact]
    public void ChainLimiterAndSanitizationAreReportedByThePreview()
    {
        using var clip = new BoundedTestAudio(WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        float[] samples = [float.NaN, .9f, float.PositiveInfinity, -.9f];
        clip.Append(Encode(samples, true));
        var settings = new MicrophoneVoiceChainSettings(dynamics: new(boostDb: 6, ceilingDb: -6), bypass: false);

        var playback = clip.CreatePlayback(1, () => true, voice: settings);
        var output = new byte[clip.Length];
        Assert.Equal(output.Length, playback.Read(output));

        var decoded = Decode(output, true);
        float ceiling = (float)Math.Pow(10, -6d / 20);
        Assert.Equal(0, decoded[0]);
        Assert.Equal(0, decoded[2]);
        Assert.All(decoded, sample => Assert.InRange(sample, -ceiling - 1e-6f, ceiling + 1e-6f));
        Assert.Equal(2, playback.SanitizedSamples);
        Assert.Equal(2, playback.LimiterFrames);
        Assert.Equal(0, playback.LimitedSamples);
    }

    [Fact]
    public void OnlyAnActiveChainRequiresTheEffectSampleRates()
    {
        using var clip = new BoundedTestAudio(WaveFormat.CreateIeeeFloatWaveFormat(16000, 1));
        clip.Append(Encode(Tone(160, .1, 440), true));
        var active = new MicrophoneVoiceChainSettings(automaticGain: Agc, bypass: false);

        Assert.Throws<NotSupportedException>(() => clip.CreatePlayback(1, () => true, voice: active));
        var bypassed = clip.CreatePlayback(1, () => true, voice: MicrophoneVoiceChainSettings.Off);
        var output = new byte[clip.Length];
        Assert.Equal(output.Length, bypassed.Read(output));
    }

    [Fact]
    public void StageSettingsRejectValuesOutsideTheComponentRanges()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDeEsserSettings(true, frequencyHz: 1_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDeEsserSettings(true, frequencyHz: 17_000));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneDeEsserSettings(true, maximumReductionDb: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneAutomaticGainSettings(true, targetDb: -2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneAutomaticGainSettings(true, maximumBoostDb: 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneAutomaticGainSettings(true, ceilingDb: 1));
        Assert.Throws<NotSupportedException>(() => new MicrophoneVoiceChain(48000, 3, MicrophoneVoiceChainSettings.Off));
        Assert.Throws<NotSupportedException>(() => new MicrophoneVoiceChain(32000, 1, MicrophoneVoiceChainSettings.Off));
    }

    [Fact]
    public void EngineLabelsVoiceChainPlaybackAndKeepsTheSameClip()
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        var engine = new MicrophoneTestEngine(backend, generation => generation == 1);
        engine.Select("input", "output", 1);
        engine.Record(1, TimeSpan.Zero);
        backend.Capture.Receive!(Encode(Tone(4800, .1, 440), true));
        engine.Stop();
        engine.Tick(TimeSpan.Zero);
        var active = new MicrophoneVoiceChainSettings(automaticGain: Agc, bypass: false);

        engine.Play(1, .2f, TimeSpan.Zero, voice: active);
        Assert.Equal("Processado com cadeia de voz", engine.Snapshot.PlaybackMode);
        engine.Stop();
        engine.Tick(TimeSpan.Zero);

        engine.Play(1, .2f, TimeSpan.Zero, equalizer: new(true, new double[] { 0, 0, 0, 0, 0, -6, 0, 0, 0, 0 }), voice: active);
        Assert.Equal("Processado com EQ, após a cadeia de voz", engine.Snapshot.PlaybackMode);
        engine.Stop();
        engine.Tick(TimeSpan.Zero);

        engine.Play(1, .2f, TimeSpan.Zero, voice: MicrophoneVoiceChainSettings.Off);
        Assert.Equal("Original (sem EQ)", engine.Snapshot.PlaybackMode);
        engine.Stop();
        engine.Tick(TimeSpan.Zero);

        Assert.Equal(1, backend.Capture.Starts);
        Assert.Equal(3, backend.Playback.Starts);
        engine.MarkDisposed();
    }

    [Fact]
    public async Task SessionPlaysTheVoiceChainOnTheSelectedOutputAndStopSuppressesDelivery()
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        backend.Capture.Format = new WaveFormat(48000, 16, 1);
        await using var session = new MicrophoneTestSession(backend);
        await session.SelectAsync("input", "output");
        await session.RecordAsync();
        var bytes = new byte[backend.Capture.Format.BlockAlign * 16];
        for (int offset = 0; offset < bytes.Length; offset += 2)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset), 1638);
        backend.Capture.Receive!(bytes);
        await session.StopAsync();

        await session.PlayWithVoiceChainAsync(1,
            new MicrophoneVoiceChainSettings(dynamics: new(boostDb: 12, ceilingDb: -6), bypass: false));
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Contains(backend.Calls, call => call.Operation == "playback" && call.Id == "output");
        Assert.Equal(bytes.Length, backend.Source!.Read(bytes));
        Assert.InRange(BinaryPrimitives.ReadInt16LittleEndian(bytes), (short)6519, (short)6523);
        await session.StopAsync();
        Assert.Equal(0, backend.Source.Read(bytes));
        await Assert.ThrowsAsync<ArgumentNullException>(() => session.PlayWithVoiceChainAsync(1, null!));
    }

    private static float[] Tone(int samples, double amplitude, double hz) =>
        Enumerable.Range(0, samples).Select(index => (float)(amplitude * Math.Sin(2 * Math.PI * hz * index / 48000))).ToArray();

    private static float[] Mix(float[] first, float[] second) => first.Zip(second, (a, b) => a + b).ToArray();

    private static byte[] Encode(float[] samples, bool floatingPoint)
    {
        var bytes = new byte[samples.Length * (floatingPoint ? 4 : 2)];
        for (int index = 0; index < samples.Length; index++)
        {
            if (floatingPoint) BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(4 * index), samples[index]);
            else BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * index), (short)Math.Round(samples[index] * 32767));
        }
        return bytes;
    }

    private static float[] Decode(byte[] bytes, bool floatingPoint)
    {
        var samples = new float[bytes.Length / (floatingPoint ? 4 : 2)];
        for (int index = 0; index < samples.Length; index++)
            samples[index] = floatingPoint ? BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(4 * index))
                : BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(2 * index)) / 32768f;
        return samples;
    }
}
