using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Teto com lookahead como etapa opcional da cadeia de efeitos avançados (EFX-I18), só com PCM
// sintético em memória, sem dispositivo, rota ou arquivo. A etapa é opcional: sem ela, a cadeia é a
// mesma de antes e não há atraso. As comparações bit a bit usam o `PlaybackLookaheadLimiter` sozinho
// (EFX-I12/I13) sobre a mesma entrada, em bloco. Na prévia, o atraso é compensado; ao
// vivo, a cadeia nova é preparada antes do fade (EFX-I19).
public sealed class PreviewLookaheadCeilingTests
{
    private const int Rate = 48000;
    private const int Frames = 6000;

    public static TheoryData<int, int, bool> Cases()
    {
        var data = new TheoryData<int, int, bool>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int channels in new[] { 1, 2 })
                foreach (bool truePeak in new[] { false, true })
                    data.Add(rate, channels, truePeak);
        return data;
    }

    [Fact]
    public void SettingsKeepTheLimiterRangesAndTheLookaheadRange()
    {
        var defaults = new LookaheadCeilingSettings(true);
        Assert.True(defaults.Enabled);
        Assert.Equal(-1, defaults.CeilingDb);
        Assert.Equal(80, defaults.ReleaseMs);
        Assert.Equal(PlaybackLookaheadLimiter.DefaultLookaheadMs, defaults.LookaheadMs);
        Assert.False(defaults.TruePeakDetection);
        Assert.False(LookaheadCeilingSettings.Off.Enabled);

        // Extremos aceitos.
        var low = new LookaheadCeilingSettings(true, ceilingDb: -24, releaseMs: 1, lookaheadMs: .5, truePeakDetection: true);
        Assert.Equal(-24, low.CeilingDb);
        Assert.Equal(1, low.ReleaseMs);
        Assert.Equal(.5, low.LookaheadMs);
        Assert.True(low.TruePeakDetection);
        var high = new LookaheadCeilingSettings(true, ceilingDb: 0, releaseMs: 500, lookaheadMs: 20);
        Assert.Equal(0, high.CeilingDb);
        Assert.Equal(500, high.ReleaseMs);
        Assert.Equal(20, high.LookaheadMs);

        // Fora da faixa é recusado mesmo com a etapa desligada.
        foreach (bool enabled in new[] { true, false })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, ceilingDb: -24.01));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, ceilingDb: .01));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, ceilingDb: double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, releaseMs: .99));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, releaseMs: 500.01));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, lookaheadMs: .49));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, lookaheadMs: 20.01));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LookaheadCeilingSettings(enabled, lookaheadMs: double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new LookaheadCeilingSettings(enabled, lookaheadMs: double.PositiveInfinity));
        }
    }

    [Fact]
    public void AbsentOrDisabledCeilingKeepsTheChainDisabledAndWithoutLatency()
    {
        var plain = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off);
        Assert.Null(plain.LookaheadCeiling);
        Assert.False(plain.HasLookaheadCeiling);
        Assert.False(plain.Enabled);

        Assert.False((plain with { LookaheadCeiling = LookaheadCeilingSettings.Off }).Enabled);
        var disabled = plain with
        {
            LookaheadCeiling = new LookaheadCeilingSettings(false, ceilingDb: -24, releaseMs: 1, lookaheadMs: 20,
                truePeakDetection: true)
        };
        Assert.False(disabled.HasLookaheadCeiling);
        Assert.False(disabled.Enabled);
        var compressed = disabled with { Compressor = new CompressorSettings(true) };
        var withoutCeiling = new PreviewEffects(Rate, 2, compressed);
        Assert.Equal(0, withoutCeiling.LatencyFrames);
        Assert.Equal(0, withoutCeiling.LookaheadCeilingFrames);

        var enabled = plain with { LookaheadCeiling = new LookaheadCeilingSettings(true) };
        Assert.True(enabled.HasLookaheadCeiling);
        Assert.True(enabled.Enabled);

        // O atraso da cadeia é o do teto: 5 ms a 48 kHz = 240 quadros, mais 24 com o pico real;
        // 0,5 ms a 44,1 kHz = 22,05 → 22 quadros.
        Assert.Equal(240, new PreviewEffects(Rate, 2, enabled).LatencyFrames);
        Assert.Equal(264, new PreviewEffects(Rate, 1, plain with
        {
            LookaheadCeiling = new LookaheadCeilingSettings(true, truePeakDetection: true)
        }).LatencyFrames);
        Assert.Equal(22, new PreviewEffects(44100, 2, plain with
        {
            LookaheadCeiling = new LookaheadCeilingSettings(true, lookaheadMs: .5)
        }).LatencyFrames);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ChainWithOnlyTheCeilingMatchesTheLimiterAlone(int rate, int channels, bool truePeak)
    {
        float[] input = LoudSignal(rate, channels, Frames, seed: 23);
        var settings = new LookaheadCeilingSettings(true, ceilingDb: -3, releaseMs: 40, lookaheadMs: 2,
            truePeakDetection: truePeak);
        float[] expected = (float[])input.Clone();
        var alone = new PlaybackLookaheadLimiter(rate, channels, new LimiterSettings(true, -3, 40), 2, truePeak);
        alone.Process(expected);

        var effects = new PreviewEffects(rate, channels, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, LookaheadCeiling: settings));
        float[] actual = ProcessFrames(effects, input, channels, level: 1);

        AssertBitEqual(expected, actual);
        Assert.Equal(alone.LatencyFrames, effects.LatencyFrames);
        Assert.True(alone.LimitedFrames > 0);
        Assert.Equal(alone.LimitedFrames, effects.LookaheadCeilingFrames);
        // Amostras inválidas da entrada viram silêncio e são contadas pela cadeia, como antes.
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
        Assert.Equal(0, effects.LimiterFrames);
        Assert.Equal(0, effects.LoudnessLimitedFrames);
        float ceiling = (float)PreviewDsp.ToAmplitude(-3);
        Assert.All(actual, sample => Assert.InRange(sample, -ceiling, ceiling));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void BelowTheCeilingTheChainOutputIsTheInputDelayedByItsLatency(int channels)
    {
        // Seno de 0,3 (cerca de −10 dBFS), abaixo do teto de −1 dBFS: o ganho fica 1 exato e a saída é a
        // entrada atrasada de LatencyFrames quadros, com os primeiros em silêncio.
        float[] input = new float[Frames * channels];
        for (int index = 0; index < input.Length; index++)
            input[index] = (float)(.3 * Math.Sin(2 * Math.PI * 997 * (index / channels) / Rate + index % channels));
        var effects = new PreviewEffects(Rate, channels, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, LookaheadCeiling: new LookaheadCeilingSettings(true, lookaheadMs: 3)));
        int latency = effects.LatencyFrames;
        Assert.Equal(144, latency);

        float[] actual = ProcessFrames(effects, input, channels, level: 1);

        float[] expected = new float[input.Length];
        Array.Copy(input, 0, expected, latency * channels, input.Length - latency * channels);
        AssertBitEqual(expected, actual);
        Assert.Equal(0, effects.LookaheadCeilingFrames);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DisabledCeilingLeavesTheExistingChainBitForBitUnchanged(int channels)
    {
        float[] input = LoudSignal(Rate, channels, Frames, seed: 7);
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -3);
        var compressor = new CompressorSettings(true, thresholdDb: -18, ratio: 3, attackMs: 2);
        var limiter = new LimiterSettings(true, ceilingDb: -3);
        var delay = new PlaybackDelaySettings(true, delayMs: 3, feedback: .4, mix: .3);

        float[] before = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter,
            Delay: delay)), input, channels, level: .7f);
        float[] off = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter,
            Delay: delay, LookaheadCeiling: LookaheadCeilingSettings.Off)), input, channels, level: .7f);
        float[] disabled = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter,
            Delay: delay, LookaheadCeiling: new LookaheadCeilingSettings(false, ceilingDb: -24, lookaheadMs: 20,
                truePeakDetection: true))), input, channels, level: .7f);

        AssertBitEqual(before, off);
        AssertBitEqual(before, disabled);
    }

    [Fact]
    public void CeilingIsTheLastStageAfterTheLevelAndTheFinalLimiter()
    {
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 4)], preampDb: -2);
        // Compressão leve (limiar −3 dBFS, razão 1,5): os picos de cerca de 1,3 que chegam a ela ainda
        // saem perto de 1, acima do limitador final (−3 dBFS) mesmo com o nível 0,9.
        var compressor = new CompressorSettings(true, thresholdDb: -3, ratio: 1.5, attackMs: 1);
        var limiter = new LimiterSettings(true, ceilingDb: -3);
        var ceiling = new LookaheadCeilingSettings(true, ceilingDb: -9, releaseMs: 30, lookaheadMs: 3,
            truePeakDetection: true);
        float[] input = LoudSignal(Rate, 2, Frames, seed: 41);

        var effects = new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, LookaheadCeiling: ceiling));
        float[] actual = ProcessFrames(effects, input, 2, level: .9f);

        // Mesma composição montada à mão: equalizador, compressor, nível, limitador e teto com
        // lookahead, nessa ordem.
        var eq = new ParametricEqualizer(Rate, 2, equalizer);
        var squash = new PeakCompressor(Rate, compressor);
        var peak = new PeakLimiter(Rate, limiter);
        var lookahead = new PlaybackLookaheadLimiter(Rate, 2, new LimiterSettings(true, -9, 30), 3, truePeakDetection: true);
        float[] expected = new float[input.Length];
        float[] frame = new float[2];
        for (int offset = 0; offset < input.Length; offset += 2)
        {
            float left = PreviewDsp.IsValidSample(input[offset]) ? input[offset] : 0;
            float right = PreviewDsp.IsValidSample(input[offset + 1]) ? input[offset + 1] : 0;
            left = eq.Process(left, 0);
            right = eq.Process(right, 1);
            squash.ProcessFrame(ref left, ref right);
            left *= .9f;
            right *= .9f;
            peak.ProcessFrame(ref left, ref right);
            frame[0] = left;
            frame[1] = right;
            lookahead.Process(frame);
            expected[offset] = frame[0];
            expected[offset + 1] = frame[1];
        }

        AssertBitEqual(expected, actual);
        // O limitador final (−3 dBFS) agiu, e o teto com lookahead (−9 dBFS), depois dele, também.
        Assert.True(effects.LimiterFrames > 0);
        Assert.True(effects.LookaheadCeilingFrames > 0);
        Assert.Equal(lookahead.LimitedFrames, effects.LookaheadCeilingFrames);
    }

    // Prévia (EFX-I19): o começo atrasado é descartado e o fim é completado com silêncio na entrada do
    // teto, então a reprodução tem a duração do clipe e fica alinhada com ele em qualquer tamanho de leitura.
    [Theory]
    [InlineData(1, true, 6000, 4096)]
    [InlineData(2, true, 6000, 1000)]
    [InlineData(1, false, 6000, 998)]
    [InlineData(2, false, 6000, 1 << 20)]
    // Clipe mais curto que o atraso (984 quadros).
    [InlineData(2, true, 100, 64)]
    public void PreviewPlaybackStaysAlignedAndKeepsTheEndOfTheClip(int channels, bool floatingPoint, int frames, int readBytes)
    {
        byte[] pcm = Pcm(QuietSine(channels, frames), floatingPoint);
        using var clip = Clip(channels, floatingPoint, pcm);
        var provider = clip.CreatePlayback(1, () => true, effects: OnlyCeiling(new(true, lookaheadMs: 20,
            truePeakDetection: true)));

        Assert.Equal(pcm, ReadAll(provider, readBytes));
        Assert.Equal(0, provider.LimiterFrames);
        Assert.Equal(0, provider.LimitedSamples);
    }

    [Fact]
    public void PreviewPlaybackLimitsUpToTheLastFrameAndReportsTheAttenuatedFrames()
    {
        float[] input = LoudSignal(Rate, 2, Frames, seed: 5);
        input[^2] = 1.7f;
        input[^1] = -1.9f;
        using var clip = Clip(2, true, Pcm(input, true));
        var provider = clip.CreatePlayback(1, () => true, effects: OnlyCeiling(new(true, ceilingDb: -3, lookaheadMs: 2)));
        float[] actual = MemoryMarshal.Cast<byte, float>(ReadAll(provider, 4096)).ToArray();

        // O mesmo limitador sozinho, com o silêncio do fim, sem os primeiros quadros atrasados.
        var alone = new PlaybackLookaheadLimiter(Rate, 2, new LimiterSettings(true, -3), 2, truePeakDetection: false);
        int delay = alone.LatencyFrames * 2;
        float[] padded = new float[input.Length + delay];
        input.CopyTo(padded, 0);
        alone.Process(padded);

        AssertBitEqual(padded[delay..], actual);
        Assert.NotEqual(0, actual[^1]);
        Assert.True(alone.LimitedFrames > 0);
        Assert.Equal(alone.LimitedFrames, provider.LimiterFrames);
        Assert.Equal((long)InvalidCount(input), provider.SanitizedSamples);
    }

    [Fact]
    public void PreviewPlaybackKeepsTheVoiceChainAlignedWithTheCeiling()
    {
        byte[] pcm = Pcm(QuietSine(2, Frames), true);
        var voice = new MicrophoneVoiceChainSettings(deEsser: new(true, thresholdDb: -40), bypass: false);
        using var clip = Clip(2, true, pcm);
        byte[] expected = ReadAll(clip.CreatePlayback(1, () => true, voice: voice), 4096);
        byte[] actual = ReadAll(clip.CreatePlayback(1, () => true, effects: OnlyCeiling(new(true)), voice: voice), 1000);

        Assert.NotEqual(pcm, expected);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void InvalidatedPreviewPlaybackReturnsNothing()
    {
        using var clip = Clip(2, true, Pcm(QuietSine(2, Frames), true));
        bool current = true;
        var provider = clip.CreatePlayback(1, () => current, effects: OnlyCeiling(new(true)));
        byte[] buffer = new byte[800];
        Assert.Equal(buffer.Length, provider.Read(buffer));
        current = false;
        Assert.Equal(0, provider.Read(buffer));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void LivePlaybackStartsWithTheCeilingFromTheFirstPacket(int channels)
    {
        float[] input = LoudSignal(Rate, channels, Frames, seed: 11);
        float[] expected = (float[])input.Clone();
        var alone = new PlaybackLookaheadLimiter(Rate, channels, new LimiterSettings(true, -3), 5, truePeakDetection: false);
        alone.Process(expected);
        var live = new LivePlaybackEffects(Rate, channels);
        live.Publish(null, OnlyCeiling(new(true, ceilingDb: -3)), bypass: false);

        ProcessPackets(live, input, 480 * channels);

        AssertBitEqual(expected, input);
    }

    // Ao vivo (EFX-I19): a cadeia nova só entra no fade depois de receber LatencyFrames quadros; até lá sai
    // só a antiga, sem o silêncio inicial do teto.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TurningTheCeilingOnLiveWarmsTheNewChainBeforeTheFade(int channels)
    {
        const int latency = 240, fade = 240;
        float[] input = QuietSine(channels, 4096);
        float[] output = (float[])input.Clone();
        var live = new LivePlaybackEffects(Rate, channels);
        int start = 512 * channels;
        live.Process(output.AsSpan(0, start));
        live.Publish(null, OnlyCeiling(new(true)), bypass: false);
        ProcessPackets(live, output.AsSpan(start), 100 * channels);

        for (int index = 0; index < output.Length; index++)
        {
            int frame = index / channels - 512;
            float dry = input[index];
            float delayed = frame < latency ? 0 : input[index - latency * channels];
            float weight = (float)Math.Clamp(frame - latency, 0, fade - 1) / (fade - 1);
            float expected = frame < latency ? dry : dry * (1 - weight) + delayed * weight;
            Assert.Equal(expected, output[index]);
        }
    }

    // Duas cadeias com o mesmo atraso ficam alinhadas: trocar outro ajuste com o teto ligado não abre buraco
    // nem soma o sinal com uma cópia deslocada dele.
    [Fact]
    public void EditingWithTheCeilingOnKeepsTheLiveSignalAligned()
    {
        float[] input = QuietSine(2, 4096);
        float[] output = (float[])input.Clone();
        var live = new LivePlaybackEffects(Rate, 2);
        live.Publish(null, OnlyCeiling(new(true)), bypass: false);
        live.Process(output.AsSpan(0, 1024));
        live.Publish(null, OnlyCeiling(new(true, ceilingDb: -2, releaseMs: 200)), bypass: false);
        ProcessPackets(live, output.AsSpan(1024), 256);

        for (int index = 480; index < output.Length; index++)
            Assert.Equal(input[index - 480], output[index], 1e-6f);
    }

    [Fact]
    public void TurningTheCeilingOffLiveFadesAtOnceToTheUndelayedSignal()
    {
        float[] input = QuietSine(2, 4096);
        float[] output = (float[])input.Clone();
        var live = new LivePlaybackEffects(Rate, 2);
        live.Publish(null, OnlyCeiling(new(true)), bypass: false);
        live.Process(output.AsSpan(0, 2048));
        live.Publish(null, null, bypass: true);
        live.Process(output.AsSpan(2048));

        // Primeiro quadro do fade: só a cadeia antiga; do último em diante, só a nova, sem atraso.
        Assert.Equal(input[2048 - 480], output[2048]);
        for (int index = 2048 + 239 * 2; index < output.Length; index++) Assert.Equal(input[index], output[index]);
    }

    [Fact]
    public void PublicationWhileTheCeilingWarmsUpIsAppliedAfterItsFade()
    {
        float[] input = QuietSine(2, 8192);
        float[] output = (float[])input.Clone();
        var live = new LivePlaybackEffects(Rate, 2);
        live.Process(output.AsSpan(0, 1024));
        live.Publish(null, OnlyCeiling(new(true, lookaheadMs: 20)), bypass: false);
        live.Process(output.AsSpan(1024, 200));
        live.Publish(null, null, bypass: true);
        live.Process(output.AsSpan(1224));

        // 960 quadros de preparo, 240 de fade para o teto e 240 de volta: no meio, o último quadro do
        // primeiro fade sai inteiro da cadeia atrasada; depois da volta, o sinal original.
        int delayedFrame = 512 + 960 + 239;
        Assert.Equal(input[(delayedFrame - 960) * 2], output[delayedFrame * 2]);
        for (int index = (512 + 960 + 240 + 239) * 2; index < output.Length; index++)
            Assert.Equal(input[index], output[index]);
    }

    private static PreviewEffectsSettings OnlyCeiling(LookaheadCeilingSettings ceiling) =>
        new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off, LookaheadCeiling: ceiling);

    // Cerca de −12 dBFS, em passos exatos de 1/32768 para o mesmo sinal servir ao PCM de 16 bits.
    private static float[] QuietSine(int channels, int frames)
    {
        float[] audio = new float[frames * channels];
        for (int index = 0; index < audio.Length; index++)
            audio[index] = (float)(Math.Round(8000 * Math.Sin(2 * Math.PI * 997 * (index / channels) / Rate + index % channels)) / 32768);
        return audio;
    }

    private static byte[] Pcm(float[] audio, bool floatingPoint) => floatingPoint
        ? MemoryMarshal.AsBytes<float>(audio).ToArray()
        : MemoryMarshal.AsBytes<short>(audio.Select(sample => (short)(sample * 32768)).ToArray()).ToArray();

    private static BoundedTestAudio Clip(int channels, bool floatingPoint, byte[] pcm)
    {
        var clip = new BoundedTestAudio(floatingPoint ? WaveFormat.CreateIeeeFloatWaveFormat(Rate, channels)
            : new WaveFormat(Rate, 16, channels));
        clip.Append(pcm);
        return clip;
    }

    private static byte[] ReadAll(BoundedTestAudio.ClipProvider provider, int readBytes)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[readBytes];
        while (provider.Read(buffer) is > 0 and var read) output.Write(buffer, 0, read);
        return output.ToArray();
    }

    private static void ProcessPackets(LivePlaybackEffects live, Span<float> audio, int packet)
    {
        for (int offset = 0; offset < audio.Length; offset += packet)
            live.Process(audio.Slice(offset, Math.Min(packet, audio.Length - offset)));
    }

    // Seno de 440 Hz em 1,2 (no direito, com fase deslocada) somado a ruído determinístico de
    // amplitude 0,4, com alguns valores inválidos espalhados: passa do teto com folga.
    private static float[] LoudSignal(int rate, int channels, int frames, int seed)
    {
        var random = new Random(seed);
        float[] audio = new float[frames * channels];
        for (int frame = 0; frame < frames; frame++)
            for (int channel = 0; channel < channels; channel++)
            {
                double tone = 1.2 * Math.Sin(2 * Math.PI * 440 * frame / rate + channel * .7);
                audio[frame * channels + channel] = (float)(tone + (random.NextDouble() * 2 - 1) * .4);
            }
        audio[10] = float.NaN;
        audio[101] = float.PositiveInfinity;
        audio[1000] = float.NegativeInfinity;
        audio[2001] = 2e12f;
        return audio;
    }

    private static int InvalidCount(float[] audio) => audio.Count(sample => !PreviewDsp.IsValidSample(sample));

    private static float[] ProcessFrames(PreviewEffects effects, float[] input, int channels, float level)
    {
        float[] output = (float[])input.Clone();
        if (channels == 2)
        {
            for (int offset = 0; offset < output.Length; offset += 2)
                effects.Process(ref output[offset], ref output[offset + 1], stereo: true, level);
            return output;
        }
        for (int offset = 0; offset < output.Length; offset++)
        {
            float right = 0;
            effects.Process(ref output[offset], ref right, stereo: false, level);
            Assert.Equal(0f, right);
        }
        return output;
    }

    private static void AssertBitEqual(float[] expected, float[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        // A mensagem só é montada na primeira diferença.
        for (int index = 0; index < expected.Length; index++)
            if (BitConverter.SingleToInt32Bits(expected[index]) != BitConverter.SingleToInt32Bits(actual[index]))
                Assert.Fail($"Amostra {index}: esperado {expected[index]:R}, obtido {actual[index]:R}.");
    }
}
