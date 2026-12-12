using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Virtual bass e normalização de loudness na cadeia de efeitos avançados (EFX-I16), só com PCM
// sintético em memória, sem dispositivo, rota ou arquivo. As etapas são opcionais: sem elas, a
// cadeia é a mesma de antes. As comparações bit a bit usam os processadores sozinhos (EFX-I8 e
// EFX-I9) sobre a mesma entrada, em bloco.
public sealed class PreviewVirtualBassLoudnessTests
{
    private const int Rate = 48000;
    private const int ShortFrames = 6000;
    // Mais que os ~3,3 s de sinal que a normalização exige antes do primeiro ajuste.
    private const double LongSeconds = 4.5;

    public static TheoryData<int, int, string> VirtualBassCases()
    {
        var data = new TheoryData<int, int, string>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int channels in new[] { 1, 2 })
                foreach (string name in new[] { "default", "removeLows", "quiet", "loud" })
                    data.Add(rate, channels, name);
        return data;
    }

    public static TheoryData<int, int, string> LoudnessCases()
    {
        var data = new TheoryData<int, int, string>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int channels in new[] { 1, 2 })
                foreach (string name in new[] { "boost", "cut" })
                    data.Add(rate, channels, name);
        return data;
    }

    [Fact]
    public void AbsentOrDisabledVirtualBassAndLoudnessKeepTheChainDisabled()
    {
        var plain = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off);
        Assert.Null(plain.VirtualBass);
        Assert.Null(plain.Loudness);
        Assert.False(plain.HasVirtualBass);
        Assert.False(plain.HasLoudness);
        Assert.False(plain.Enabled);

        Assert.False((plain with { VirtualBass = VirtualBassSettings.Off, Loudness = LoudnessNormalizerSettings.Off }).Enabled);
        // Desligados com ajustes fora do padrão continuam fora da cadeia.
        var disabled = plain with
        {
            VirtualBass = new VirtualBassSettings(false, cutoffHz: 150, harmonicsDb: 12, removeOriginalLows: true),
            Loudness = new LoudnessNormalizerSettings(false, targetLufs: -6, maxBoostDb: 24)
        };
        Assert.False(disabled.HasVirtualBass);
        Assert.False(disabled.HasLoudness);
        Assert.False(disabled.Enabled);

        // A intensidade mínima (−24 dB) ainda soma harmônicos: ligado basta para ativar a etapa.
        var bass = plain with { VirtualBass = new VirtualBassSettings(true, harmonicsDb: VirtualBassSettings.MinimumHarmonicsDb) };
        Assert.True(bass.HasVirtualBass);
        Assert.False(bass.HasLoudness);
        Assert.True(bass.Enabled);

        var loudness = plain with { Loudness = new LoudnessNormalizerSettings(true) };
        Assert.True(loudness.HasLoudness);
        Assert.False(loudness.HasVirtualBass);
        Assert.True(loudness.Enabled);
    }

    [Theory]
    [MemberData(nameof(VirtualBassCases))]
    public void ChainWithOnlyTheVirtualBassMatchesTheProcessorAlone(int rate, int channels, string name)
    {
        float[] input = BassSignal(rate, channels, ShortFrames, noise: .4, seed: 19);
        float[] expected = (float[])input.Clone();
        new VirtualBass(rate, channels, VirtualBassCase(name)).Process(expected);

        var effects = new PreviewEffects(rate, channels, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, VirtualBass: VirtualBassCase(name)));
        float[] actual = ProcessFrames(effects, input, channels);

        AssertBitEqual(expected, actual);
        // Os harmônicos de fato entraram (a saída não é a entrada protegida).
        Assert.Contains(Enumerable.Range(0, input.Length), index =>
            PreviewDsp.IsValidSample(input[index]) && actual[index] != input[index]);
        // Amostras inválidas da entrada viram silêncio e são contadas pela cadeia, como antes.
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
        Assert.Equal(0, effects.LoudnessLimitedFrames);
    }

    [Theory]
    [MemberData(nameof(LoudnessCases))]
    public void ChainWithOnlyTheLoudnessNormalizerMatchesTheProcessorAlone(int rate, int channels, string name)
    {
        bool boost = name == "boost";
        int frames = (int)(LongSeconds * rate);
        float[] input = BassSignal(rate, channels, frames, noise: boost ? .04 : .9, seed: 31);
        LoudnessNormalizerSettings settings = boost
            ? new LoudnessNormalizerSettings(true, targetLufs: -12, maxBoostDb: 18, adjustDbPerSecond: 20)
            : new LoudnessNormalizerSettings(true, targetLufs: -30, maxCutDb: 18, adjustDbPerSecond: 20, ceilingDb: -6);
        float[] expected = (float[])input.Clone();
        var alone = new LoudnessNormalizer(rate, channels, settings);
        alone.Process(expected);

        var effects = new PreviewEffects(rate, channels, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Loudness: settings));
        float[] actual = ProcessFrames(effects, input, channels);

        AssertBitEqual(expected, actual);
        // O ajuste chegou a acontecer dentro do trecho: subiu no caso baixo e desceu no caso alto.
        if (boost) Assert.True(alone.GainDb > 0, $"Ganho {alone.GainDb} dB.");
        else Assert.True(alone.GainDb < 0, $"Ganho {alone.GainDb} dB.");
        Assert.Equal(alone.LimitedFrames, effects.LoudnessLimitedFrames);
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
        Assert.Equal(0, effects.LimiterFrames);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DisabledVirtualBassAndLoudnessLeaveTheExistingChainBitForBitUnchanged(int channels)
    {
        float[] input = BassSignal(Rate, channels, ShortFrames, noise: .5, seed: 7);
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -3);
        var compressor = new CompressorSettings(true, thresholdDb: -18, ratio: 3, attackMs: 2);
        var limiter = new LimiterSettings(true, ceilingDb: -3);
        var image = new StereoImageSettings(crossfeedLevel: .3);
        var delay = new PlaybackDelaySettings(true, delayMs: 3, feedback: .4, mix: .3);

        float[] before = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter, image,
            Delay: delay)), input, channels);
        float[] off = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter, image,
            Delay: delay, VirtualBass: VirtualBassSettings.Off, Loudness: LoudnessNormalizerSettings.Off)), input, channels);
        float[] disabled = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter, image,
            Delay: delay, VirtualBass: new VirtualBassSettings(false, cutoffHz: 200, harmonicsDb: 12, removeOriginalLows: true),
            Loudness: new LoudnessNormalizerSettings(false, targetLufs: -6, maxBoostDb: 24, ceilingDb: -24))), input, channels);

        AssertBitEqual(before, off);
        AssertBitEqual(before, disabled);
    }

    [Fact]
    public void VirtualBassAndLoudnessTakeTheirPlacesInTheFullChain()
    {
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 4)], preampDb: -2);
        var compressor = new CompressorSettings(true, thresholdDb: -30, ratio: 2, attackMs: 1);
        var limiter = new LimiterSettings(true, ceilingDb: -3);
        var image = new StereoImageSettings(crossfeedLevel: .3, crossfeedDelayMicroseconds: 200);
        var width = new StereoWidthSettings(width: 1.4, normalize: false);
        var bassMono = new StereoBassMonoSettings(true, crossoverHz: 120);
        var bass = new VirtualBassSettings(true, cutoffHz: 90, harmonicsDb: 3, removeOriginalLows: true);
        var delay = new PlaybackDelaySettings(true, delayMs: 9, feedback: .5, mix: .3, pingPong: true);
        var reverb = new PlaybackReverbSettings(true, preDelayMs: 2, decaySeconds: .8, mix: .3);
        var loudness = new LoudnessNormalizerSettings(true, targetLufs: -10, maxBoostDb: 24, adjustDbPerSecond: 20);
        float[] input = BassSignal(Rate, 2, (int)(LongSeconds * Rate), noise: .05, seed: 53);

        var effects = new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, image, width, bassMono, delay,
            reverb, bass, loudness));
        float[] actual = new float[input.Length];
        for (int offset = 0; offset < input.Length; offset += 2)
        {
            float left = input[offset];
            float right = input[offset + 1];
            effects.Process(ref left, ref right, stereo: true, level: .8f);
            actual[offset] = left;
            actual[offset + 1] = right;
        }

        // Mesma composição montada à mão: equalizador, virtual bass, delay, reverb, imagem, largura,
        // graves mono, compressor, normalização, nível e limitador, nessa ordem.
        var eq = new ParametricEqualizer(Rate, 2, equalizer);
        var harmonics = new VirtualBass(Rate, 2, bass);
        var echo = new PlaybackDelay(Rate, 2, delay);
        var room = new PlaybackReverb(Rate, 2, reverb);
        var stereo = new StereoImageProcessor(Rate, image);
        var wide = new StereoWidthProcessor(width);
        var mono = new StereoBassMonoFilter(Rate, bassMono);
        var squash = new PeakCompressor(Rate, compressor);
        var normalizer = new LoudnessNormalizer(Rate, 2, loudness);
        var peak = new PeakLimiter(Rate, limiter);
        float[] expected = new float[input.Length];
        float[] frame = new float[2];
        for (int offset = 0; offset < input.Length; offset += 2)
        {
            float left = PreviewDsp.IsValidSample(input[offset]) ? input[offset] : 0;
            float right = PreviewDsp.IsValidSample(input[offset + 1]) ? input[offset + 1] : 0;
            left = eq.Process(left, 0);
            right = eq.Process(right, 1);
            frame[0] = left;
            frame[1] = right;
            harmonics.Process(frame);
            echo.Process(frame);
            room.Process(frame);
            left = frame[0];
            right = frame[1];
            stereo.ProcessFrame(ref left, ref right);
            wide.ProcessFrame(ref left, ref right);
            mono.ProcessFrame(ref left, ref right);
            squash.ProcessFrame(ref left, ref right);
            frame[0] = left;
            frame[1] = right;
            normalizer.Process(frame);
            left = frame[0] * .8f;
            right = frame[1] * .8f;
            peak.ProcessFrame(ref left, ref right);
            expected[offset] = left;
            expected[offset + 1] = right;
        }

        AssertBitEqual(expected, actual);
        // A normalização chegou a ajustar o ganho, então a posição dela pesa no resultado.
        Assert.True(normalizer.GainDb > 0, $"Ganho {normalizer.GainDb} dB.");
    }

    [Fact]
    public void LoudnessCeilingHoldsThePeakWithoutTheFinalLimiter()
    {
        // Seno de 1 kHz em 0,2 (cerca de −17 LUFS) com alvo −6 LUFS: o ganho sobe até +11 dB depois
        // dos ~3,3 s iniciais e passaria de 0,7; o teto próprio da normalização (−6 dBFS) segura o pico
        // mesmo com o limitador final desligado.
        var effects = new PreviewEffects(Rate, 1, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Loudness: new LoudnessNormalizerSettings(true, targetLufs: -6, maxBoostDb: 24,
                adjustDbPerSecond: 20, ceilingDb: -6)));
        float ceiling = (float)PreviewDsp.ToAmplitude(-6);

        float loudest = 0;
        for (int frame = 0; frame < 6 * Rate; frame++)
        {
            float left = (float)(.2 * Math.Sin(2 * Math.PI * 1000 * frame / Rate));
            float right = 0;
            effects.Process(ref left, ref right, stereo: false, level: 1);
            // Sem montar a mensagem a cada quadro: são 288.000 quadros.
            if (MathF.Abs(left) > ceiling) Assert.Fail($"Quadro {frame}: {left:R} acima do teto.");
            Assert.Equal(0f, right);
            loudest = MathF.Max(loudest, MathF.Abs(left));
        }
        Assert.True(effects.LoudnessLimitedFrames > 0);
        Assert.Equal(0, effects.LimiterFrames);
        // O ganho subiu de fato: o pico final ficou bem acima dos 0,2 da entrada.
        Assert.True(loudest > .45f, $"Pico {loudest:R}.");
    }

    [Fact]
    public void LiveChainAppliesTheVirtualBassFromTheFirstPacketInMonoAndStereo()
    {
        var bass = new VirtualBassSettings(true, cutoffHz: 120, harmonicsDb: 0);
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, VirtualBass: bass);

        foreach (int channels in new[] { 1, 2 })
        {
            // Seno de 50 Hz em 0,25: os harmônicos somados ficam longe de 1, sem a normalização do pico
            // do quadro da reprodução ao vivo.
            float[] packet = new float[2048 * channels];
            for (int index = 0; index < packet.Length; index++)
                packet[index] = (float)(.25 * Math.Sin(2 * Math.PI * 50 * (index / channels) / Rate));
            float[] expected = (float[])packet.Clone();
            new VirtualBass(Rate, channels, bass).Process(expected);

            var live = new LivePlaybackEffects(Rate, channels);
            live.Publish(null, settings, bypass: false);
            live.Process(packet);

            AssertBitEqual(expected, packet);
            Assert.All(packet, sample => Assert.InRange(sample, -1f, 1f));
        }
    }

    private static VirtualBassSettings VirtualBassCase(string name) => name switch
    {
        "default" => new VirtualBassSettings(true),
        "removeLows" => new VirtualBassSettings(true, cutoffHz: 150, harmonicsDb: 3, removeOriginalLows: true),
        "quiet" => new VirtualBassSettings(true, cutoffHz: VirtualBassSettings.MinimumCutoffHz,
            harmonicsDb: VirtualBassSettings.MinimumHarmonicsDb),
        "loud" => new VirtualBassSettings(true, cutoffHz: VirtualBassSettings.MaximumCutoffHz,
            harmonicsDb: VirtualBassSettings.MaximumHarmonicsDb, removeOriginalLows: true),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    // Seno grave de 60 Hz (0,3 em cada canal; no direito, com fase deslocada) somado a ruído
    // determinístico de amplitude `noise`, com alguns valores inválidos espalhados.
    private static float[] BassSignal(int rate, int channels, int frames, double noise, int seed)
    {
        var random = new Random(seed);
        float[] audio = new float[frames * channels];
        for (int frame = 0; frame < frames; frame++)
            for (int channel = 0; channel < channels; channel++)
            {
                double tone = .3 * Math.Sin(2 * Math.PI * 60 * frame / rate + channel * .7);
                audio[frame * channels + channel] = (float)(tone * Math.Min(1, noise * 4) + (random.NextDouble() * 2 - 1) * noise);
            }
        audio[10] = float.NaN;
        audio[101] = float.PositiveInfinity;
        audio[1000] = float.NegativeInfinity;
        audio[2001] = 2e12f;
        return audio;
    }

    private static int InvalidCount(float[] audio) => audio.Count(sample => !PreviewDsp.IsValidSample(sample));

    private static float[] ProcessFrames(PreviewEffects effects, float[] input, int channels)
    {
        float[] output = (float[])input.Clone();
        if (channels == 2)
        {
            for (int offset = 0; offset < output.Length; offset += 2)
                effects.Process(ref output[offset], ref output[offset + 1], stereo: true, level: 1);
            return output;
        }
        for (int offset = 0; offset < output.Length; offset++)
        {
            float right = 0;
            effects.Process(ref output[offset], ref right, stereo: false, level: 1);
            Assert.Equal(0f, right);
        }
        return output;
    }

    private static void AssertBitEqual(float[] expected, float[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        // A mensagem só é montada na primeira diferença: os trechos longos têm até 432.000 amostras.
        for (int index = 0; index < expected.Length; index++)
            if (BitConverter.SingleToInt32Bits(expected[index]) != BitConverter.SingleToInt32Bits(actual[index]))
                Assert.Fail($"Amostra {index}: esperado {expected[index]:R}, obtido {actual[index]:R}.");
    }
}
