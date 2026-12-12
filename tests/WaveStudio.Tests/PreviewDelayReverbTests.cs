using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Delay e reverb na cadeia de efeitos avançados (EFX-I14), só com PCM sintético em memória, sem
// dispositivo, rota ou arquivo. As etapas são opcionais: sem elas, a cadeia é a mesma de antes.
public sealed class PreviewDelayReverbTests
{
    private const int Rate = 48000;
    private const int Frames = 6000;

    public static TheoryData<int, int, string> DelayCases()
    {
        var data = new TheoryData<int, int, string>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int channels in new[] { 1, 2 })
                foreach (string name in new[] { "plain", "damping", "feedback", "full" })
                    data.Add(rate, channels, name);
        foreach (int rate in new[] { 44100, 48000 })
            data.Add(rate, 2, "pingPong");
        return data;
    }

    public static TheoryData<int, int, string> ReverbCases()
    {
        var data = new TheoryData<int, int, string>();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int channels in new[] { 1, 2 })
                foreach (string name in new[] { "default", "noPreDelay", "damping", "full" })
                    data.Add(rate, channels, name);
        return data;
    }

    [Fact]
    public void AbsentOrInactiveDelayAndReverbKeepTheChainDisabled()
    {
        var plain = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off);
        Assert.Null(plain.Delay);
        Assert.Null(plain.Reverb);
        Assert.False(plain.HasDelay);
        Assert.False(plain.HasReverb);
        Assert.False(plain.Enabled);

        Assert.False((plain with { Delay = PlaybackDelaySettings.Off, Reverb = PlaybackReverbSettings.Off }).Enabled);
        // Ligado com mix zero continua neutro e não liga a etapa.
        var zeroMix = plain with { Delay = new PlaybackDelaySettings(true, mix: 0), Reverb = new PlaybackReverbSettings(true, mix: 0) };
        Assert.False(zeroMix.HasDelay);
        Assert.False(zeroMix.HasReverb);
        Assert.False(zeroMix.Enabled);
        // Desligado com mix positivo também não liga.
        Assert.False((plain with { Delay = new PlaybackDelaySettings(false, mix: 1) }).Enabled);

        var delay = plain with { Delay = new PlaybackDelaySettings(true) };
        Assert.True(delay.HasDelay);
        Assert.False(delay.HasReverb);
        Assert.True(delay.Enabled);

        var reverb = plain with { Reverb = new PlaybackReverbSettings(true) };
        Assert.True(reverb.HasReverb);
        Assert.False(reverb.HasDelay);
        Assert.True(reverb.Enabled);
    }

    [Theory]
    [MemberData(nameof(DelayCases))]
    public void ChainWithOnlyTheDelayMatchesTheProcessorAlone(int rate, int channels, string name)
    {
        float[] input = Signal(channels, seed: 13);
        float[] expected = (float[])input.Clone();
        new PlaybackDelay(rate, channels, Delay(name)).Process(expected);

        var effects = new PreviewEffects(rate, channels, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Delay: Delay(name)));
        float[] actual = ProcessFrames(effects, input, channels);

        AssertBitEqual(expected, actual);
        // Amostras inválidas da entrada viram silêncio e são contadas pela cadeia, como antes.
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
    }

    [Theory]
    [MemberData(nameof(ReverbCases))]
    public void ChainWithOnlyTheReverbMatchesTheProcessorAlone(int rate, int channels, string name)
    {
        float[] input = Signal(channels, seed: 29);
        float[] expected = (float[])input.Clone();
        new PlaybackReverb(rate, channels, Reverb(name)).Process(expected);

        var effects = new PreviewEffects(rate, channels, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Reverb: Reverb(name)));
        float[] actual = ProcessFrames(effects, input, channels);

        AssertBitEqual(expected, actual);
        Assert.Equal((long)InvalidCount(input), effects.SanitizedSamples);
    }

    [Fact]
    public void DelayThenReverbMatchesTheTwoProcessorsInSeries()
    {
        float[] input = Signal(2, seed: 41);
        PlaybackDelaySettings delay = Delay("full");
        PlaybackReverbSettings reverb = Reverb("full");
        float[] expected = (float[])input.Clone();
        new PlaybackDelay(Rate, 2, delay).Process(expected);
        new PlaybackReverb(Rate, 2, reverb).Process(expected);

        float[] actual = ProcessFrames(new PreviewEffects(Rate, 2, new(ParametricEqualizerSettings.Off,
            CompressorSettings.Off, LimiterSettings.Off, Delay: delay, Reverb: reverb)), input, 2);

        AssertBitEqual(expected, actual);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void InactiveDelayAndReverbLeaveTheExistingChainBitForBitUnchanged(int channels)
    {
        float[] input = Signal(channels, seed: 7);
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -3);
        var compressor = new CompressorSettings(true, thresholdDb: -18, ratio: 3, attackMs: 2);
        var limiter = new LimiterSettings(true, ceilingDb: -3);
        var image = new StereoImageSettings(crossfeedLevel: .3);

        float[] before = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter, image)), input, channels);
        float[] off = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter, image,
            Delay: PlaybackDelaySettings.Off, Reverb: PlaybackReverbSettings.Off)), input, channels);
        float[] zeroMix = ProcessFrames(new PreviewEffects(Rate, channels, new(equalizer, compressor, limiter, image,
            Delay: new PlaybackDelaySettings(true, feedback: .9, mix: 0), Reverb: new PlaybackReverbSettings(true, mix: 0))),
            input, channels);

        AssertBitEqual(before, off);
        AssertBitEqual(before, zeroMix);
    }

    [Fact]
    public void MonoStreamTurnsPingPongIntoThePlainDelay()
    {
        // O PlaybackDelay recusa ping-pong com um canal; a cadeia troca pelo delay comum em vez de falhar.
        var pingPong = new PlaybackDelaySettings(true, delayMs: 5, feedback: .5, mix: .5, dampingHz: 3000, pingPong: true);
        var plain = new PlaybackDelaySettings(true, delayMs: 5, feedback: .5, mix: .5, dampingHz: 3000);
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(Rate, 1, pingPong));

        float[] input = Signal(1, seed: 17);
        float[] expected = (float[])input.Clone();
        new PlaybackDelay(Rate, 1, plain).Process(expected);

        var effects = new PreviewEffects(Rate, 1, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Delay: pingPong));
        float[] actual = ProcessFrames(effects, input, 1);

        AssertBitEqual(expected, actual);
    }

    [Fact]
    public void DelayAndReverbRunAfterTheEqualizerAndBeforeTheStereoStagesAndTheDynamics()
    {
        var equalizer = new ParametricEqualizerSettings(true, [new(ParametricFilterType.Peak, 1000, 6)], preampDb: -2);
        var compressor = new CompressorSettings(true, thresholdDb: -20, ratio: 4, attackMs: 1);
        var limiter = new LimiterSettings(true, ceilingDb: -6);
        var image = new StereoImageSettings(crossfeedLevel: .5, crossfeedDelayMicroseconds: 200);
        var width = new StereoWidthSettings(width: 1.5, normalize: false);
        var bassMono = new StereoBassMonoSettings(true, crossoverHz: 150);
        PlaybackDelaySettings delay = Delay("pingPong");
        PlaybackReverbSettings reverb = Reverb("full");
        float[] input = Signal(2, seed: 53);

        var effects = new PreviewEffects(Rate, 2, new(equalizer, compressor, limiter, image, width, bassMono, delay, reverb));
        float[] actual = new float[input.Length];
        for (int offset = 0; offset < input.Length; offset += 2)
        {
            float left = input[offset];
            float right = input[offset + 1];
            effects.Process(ref left, ref right, stereo: true, level: .8f);
            actual[offset] = left;
            actual[offset + 1] = right;
        }

        // Mesma composição montada à mão: equalizador, delay, reverb, imagem, largura, graves mono,
        // compressor, nível e limitador, nessa ordem.
        var eq = new ParametricEqualizer(Rate, 2, equalizer);
        var echo = new PlaybackDelay(Rate, 2, delay);
        var room = new PlaybackReverb(Rate, 2, reverb);
        var stereo = new StereoImageProcessor(Rate, image);
        var wide = new StereoWidthProcessor(width);
        var bass = new StereoBassMonoFilter(Rate, bassMono);
        var squash = new PeakCompressor(Rate, compressor);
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
            echo.Process(frame);
            room.Process(frame);
            left = frame[0];
            right = frame[1];
            stereo.ProcessFrame(ref left, ref right);
            wide.ProcessFrame(ref left, ref right);
            bass.ProcessFrame(ref left, ref right);
            squash.ProcessFrame(ref left, ref right);
            left *= .8f;
            right *= .8f;
            peak.ProcessFrame(ref left, ref right);
            expected[offset] = left;
            expected[offset + 1] = right;
        }

        AssertBitEqual(expected, actual);
    }

    [Fact]
    public void LimiterHoldsTheCeilingOverTheDelayRepetitions()
    {
        // Só repetições (mix 1) com realimentação 0,9 sobre um contínuo de 0,5: a soma cresce até
        // perto de 5. O limitador vem depois e mantém o teto de −6 dB.
        var limiter = new LimiterSettings(true, ceilingDb: -6);
        var effects = new PreviewEffects(Rate, 1, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            limiter, Delay: new PlaybackDelaySettings(true, delayMs: 1, feedback: .9, mix: 1)));
        float ceiling = (float)PreviewDsp.ToAmplitude(-6);

        float last = 0;
        for (int frame = 0; frame < Rate / 2; frame++)
        {
            float left = .5f;
            float right = 0;
            effects.Process(ref left, ref right, stereo: false, level: 1);
            Assert.True(MathF.Abs(left) <= ceiling * 1.000001f, $"Quadro {frame}: {left:R} acima do teto.");
            Assert.Equal(0f, right);
            last = left;
        }
        Assert.True(effects.LimiterFrames > 0);
        Assert.InRange(last, ceiling * .99f, ceiling * 1.000001f);
    }

    [Fact]
    public void MonoSumAfterThePingPongCentersTheRepetitions()
    {
        // O ping-pong alterna as repetições entre os lados; a imagem estéreo vem depois e, com
        // "somar em mono", as entrega iguais nos dois canais.
        var effects = new PreviewEffects(Rate, 2, new(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, new StereoImageSettings(mono: true),
            Delay: new PlaybackDelaySettings(true, delayMs: 1, feedback: .5, mix: 1, pingPong: true)));

        bool sawRepetition = false;
        for (int frame = 0; frame < 1000; frame++)
        {
            float left = frame == 0 ? 1f : 0;
            float right = 0;
            effects.Process(ref left, ref right, stereo: true, level: 1);
            Assert.Equal(BitConverter.SingleToInt32Bits(left), BitConverter.SingleToInt32Bits(right));
            sawRepetition |= left != 0;
        }
        Assert.True(sawRepetition);
    }

    [Fact]
    public void LiveChainAppliesTheDelayFromTheFirstPacketInMonoAndStereo()
    {
        // 1 ms a 48 kHz = 48 quadros; mix 1 sem realimentação devolve só a repetição.
        var settings = new PreviewEffectsSettings(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            LimiterSettings.Off, Delay: new PlaybackDelaySettings(true, delayMs: 1, feedback: 0, mix: 1));

        foreach (int channels in new[] { 1, 2 })
        {
            var live = new LivePlaybackEffects(Rate, channels);
            live.Publish(null, settings, bypass: false);
            float[] packet = new float[100 * channels];
            for (int channel = 0; channel < channels; channel++) packet[channel] = .5f;
            live.Process(packet);

            for (int index = 0; index < packet.Length; index++)
            {
                bool repetition = index / channels == 48;
                Assert.Equal(repetition ? .5f : 0f, packet[index]);
            }
        }
    }

    [Fact]
    public void LiveChainKeepsTheGraphicEqualizerTogetherWithTheReverb()
    {
        // O EQ gráfico só conflita com o EQ paramétrico; o reverb convive com ele.
        var live = new LivePlaybackEffects(Rate, 2);
        var graphic = new GraphicEqualizerSettings(true, new double[10], -6, GraphicEqualizerMode.Basic);
        live.Publish(graphic, new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off,
            Reverb: new PlaybackReverbSettings(true)), bypass: false);

        float[] packet = new float[2 * 4096];
        packet[0] = .5f;
        packet[1] = .5f;
        live.Process(packet);

        // Depois do pré-atraso de 10 ms (480 quadros), o reverb do impulso aparece nos dois lados.
        Assert.Contains(packet.Skip(2 * 480), sample => sample != 0);
        Assert.All(packet, sample => Assert.InRange(sample, -1f, 1f));
    }

    private static PlaybackDelaySettings Delay(string name) => name switch
    {
        "plain" => new PlaybackDelaySettings(true, delayMs: 3, feedback: .35, mix: .3),
        "damping" => new PlaybackDelaySettings(true, delayMs: 7, feedback: .6, mix: .5, dampingHz: 2000),
        "feedback" => new PlaybackDelaySettings(true, delayMs: 1, feedback: .9, mix: .7),
        "full" => new PlaybackDelaySettings(true, delayMs: 11, feedback: .8, mix: 1, dampingHz: 800),
        "pingPong" => new PlaybackDelaySettings(true, delayMs: 4, feedback: .7, mix: .6, dampingHz: 5000, pingPong: true),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    private static PlaybackReverbSettings Reverb(string name) => name switch
    {
        "default" => new PlaybackReverbSettings(true),
        "noPreDelay" => new PlaybackReverbSettings(true, preDelayMs: 0, roomSize: .5, decaySeconds: .2, mix: .5),
        "damping" => new PlaybackReverbSettings(true, preDelayMs: 3, decaySeconds: 3, dampingHz: 1500, tailBalance: .8, mix: .4),
        "full" => new PlaybackReverbSettings(true, preDelayMs: 1, roomSize: 2, decaySeconds: 10, dampingHz: 600, tailBalance: 1, mix: 1),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    // Sinal determinístico com alguns valores inválidos espalhados.
    private static float[] Signal(int channels, int seed)
    {
        var random = new Random(seed);
        float[] audio = new float[Frames * channels];
        for (int index = 0; index < audio.Length; index++)
            audio[index] = (float)(random.NextDouble() * 1.8 - .9);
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
        for (int index = 0; index < expected.Length; index++)
            Assert.True(BitConverter.SingleToInt32Bits(expected[index]) == BitConverter.SingleToInt32Bits(actual[index]),
                $"Amostra {index}: esperado {expected[index]:R}, obtido {actual[index]:R}.");
    }
}
