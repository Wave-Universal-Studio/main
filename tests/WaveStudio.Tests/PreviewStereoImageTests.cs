using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Imagem estéreo na cadeia de efeitos avançados (F10-I7), só com PCM sintético em memória, sem
// dispositivo, rota ou arquivo. A etapa é opcional: sem ela, a cadeia é a mesma de antes.
public sealed class PreviewStereoImageTests
{
    private const int Rate = 48000;
    private const int Frames = 4096;

    public static TheoryData<int, string> ImageCases()
    {
        var data = new TheoryData<int, string>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (string name in new[] { "swap", "crossfeed", "crossfeedDelay", "mono", "swapCrossfeed" })
                data.Add(rate, name);
        return data;
    }

    [Fact]
    public void AbsentOrInactiveStereoImageKeepsTheChainDisabled()
    {
        var plain = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off);
        Assert.Null(plain.StereoImage);
        Assert.False(plain.HasStereoImage);
        Assert.False(plain.Enabled);

        Assert.False((plain with { StereoImage = StereoImageSettings.Off }).Enabled);
        // Só o atraso do caminho cruzado, sem nível de crossfeed, não liga a etapa.
        var delayOnly = plain with { StereoImage = new StereoImageSettings(crossfeedDelayMicroseconds: 300) };
        Assert.False(delayOnly.HasStereoImage);
        Assert.False(delayOnly.Enabled);

        var swap = plain with { StereoImage = new StereoImageSettings(swapChannels: true) };
        Assert.True(swap.HasStereoImage);
        Assert.True(swap.Enabled);
    }

    [Theory]
    [MemberData(nameof(ImageCases))]
    public void FrameByFrameProcessingMatchesBlockProcessingBitForBit(int rate, string name)
    {
        float[] input = Signal(seed: 11);
        float[] block = (float[])input.Clone();
        new StereoImageProcessor(rate, Image(name)).Process(block);

        float[] frames = (float[])input.Clone();
        var processor = new StereoImageProcessor(rate, Image(name));
        for (int offset = 0; offset < frames.Length; offset += 2)
            processor.ProcessFrame(ref frames[offset], ref frames[offset + 1]);

        AssertBitEqual(block, frames);
    }

    [Theory]
    [MemberData(nameof(ImageCases))]
    public void ChainWithOnlyTheImageMatchesTheProcessorAlone(int rate, string name)
    {
        float[] input = Signal(seed: 23);
        float[] expected = (float[])input.Clone();
        new StereoImageProcessor(rate, Image(name)).Process(expected);

        var effects = new PreviewEffects(rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Image(name)));
        float[] actual = ProcessFrames(effects, input);

        AssertBitEqual(expected, actual);
        // Amostras inválidas da entrada viram silêncio e são contadas pela cadeia, como antes.
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
    }

    [Fact]
    public void InactiveImageLeavesTheExistingChainBitForBitUnchanged()
    {
        float[] input = Signal(seed: 5);
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -3);
        var compressor = new CompressorSettings(true, thresholdDb: -18, ratio: 3, attackMs: 2);
        var limiter = new LimiterSettings(true, ceilingDb: -3);

        float[] before = ProcessFrames(new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter)), input);
        float[] off = ProcessFrames(new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, StereoImageSettings.Off)), input);
        float[] delayOnly = ProcessFrames(new PreviewEffects(Rate, 2,
            new(equalizer, compressor, limiter, new StereoImageSettings(crossfeedDelayMicroseconds: 500))), input);

        AssertBitEqual(before, off);
        AssertBitEqual(before, delayOnly);
    }

    [Fact]
    public void MonoStreamIgnoresTheStereoImage()
    {
        var effects = new PreviewEffects(Rate, 1, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, new StereoImageSettings(swapChannels: true, crossfeedLevel: 1, mono: true)));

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
    public void ImageRunsAfterTheEqualizerAndBeforeTheDynamics()
    {
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -2);
        var limiter = new LimiterSettings(true, ceilingDb: -6);
        var image = new StereoImageSettings(crossfeedLevel: .6, crossfeedDelayMicroseconds: 250);
        float[] input = Signal(seed: 37);

        var effects = new PreviewEffects(Rate, 2, new(equalizer, CompressorSettings.Off, limiter, image));
        float[] actual = ProcessFrames(effects, input);

        // Mesma composição montada à mão: equalizador, imagem e limitador, nessa ordem.
        var eq = new ParametricEqualizer(Rate, 2, equalizer);
        var stereo = new StereoImageProcessor(Rate, image);
        var peak = new PeakLimiter(Rate, limiter);
        float[] expected = (float[])input.Clone();
        for (int offset = 0; offset < expected.Length; offset += 2)
        {
            float left = PreviewDsp.IsValidSample(expected[offset]) ? expected[offset] : 0;
            float right = PreviewDsp.IsValidSample(expected[offset + 1]) ? expected[offset + 1] : 0;
            left = eq.Process(left, 0);
            right = eq.Process(right, 1);
            stereo.ProcessFrame(ref left, ref right);
            peak.ProcessFrame(ref left, ref right);
            expected[offset] = left;
            expected[offset + 1] = right;
        }

        AssertBitEqual(expected, actual);
    }

    [Fact]
    public void LimiterSeesTheMonoSumInsteadOfTheOriginalChannels()
    {
        // Canais em antifase somam zero no mono. Se a imagem viesse depois do limitador, ele
        // limitaria os ±0,8 da entrada; vindo antes, não há nada a limitar.
        var effects = new PreviewEffects(Rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            new LimiterSettings(true, ceilingDb: -6), new StereoImageSettings(mono: true)));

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
    public void LiveChainAppliesTheImageFromTheFirstPacketAndOnlyInStereo()
    {
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, new StereoImageSettings(swapChannels: true));

        var stereo = new LivePlaybackEffects(Rate, 2);
        stereo.Publish(null, settings, bypass: false);
        float[] packet = [.5f, -.25f, .125f, .75f];
        stereo.Process(packet);
        Assert.Equal(new[] { -.25f, .5f, .75f, .125f }, packet);

        var mono = new LivePlaybackEffects(Rate, 1);
        mono.Publish(null, settings, bypass: false);
        float[] monoPacket = [.5f, -.25f, .125f, .75f];
        mono.Process(monoPacket);
        Assert.Equal(new[] { .5f, -.25f, .125f, .75f }, monoPacket);
    }

    [Fact]
    public void LiveChainKeepsTheGraphicEqualizerTogetherWithTheImage()
    {
        // O EQ gráfico só conflita com o EQ paramétrico; a imagem estéreo convive com ele.
        var effects = new LivePlaybackEffects(Rate, 2);
        var graphic = new GraphicEqualizerSettings(true, new double[10], -6, GraphicEqualizerMode.Basic);
        effects.Publish(graphic, new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off,
            new StereoImageSettings(swapChannels: true)), bypass: false);

        float[] packet = new float[2 * 512];
        for (int offset = 0; offset < packet.Length; offset += 2)
        {
            packet[offset] = .5f;
            packet[offset + 1] = 0;
        }
        effects.Process(packet);

        // Depois da troca, o sinal da esquerda sai pela direita, com o pré-ganho de −6 dB.
        Assert.Equal(0f, packet[^2]);
        Assert.InRange(packet[^1], .2505f, .2507f);
    }

    private static StereoImageSettings Image(string name) => name switch
    {
        "swap" => new StereoImageSettings(swapChannels: true),
        "crossfeed" => new StereoImageSettings(crossfeedLevel: .5, crossfeedCutoffHz: 700),
        "crossfeedDelay" => new StereoImageSettings(crossfeedLevel: .4, crossfeedCutoffHz: 900, crossfeedDelayMicroseconds: 300),
        "mono" => new StereoImageSettings(mono: true),
        "swapCrossfeed" => new StereoImageSettings(swapChannels: true, crossfeedLevel: 1, crossfeedCutoffHz: 300),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    // Sinal estéreo determinístico com alguns valores inválidos espalhados.
    private static float[] Signal(int seed)
    {
        var random = new Random(seed);
        float[] audio = new float[Frames * 2];
        for (int index = 0; index < audio.Length; index++)
            audio[index] = (float)(random.NextDouble() * 1.8 - .9);
        audio[10] = float.NaN;
        audio[101] = float.PositiveInfinity;
        audio[1000] = float.NegativeInfinity;
        audio[2001] = 2e12f;
        return audio;
    }

    private static int InvalidCount(float[] audio) => audio.Count(sample => !PreviewDsp.IsValidSample(sample));

    private static float[] ProcessFrames(PreviewEffects effects, float[] input)
    {
        float[] output = (float[])input.Clone();
        for (int offset = 0; offset < output.Length; offset += 2)
            effects.Process(ref output[offset], ref output[offset + 1], stereo: true, level: 1);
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
