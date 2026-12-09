using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Largura estéreo e graves mono na cadeia de efeitos avançados (F10-I9), só com PCM sintético em
// memória, sem dispositivo, rota ou arquivo. As duas etapas são opcionais: sem elas, a cadeia é a
// mesma de antes.
public sealed class PreviewStereoWidthBassMonoTests
{
    private const int Rate = 48000;
    private const int Frames = 4096;

    public static TheoryData<int, string> StageCases()
    {
        var data = new TheoryData<int, string>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (string name in new[] { "narrow", "wide", "wideRaw", "invertLeft", "invertBoth", "bass80", "bass250" })
                data.Add(rate, name);
        return data;
    }

    [Fact]
    public void AbsentOrInactiveStagesKeepTheChainDisabled()
    {
        var plain = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off);
        Assert.Null(plain.StereoWidth);
        Assert.Null(plain.StereoBassMono);
        Assert.False(plain.HasStereoWidth);
        Assert.False(plain.HasStereoBassMono);
        Assert.False(plain.Enabled);

        Assert.False((plain with { StereoWidth = StereoWidthSettings.Off }).Enabled);
        // Normalização desligada com largura 1 não muda nada e não liga a etapa.
        Assert.False((plain with { StereoWidth = new StereoWidthSettings(normalize: false) }).Enabled);
        Assert.False((plain with { StereoBassMono = StereoBassMonoSettings.Off }).Enabled);
        // Um corte diferente com os graves mono desligados também não liga a etapa.
        Assert.False((plain with { StereoBassMono = new StereoBassMonoSettings(false, 200) }).Enabled);

        var width = plain with { StereoWidth = new StereoWidthSettings(width: 1.5) };
        Assert.True(width.HasStereoWidth);
        Assert.True(width.Enabled);
        var polarity = plain with { StereoWidth = new StereoWidthSettings(invertRightPolarity: true) };
        Assert.True(polarity.HasStereoWidth);
        Assert.True(polarity.Enabled);
        var bass = plain with { StereoBassMono = new StereoBassMonoSettings(true) };
        Assert.True(bass.HasStereoBassMono);
        Assert.True(bass.Enabled);
    }

    [Theory]
    [MemberData(nameof(StageCases))]
    public void FrameByFrameProcessingMatchesBlockProcessingBitForBit(int rate, string name)
    {
        float[] input = Signal(seed: 13);
        float[] block = (float[])input.Clone();
        ProcessBlock(rate, name, block);

        float[] frames = (float[])input.Clone();
        var (width, bass) = Stage(name);
        var widthProcessor = width is null ? null : new StereoWidthProcessor(width);
        var bassFilter = bass is null ? null : new StereoBassMonoFilter(rate, bass);
        for (int offset = 0; offset < frames.Length; offset += 2)
        {
            widthProcessor?.ProcessFrame(ref frames[offset], ref frames[offset + 1]);
            bassFilter?.ProcessFrame(ref frames[offset], ref frames[offset + 1]);
        }

        AssertBitEqual(block, frames);
    }

    [Theory]
    [MemberData(nameof(StageCases))]
    public void ChainWithOnlyTheStageMatchesTheProcessorAlone(int rate, string name)
    {
        float[] input = Signal(seed: 29);
        float[] expected = (float[])input.Clone();
        ProcessBlock(rate, name, expected);

        var (width, bass) = Stage(name);
        var effects = new PreviewEffects(rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, StereoWidth: width, StereoBassMono: bass));
        float[] actual = ProcessFrames(effects, input);

        AssertBitEqual(expected, actual);
        // Amostras inválidas da entrada viram silêncio e são contadas pela cadeia, como antes.
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
    }

    [Fact]
    public void InactiveStagesLeaveTheExistingChainBitForBitUnchanged()
    {
        float[] input = Signal(seed: 7);
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -3);
        var compressor = new CompressorSettings(true, thresholdDb: -18, ratio: 3, attackMs: 2);
        var limiter = new LimiterSettings(true, ceilingDb: -3);
        var image = new StereoImageSettings(crossfeedLevel: .3);

        float[] before = ProcessFrames(new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, image)), input);
        float[] off = ProcessFrames(new PreviewEffects(Rate, 2,
            new(equalizer, compressor, limiter, image, StereoWidthSettings.Off, StereoBassMonoSettings.Off)), input);
        float[] neutral = ProcessFrames(new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, image,
            new StereoWidthSettings(normalize: false), new StereoBassMonoSettings(false, 250))), input);

        AssertBitEqual(before, off);
        AssertBitEqual(before, neutral);
    }

    [Fact]
    public void MonoStreamIgnoresWidthAndBassMono()
    {
        var effects = new PreviewEffects(Rate, 1, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, StereoWidth: new StereoWidthSettings(width: 0, invertLeftPolarity: true),
            StereoBassMono: new StereoBassMonoSettings(true, 300)));

        foreach (float sample in new[] { .5f, -.25f, -0f, float.Epsilon, 1f })
        {
            float left = sample;
            float right = 0;
            effects.Process(ref left, ref right, stereo: false, level: 1);
            Assert.Equal(BitConverter.SingleToInt32Bits(sample), BitConverter.SingleToInt32Bits(left));
            Assert.Equal(0f, right);
        }
    }

    [Fact]
    public void StagesRunAfterTheImageAndBeforeTheDynamicsInTheDocumentedOrder()
    {
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -2);
        var compressor = new CompressorSettings(true, thresholdDb: -20, ratio: 4, attackMs: 1);
        var limiter = new LimiterSettings(true, ceilingDb: -6);
        var image = new StereoImageSettings(swapChannels: true, crossfeedLevel: .4, crossfeedDelayMicroseconds: 200);
        var width = new StereoWidthSettings(width: 1.7, invertLeftPolarity: true, normalize: false);
        var bass = new StereoBassMonoSettings(true, 150);
        float[] input = Signal(seed: 41);
        const float level = .8f;

        var effects = new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, image, width, bass));
        float[] actual = ProcessFrames(effects, input, level);

        // Mesma composição montada à mão: equalizador, imagem, largura, graves mono, compressor,
        // nível e limitador, nessa ordem.
        var eq = new ParametricEqualizer(Rate, 2, equalizer);
        var stereo = new StereoImageProcessor(Rate, image);
        var widthProcessor = new StereoWidthProcessor(width);
        var bassFilter = new StereoBassMonoFilter(Rate, bass);
        var dynamics = new PeakCompressor(Rate, compressor);
        var peak = new PeakLimiter(Rate, limiter);
        float[] expected = (float[])input.Clone();
        for (int offset = 0; offset < expected.Length; offset += 2)
        {
            float left = PreviewDsp.IsValidSample(expected[offset]) ? expected[offset] : 0;
            float right = PreviewDsp.IsValidSample(expected[offset + 1]) ? expected[offset + 1] : 0;
            left = eq.Process(left, 0);
            right = eq.Process(right, 1);
            stereo.ProcessFrame(ref left, ref right);
            widthProcessor.ProcessFrame(ref left, ref right);
            bassFilter.ProcessFrame(ref left, ref right);
            dynamics.ProcessFrame(ref left, ref right);
            left *= level;
            right *= level;
            peak.ProcessFrame(ref left, ref right);
            expected[offset] = left;
            expected[offset + 1] = right;
        }

        AssertBitEqual(expected, actual);
    }

    [Fact]
    public void WidthRunsBeforeBassMonoSoThePolarityIsCorrectedFirst()
    {
        // Graves em antifase (só no lateral) com a polaridade da direita invertida: corrigida
        // antes do filtro, a onda fica toda no central e passa intacta. Se os graves mono viessem
        // antes, o filtro cortaria o lateral e a inversão depois deixaria a saída perto de zero.
        var effects = new PreviewEffects(Rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, StereoWidth: new StereoWidthSettings(invertRightPolarity: true),
            StereoBassMono: new StereoBassMonoSettings(true, 200)));

        int frames = Rate / 10;
        double sumSquares = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            float tone = (float)(.5 * Math.Sin(2 * Math.PI * 50 * frame / Rate));
            float left = tone;
            float right = -tone;
            effects.Process(ref left, ref right, stereo: true, level: 1);
            // Polaridade corrigida e central puro: os dois lados saem iguais à entrada esquerda.
            Assert.Equal(tone, left, 1e-6f);
            Assert.Equal(tone, right, 1e-6f);
            sumSquares += left * (double)left;
        }
        Assert.InRange(Math.Sqrt(sumSquares / frames), .35, .36);
    }

    [Fact]
    public void LimiterSeesTheNarrowedSignalInsteadOfTheOriginalChannels()
    {
        // Largura 0 é a média dos canais: antifase vira silêncio antes do limitador, que então
        // não tem nada a limitar.
        var effects = new PreviewEffects(Rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            new LimiterSettings(true, ceilingDb: -6), StereoWidth: new StereoWidthSettings(width: 0)));

        for (int frame = 0; frame < 256; frame++)
        {
            float left = .8f;
            float right = -.8f;
            effects.Process(ref left, ref right, stereo: true, level: 1);
            Assert.Equal(0f, left);
            Assert.Equal(0f, right);
        }
        Assert.Equal(0L, effects.LimiterFrames);
    }

    [Fact]
    public void LimiterHoldsTheCeilingWhenTheWidthWithoutNormalizationRaisesThePeak()
    {
        // Largura 2 sem normalização dobra o lateral: um sinal só na esquerda sai com 1,5× o pico
        // dela na esquerda. O limitador vem depois e mantém o teto de −6 dB.
        var effects = new PreviewEffects(Rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            new LimiterSettings(true, ceilingDb: -6), StereoWidth: new StereoWidthSettings(width: 2, normalize: false)));
        float ceiling = (float)Math.Pow(10, -6 / 20.0);

        for (int frame = 0; frame < 2048; frame++)
        {
            float left = .6f;
            float right = 0;
            effects.Process(ref left, ref right, stereo: true, level: 1);
            Assert.True(Math.Abs(left) <= ceiling + 1e-6f, $"Quadro {frame}: esquerda {left:R} acima do teto.");
            Assert.True(Math.Abs(right) <= ceiling + 1e-6f, $"Quadro {frame}: direita {right:R} acima do teto.");
        }
        Assert.True(effects.LimiterFrames > 0);
    }

    [Fact]
    public void LiveChainAppliesTheStagesFromTheFirstPacketAndOnlyInStereo()
    {
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, StereoWidth: new StereoWidthSettings(invertLeftPolarity: true));

        var stereo = new LivePlaybackEffects(Rate, 2);
        stereo.Publish(null, settings, bypass: false);
        float[] packet = [.5f, -.25f, .125f, .75f];
        stereo.Process(packet);
        Assert.Equal(new[] { -.5f, -.25f, -.125f, .75f }, packet);

        var mono = new LivePlaybackEffects(Rate, 1);
        mono.Publish(null, settings with { StereoBassMono = new StereoBassMonoSettings(true) }, bypass: false);
        float[] monoPacket = [.5f, -.25f, .125f, .75f];
        mono.Process(monoPacket);
        Assert.Equal(new[] { .5f, -.25f, .125f, .75f }, monoPacket);
    }

    [Fact]
    public void LiveChainKeepsTheGraphicEqualizerTogetherWithTheStages()
    {
        // O EQ gráfico só conflita com o EQ paramétrico; largura e graves mono convivem com ele.
        var effects = new LivePlaybackEffects(Rate, 2);
        var graphic = new GraphicEqualizerSettings(true, new double[10], -6, GraphicEqualizerMode.Basic);
        effects.Publish(graphic, new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off,
            StereoWidth: new StereoWidthSettings(width: 0)), bypass: false);

        float[] packet = new float[2 * 512];
        for (int offset = 0; offset < packet.Length; offset += 2)
        {
            packet[offset] = .5f;
            packet[offset + 1] = 0;
        }
        effects.Process(packet);

        // Largura 0 divide o sinal da esquerda entre os dois lados, depois do pré-ganho de −6 dB.
        Assert.InRange(packet[^2], .1252f, .1254f);
        Assert.Equal(packet[^2], packet[^1]);
    }

    private static (StereoWidthSettings? Width, StereoBassMonoSettings? Bass) Stage(string name) => name switch
    {
        "narrow" => (new StereoWidthSettings(width: .4), null),
        "wide" => (new StereoWidthSettings(width: 1.8), null),
        "wideRaw" => (new StereoWidthSettings(width: 2, normalize: false), null),
        "invertLeft" => (new StereoWidthSettings(invertLeftPolarity: true), null),
        "invertBoth" => (new StereoWidthSettings(width: 1.3, invertLeftPolarity: true, invertRightPolarity: true), null),
        "bass80" => (null, new StereoBassMonoSettings(true, 80)),
        "bass250" => (null, new StereoBassMonoSettings(true, 250)),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    private static void ProcessBlock(int rate, string name, float[] audio)
    {
        var (width, bass) = Stage(name);
        if (width is not null) new StereoWidthProcessor(width).Process(audio);
        if (bass is not null) new StereoBassMonoFilter(rate, bass).Process(audio);
    }

    // Sinal estéreo determinístico com alguns valores inválidos espalhados.
    private static float[] Signal(int seed)
    {
        var random = new Random(seed);
        float[] audio = new float[Frames * 2];
        for (int index = 0; index < audio.Length; index++)
            audio[index] = (float)(random.NextDouble() * 1.8 - .9);
        audio[12] = float.NaN;
        audio[103] = float.PositiveInfinity;
        audio[1002] = float.NegativeInfinity;
        audio[2003] = 2e12f;
        return audio;
    }

    private static int InvalidCount(float[] audio) => audio.Count(sample => !PreviewDsp.IsValidSample(sample));

    private static float[] ProcessFrames(PreviewEffects effects, float[] input, float level = 1)
    {
        float[] output = (float[])input.Clone();
        for (int offset = 0; offset < output.Length; offset += 2)
            effects.Process(ref output[offset], ref output[offset + 1], stereo: true, level: level);
        return output;
    }

    private static void AssertBitEqual(float[] expected, float[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++)
            Assert.True(BitConverter.SingleToInt32Bits(expected[index]) == BitConverter.SingleToInt32Bits(actual[index]),
                $"Amostra {index}: esperado {expected[index]:R}, obtido {actual[index]:R}.");
    }
}
