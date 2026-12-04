using System.Buffers.Binary;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using Xunit;

namespace WaveStudio.Tests;

// Perfil de ruído em memória e redução de ruído na cadeia de voz da Fase 7.
// Somente PCM sintético e backend simulado; nenhum dispositivo real é aberto.
public sealed class MicrophoneNoiseProfileTests
{
    private const int Rate = 48_000;
    private static readonly MicrophoneDeEsserSettings DeEsser = new(true, thresholdDb: -40);
    private static readonly MicrophoneAutomaticGainSettings Agc = new(true);
    private static readonly MicrophoneNoiseSuppressionSettings Noise = new(true);

    [Fact]
    public void ProfileNeedsAFullSilentTakeAndKeepsAtMostThreeSecondsInMemory()
    {
        Assert.Null(MicrophoneNoiseProfile.TryCreate(Rate, 1, NoiseSamples(Rate / 10, .05, 1)));

        using var mono = MicrophoneNoiseProfile.TryCreate(Rate, 1, NoiseSamples(Rate, .05, 1));
        Assert.NotNull(mono);
        Assert.Equal(Rate, mono.Frames);
        Assert.Equal(TimeSpan.FromSeconds(1), mono.Duration);
        Assert.True(mono.Matches(Rate, 1));
        Assert.False(mono.Matches(44_100, 1));
        Assert.False(mono.Matches(Rate, 2));

        var stereo = MicrophoneNoiseProfile.TryCreate(Rate, 2, NoiseSamples(5 * Rate * 2, .05, 2));
        Assert.NotNull(stereo);
        Assert.Equal(MicrophoneNoiseProfile.MaximumSeconds * Rate, stereo.Frames);
        Assert.Equal(TimeSpan.FromSeconds(MicrophoneNoiseProfile.MaximumSeconds), stereo.Duration);
        stereo.Dispose();
        Assert.True(stereo.Disposed);
        Assert.False(stereo.Matches(Rate, 2));
        Assert.Throws<ObjectDisposedException>(() => stereo.Teach(new MicrophoneStationaryNoiseSuppressor(Rate), 0));

        Assert.Throws<NotSupportedException>(() => MicrophoneNoiseProfile.TryCreate(16_000, 1, NoiseSamples(16_000, .05, 1)));
        Assert.Throws<NotSupportedException>(() => MicrophoneNoiseProfile.TryCreate(Rate, 3, new float[3 * Rate]));
        Assert.Throws<ArgumentException>(() => MicrophoneNoiseProfile.TryCreate(Rate, 2, new float[Rate + 1]));
        Assert.Throws<ArgumentNullException>(() => MicrophoneNoiseProfile.TryCreate(Rate, 1, null!));
    }

    [Fact]
    public void NoiseStageStartsOffAndFailsClosedWithoutACompatibleProfile()
    {
        Assert.False(MicrophoneVoiceChainSettings.Off.NoiseSuppression.Enabled);
        Assert.False(MicrophoneVoiceChainSettings.Off.NoiseSuppression.IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(noiseSuppression: Noise).IsActive);
        Assert.False(new MicrophoneVoiceChainSettings(bypass: false, noiseSuppression: new(true, 0)).IsActive);
        var active = new MicrophoneVoiceChainSettings(bypass: false, noiseSuppression: Noise);
        Assert.True(active.IsActive);
        var stripped = active.WithoutNoiseSuppression();
        Assert.False(stripped.IsActive);
        Assert.False(stripped.NoiseSuppression.Enabled);
        Assert.False(stripped.Bypass);
        var withAgc = new MicrophoneVoiceChainSettings(automaticGain: Agc, bypass: false, noiseSuppression: Noise);
        Assert.True(withAgc.WithoutNoiseSuppression().IsActive);
        Assert.Same(withAgc.WithoutNoiseSuppression().AutomaticGain, Agc);
        Assert.Same(MicrophoneVoiceChainSettings.Off, MicrophoneVoiceChainSettings.Off.WithoutNoiseSuppression());
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneNoiseSuppressionSettings(true, 25));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MicrophoneNoiseSuppressionSettings(true, double.NaN));

        Assert.Throws<ArgumentException>(() => new MicrophoneVoiceChain(Rate, 1, active));
        using var stereo = MicrophoneNoiseProfile.TryCreate(Rate, 2, NoiseSamples(Rate * 2, .05, 3))!;
        Assert.Throws<ArgumentException>(() => new MicrophoneVoiceChain(Rate, 1, active, stereo));
        var disposed = MicrophoneNoiseProfile.TryCreate(Rate, 1, NoiseSamples(Rate, .05, 4))!;
        disposed.Dispose();
        Assert.Throws<ArgumentException>(() => new MicrophoneVoiceChain(Rate, 1, active, disposed));

        // Em bypass, o perfil não é exigido nem lido.
        Assert.Equal(0, new MicrophoneVoiceChain(Rate, 1, new(noiseSuppression: Noise)).LatencyFrames);
    }

    [Fact]
    public void ChainReducesNoiseBeforeTheOtherStagesAndResetKeepsTheLearnedProfile()
    {
        var silentTake = NoiseSamples(Rate, .05, 5);
        using var profile = MicrophoneNoiseProfile.TryCreate(Rate, 1, silentTake.ToArray())!;
        var input = Mix(NoiseSamples(Rate / 2, .05, 6), Tone(Rate / 2, .2, 300));
        var settings = new MicrophoneVoiceChainSettings(DeEsser, Agc, bypass: false, noiseSuppression: Noise);

        var suppressor = Noise.Create(Rate);
        suppressor.LearnNoise(silentTake);
        var expected = input.ToArray();
        suppressor.Process(expected);
        DeEsser.Create(Rate).Process(expected);
        Agc.Create(Rate).Process(expected);

        var chain = new MicrophoneVoiceChain(Rate, 1, settings, profile);
        Assert.Equal(suppressor.LatencyFrames, chain.LatencyFrames);
        Assert.True(chain.LatencyFrames > 0);
        var actual = input.ToArray();
        chain.Process(actual);
        Assert.Equal(expected, actual);

        // A ordem é parte do contrato: o AGC antes da redução de ruído produz outro resultado.
        var reordered = input.ToArray();
        var late = Noise.Create(Rate);
        late.LearnNoise(silentTake);
        DeEsser.Create(Rate).Process(reordered);
        Agc.Create(Rate).Process(reordered);
        late.Process(reordered);
        Assert.NotEqual(expected, reordered);

        // Descartar o perfil depois da criação não afeta a instância; Reset reinicia só o sinal.
        profile.Dispose();
        chain.Reset();
        var again = input.ToArray();
        chain.Process(again);
        Assert.Equal(expected, again);
    }

    [Fact]
    public void NoiseStageAttenuatesIndependentNoiseWithTheSameSpectrum()
    {
        using var profile = MicrophoneNoiseProfile.TryCreate(Rate, 1, NoiseSamples(Rate, .05, 7))!;
        var chain = new MicrophoneVoiceChain(Rate, 1, new(bypass: false, noiseSuppression: Noise), profile);
        var noise = NoiseSamples(Rate, .05, 8);
        double original = RootMeanSquare(noise.AsSpan(Rate / 2));

        chain.Process(noise);

        Assert.InRange(RootMeanSquare(noise.AsSpan(Rate / 2)) / original, 0, .75);
    }

    [Fact]
    public void StereoNoiseStageLearnsEachChannelFromItsOwnSide()
    {
        var left = NoiseSamples(Rate, .08, 9);
        var right = NoiseSamples(Rate, .01, 10);
        using var profile = MicrophoneNoiseProfile.TryCreate(Rate, 2, Interleave(left, right))!;
        var inputLeft = Mix(NoiseSamples(Rate / 4, .08, 11), Tone(Rate / 4, .1, 500));
        var inputRight = Mix(NoiseSamples(Rate / 4, .01, 12), Tone(Rate / 4, .1, 700));
        var interleaved = Interleave(inputLeft, inputRight);

        new MicrophoneVoiceChain(Rate, 2, new(bypass: false, noiseSuppression: Noise), profile).Process(interleaved);

        var expectedLeft = inputLeft.ToArray();
        var leftStage = Noise.Create(Rate);
        leftStage.LearnNoise(left);
        leftStage.Process(expectedLeft);
        var expectedRight = inputRight.ToArray();
        var rightStage = Noise.Create(Rate);
        rightStage.LearnNoise(right);
        rightStage.Process(expectedRight);
        Assert.Equal(Interleave(expectedLeft, expectedRight), interleaved);
    }

    [Fact]
    public void ProviderAppliesTheNoiseStageAcrossIrregularReadsAndKeepsTheOriginalClip()
    {
        using var profile = MicrophoneNoiseProfile.TryCreate(Rate, 1, NoiseSamples(Rate, .05, 13))!;
        using var clip = new BoundedTestAudio(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1));
        var input = Mix(NoiseSamples(Rate / 4, .05, 14), Tone(Rate / 4, .2, 440));
        clip.Append(Encode(input));
        var settings = new MicrophoneVoiceChainSettings(automaticGain: Agc, bypass: false, noiseSuppression: Noise);

        var expected = input.ToArray();
        new MicrophoneVoiceChain(Rate, 1, settings, profile).Process(expected);

        var playback = clip.CreatePlayback(1, () => true, voice: settings, noiseProfile: profile);
        var output = new byte[clip.Length];
        int position = 0;
        int[] reads = [12, 4000, 36, 8 * BoundedTestAudio.ClipProvider.VoiceBlockFrames + 4];
        for (int index = 0; position < output.Length; index++)
        {
            int count = Math.Min(reads[index % reads.Length], output.Length - position);
            Assert.Equal(count, playback.Read(output.AsSpan(position, count)));
            position += count;
        }
        Assert.Equal(expected, Decode(output));

        var original = new byte[clip.Length];
        Assert.Equal(original.Length, clip.CreatePlayback(1, () => true).Read(original));
        Assert.Equal(input, Decode(original));
        Assert.Throws<ArgumentException>(() => clip.CreatePlayback(1, () => true, voice: settings));
    }

    [Fact]
    public void EngineLearnsFromAnExplicitSilentTakeAndDiscardsTheProfileOnClearSelectionAndDisposal()
    {
        long revision = 1;
        var backend = new MicrophoneTestTests.FakeBackend();
        var engine = new MicrophoneTestEngine(backend, value => value == revision);
        engine.Select("input", "output", revision);
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);
        Assert.False(engine.Snapshot.CanLearnNoiseProfile);
        engine.LearnNoiseProfile(revision);
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);

        // Durante a gravação o perfil não pode ser criado.
        engine.Record(revision, TimeSpan.Zero);
        backend.Capture.Receive!(Encode(NoiseSamples(Rate, .05, 15)));
        Assert.False(engine.Snapshot.CanLearnNoiseProfile);
        engine.LearnNoiseProfile(revision);
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);
        engine.Stop();
        engine.Tick(TimeSpan.Zero);
        Assert.True(engine.Snapshot.CanLearnNoiseProfile);

        engine.LearnNoiseProfile(revision);
        var learned = engine.Snapshot;
        Assert.Equal(TimeSpan.FromSeconds(1), learned.NoiseProfileDuration);
        Assert.Equal(MicrophoneTestState.Idle, learned.State);
        Assert.False(learned.CanPlay);
        Assert.False(learned.CanLearnNoiseProfile);
        Assert.Equal(TimeSpan.Zero, learned.RecordedDuration);
        Assert.Equal(StudioStrings.Format("MicrophoneNoiseProfile.Ready", 1.0), learned.Message);
        Assert.Equal(0, backend.Playback.Starts);

        // A gravação seguinte, com voz, mantém o perfil e passa pela redução de ruído.
        var voice = Tone(4_800, .2, 440);
        Record(engine, backend, revision, voice);
        Assert.Equal(TimeSpan.FromSeconds(1), engine.Snapshot.NoiseProfileDuration);
        var noiseOnly = new MicrophoneVoiceChainSettings(bypass: false, noiseSuppression: Noise);
        engine.Play(revision, 1, TimeSpan.Zero, voice: noiseOnly);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Processed"), engine.Snapshot.PlaybackMode);
        Assert.DoesNotContain(StudioStrings.Get("MicrophoneNoiseProfile.Missing"), engine.Snapshot.Message);
        var output = new byte[voice.Length * sizeof(float)];
        Assert.Equal(output.Length, backend.Source!.Read(output));
        var heard = Decode(output);
        int latency = Noise.Create(Rate).LatencyFrames;
        Assert.All(heard.Take(latency), sample => Assert.Equal(0, sample));
        Assert.Contains(heard.Skip(latency), sample => sample != 0);
        engine.Stop();
        engine.Tick(TimeSpan.Zero);

        // Limpar descarta o perfil; sem ele a etapa sai da cadeia e a mensagem avisa.
        engine.Clear();
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);
        Record(engine, backend, revision, voice);
        engine.Play(revision, 1, TimeSpan.Zero, voice: noiseOnly);
        Assert.Equal(StudioStrings.Get("MicrophoneTestEngine.OriginalSemEQ"), engine.Snapshot.PlaybackMode);
        Assert.Contains(StudioStrings.Get("MicrophoneNoiseProfile.Missing"), engine.Snapshot.Message);
        Assert.Equal(output.Length, backend.Source!.Read(output));
        Assert.Equal(voice, Decode(output));
        engine.Stop();
        engine.Tick(TimeSpan.Zero);

        // Trocar a seleção também descarta o perfil, assim como o encerramento.
        Record(engine, backend, revision, NoiseSamples(Rate, .05, 16));
        engine.LearnNoiseProfile(revision);
        Assert.True(engine.Snapshot.NoiseProfileDuration.HasValue);
        revision = 2;
        engine.Select("input", "output", revision);
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);

        Record(engine, backend, revision, NoiseSamples(Rate, .05, 17));
        engine.LearnNoiseProfile(revision);
        Assert.True(engine.Snapshot.NoiseProfileDuration.HasValue);
        engine.MarkDisposed();
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);
        Assert.False(engine.Snapshot.CanLearnNoiseProfile);
    }

    [Fact]
    public void EngineKeepsTheTakeWhenItCannotBecomeAProfile()
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        var engine = new MicrophoneTestEngine(backend, value => value == 1);
        engine.Select("input", "output", 1);
        Record(engine, backend, 1, NoiseSamples(Rate / 10, .05, 18));

        engine.LearnNoiseProfile(1);
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);
        Assert.Equal(StudioStrings.Get("MicrophoneNoiseProfile.TooShort"), engine.Snapshot.Message);
        Assert.True(engine.Snapshot.CanPlay);
        Assert.Equal(MicrophoneTestState.Ready, engine.Snapshot.State);

        // Um perfil válido não é trocado por uma tentativa curta.
        Record(engine, backend, 1, NoiseSamples(Rate, .05, 19));
        engine.LearnNoiseProfile(1);
        Record(engine, backend, 1, NoiseSamples(Rate / 10, .05, 20));
        engine.LearnNoiseProfile(1);
        Assert.Equal(TimeSpan.FromSeconds(1), engine.Snapshot.NoiseProfileDuration);
        Assert.True(engine.Snapshot.CanPlay);

        // Fora das taxas dos efeitos a gravação continua disponível, sem perfil novo.
        engine.Clear();
        backend.Capture.Format = WaveFormat.CreateIeeeFloatWaveFormat(16_000, 1);
        Record(engine, backend, 1, NoiseSamples(16_000, .05, 21));
        Assert.False(engine.Snapshot.CanLearnNoiseProfile);
        engine.LearnNoiseProfile(1);
        Assert.False(engine.Snapshot.NoiseProfileDuration.HasValue);
        Assert.Equal(StudioStrings.Format("MicrophoneNoiseProfile.UnsupportedRate", 16_000), engine.Snapshot.Message);
        Assert.True(engine.Snapshot.CanPlay);
        engine.MarkDisposed();
    }

    [Fact]
    public async Task SessionLearnsTheProfileOnTheOwnerAndClearDiscardsIt()
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        backend.Capture.Format = new WaveFormat(Rate, 16, 1);
        await using var session = new MicrophoneTestSession(backend);
        await session.SelectAsync("input", "output");
        await session.RecordAsync();
        var silent = new byte[Rate * 2];
        var random = new Random(22);
        for (int offset = 0; offset < silent.Length; offset += 2)
            BinaryPrimitives.WriteInt16LittleEndian(silent.AsSpan(offset), (short)random.Next(-1_600, 1_600));
        backend.Capture.Receive!(silent);
        await session.StopAsync();

        await session.LearnNoiseProfileAsync();
        Assert.Equal(TimeSpan.FromSeconds(1), session.Latest.NoiseProfileDuration);
        Assert.False(session.Latest.CanPlay);
        Assert.Equal(0, backend.Playback.Starts);

        await session.ClearAsync();
        Assert.False(session.Latest.NoiseProfileDuration.HasValue);
    }

    private static void Record(MicrophoneTestEngine engine, MicrophoneTestTests.FakeBackend backend, long revision, float[] samples)
    {
        engine.Record(revision, TimeSpan.Zero);
        backend.Capture.Receive!(Encode(samples));
        engine.Stop();
        engine.Tick(TimeSpan.Zero);
    }

    private static float[] NoiseSamples(int samples, double amplitude, int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, samples).Select(_ => (float)((random.NextDouble() * 2 - 1) * amplitude)).ToArray();
    }

    private static float[] Tone(int samples, double amplitude, double hz) =>
        Enumerable.Range(0, samples).Select(index => (float)(amplitude * Math.Sin(2 * Math.PI * hz * index / Rate))).ToArray();

    private static float[] Mix(float[] first, float[] second) => first.Zip(second, (a, b) => a + b).ToArray();

    private static float[] Interleave(float[] left, float[] right)
    {
        var interleaved = new float[left.Length * 2];
        for (int frame = 0; frame < left.Length; frame++)
        {
            interleaved[2 * frame] = left[frame];
            interleaved[2 * frame + 1] = right[frame];
        }
        return interleaved;
    }

    private static double RootMeanSquare(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (float sample in samples) sum += sample * sample;
        return Math.Sqrt(sum / samples.Length);
    }

    private static byte[] Encode(float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        for (int index = 0; index < samples.Length; index++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(sizeof(float) * index), samples[index]);
        return bytes;
    }

    private static float[] Decode(byte[] bytes)
    {
        var samples = new float[bytes.Length / sizeof(float)];
        for (int index = 0; index < samples.Length; index++)
            samples[index] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(sizeof(float) * index));
        return samples;
    }
}
