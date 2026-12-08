using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Normalização de loudness de reprodução (EFX-I8: ganho-alvo pelo integrado da BS.1770-4, com
// velocidade de ajuste, limites de ganho e teto) com PCM sintético, sem dispositivo, rota ou
// arquivo. Os valores com folga apertada foram conferidos antes por emulação em Python (não é teste
// do projeto); as igualdades exatas comparam com um `LoudnessMeter` independente sobre a mesma entrada.
public sealed class LoudnessNormalizerTests
{
    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormatsAndSettingsValidateTheirRanges()
    {
        var settings = new LoudnessNormalizerSettings(true);
        Assert.Throws<ArgumentNullException>(() => new LoudnessNormalizer(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new LoudnessNormalizer(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new LoudnessNormalizer(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new LoudnessNormalizer(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new LoudnessNormalizer(48000, 3, settings));

        var stereo = new LoudnessNormalizer(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
        Assert.Equal(0d, stereo.GainDb);
        Assert.Equal(0d, stereo.TargetGainDb);
        Assert.Null(stereo.InputIntegratedLufs);
        Assert.Equal(0, stereo.InputGatedBlocks);
        Assert.Equal(0, stereo.LimitedFrames);
        Assert.Equal((float)Math.Pow(10, -1d / 20), stereo.Ceiling);

        // Padrões: desligada, alvo −16 LUFS, +12/−12 dB, 3 dB/s, teto −1 dBFS e release 80 ms.
        var off = LoudnessNormalizerSettings.Off;
        Assert.False(off.Enabled);
        Assert.Equal(-16d, off.TargetLufs);
        Assert.Equal(12d, off.MaxBoostDb);
        Assert.Equal(12d, off.MaxCutDb);
        Assert.Equal(3d, off.AdjustDbPerSecond);
        Assert.Equal(-1d, off.CeilingDb);
        Assert.Equal(80d, off.ReleaseMs);

        // Extremos aceitos e valores logo fora das faixas.
        _ = new LoudnessNormalizerSettings(true, -30, 0, 0, .5, -24, 1);
        _ = new LoudnessNormalizerSettings(true, -6, 24, 24, 20, 0, 500);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, targetLufs: -30.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, targetLufs: -5.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(false, targetLufs: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, maxBoostDb: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, maxBoostDb: 24.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, maxCutDb: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, maxCutDb: 24.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, adjustDbPerSecond: .49));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, adjustDbPerSecond: 20.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, ceilingDb: -24.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, ceilingDb: .01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, releaseMs: .99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessNormalizerSettings(true, releaseMs: double.PositiveInfinity));
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void DisabledNormalizerPassesValidSamplesUnchangedAndSanitizesInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { LoudnessNormalizerSettings.Off, new LoudnessNormalizerSettings(false, -6, 24, 24, 20, -24, 1) })
        {
            var normalizer = new LoudnessNormalizer(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            normalizer.Process(pcm);
            normalizer.Reset();

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
            Assert.Equal(0d, normalizer.GainDb);
            Assert.Null(normalizer.InputIntegratedLufs);
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void SteadySineIsBroughtToTheTargetAfterTheFirstAdjustment(int rate)
    {
        // Seno estéreo de 997 Hz a −26 dBFS (≈ −26 LUFS) com alvo −16: ganho-alvo ≈ +10 dB.
        int subBlock = rate / 10;
        var input = Sine(rate, 2, (997, -26, 10));
        var pcm = input.ToArray();
        var normalizer = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        normalizer.Process(pcm);

        // O alvo vem do integrado da entrada (malha aberta), igual ao de um medidor independente.
        var reference = new LoudnessMeter(rate, 2);
        reference.Process(input);
        Assert.Equal(reference.IntegratedLufs, normalizer.InputIntegratedLufs);
        Assert.Equal(Math.Clamp(-16 - reference.IntegratedLufs!.Value, -12, 12), normalizer.TargetGainDb);
        Assert.Equal(10, normalizer.TargetGainDb, .01);
        Assert.Equal(normalizer.TargetGainDb, normalizer.GainDb, 1e-9);
        Assert.Equal(0, normalizer.LimitedFrames);

        // Até o quadro anterior ao 30º bloco acima do portão (33 sub-blocos, ~3,3 s) o ganho é
        // 0 dB e as amostras saem bit a bit intactas; no quadro seguinte o ajuste começa.
        int untouched = 2 * (33 * subBlock - 1);
        for (int index = 0; index < untouched; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(input[index]), BitConverter.SingleToInt32Bits(pcm[index]));
        Assert.NotEqual(input[untouched], pcm[untouched]);

        // Nos últimos 3 s o ganho já é constante e a saída lê o alvo.
        var output = new LoudnessMeter(rate, 2);
        output.Process(pcm);
        Assert.Equal(-16, output.ShortTermLufs!.Value, .01);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void GainMovesAtTheConfiguredSpeedAndStopsExactlyOnTheTarget(int rate)
    {
        // Mesmo seno: o primeiro ajuste acontece no último quadro do 33º sub-bloco; depois o ganho
        // sobe 3/taxa dB por quadro. Aos 4,3 s andou (4,3·taxa − 33·sub-bloco + 1) quadros.
        int subBlock = rate / 10;
        int frames = (int)Math.Round(4.3 * rate);
        var pcm = Sine(rate, 2, (997, -26, 4.3));
        var normalizer = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        normalizer.Process(pcm);

        Assert.Equal((frames - 33 * subBlock + 1) * 3d / rate, normalizer.GainDb, 1e-9);
        Assert.True(normalizer.TargetGainDb > 9.9);

        // Ganho máximo: seno a −50 dBFS pediria +34 dB, limitado a +12 exatos.
        var quiet = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        quiet.Process(Sine(rate, 2, (997, -50, 10)));
        Assert.Equal(12d, quiet.TargetGainDb);
        Assert.Equal(12d, quiet.GainDb);
        Assert.Equal(0, quiet.LimitedFrames);

        // Corte máximo: seno a 0 dBFS nos dois canais (≈ 0 LUFS) pediria −16 dB; com o padrão
        // fica em −12 exatos e com corte de 24 dB chega a ≈ −16.
        var loud = Sine(rate, 2, (997, 0, 10));
        var cut12 = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        cut12.Process(loud.ToArray());
        Assert.Equal(-12d, cut12.TargetGainDb);
        Assert.Equal(-12d, cut12.GainDb);
        var cut24 = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true, maxCutDb: 24));
        cut24.Process(loud.ToArray());
        Assert.Equal(-16, cut24.GainDb, .01);
        Assert.Equal(cut24.TargetGainDb, cut24.GainDb);
    }

    [Fact]
    public void SilenceAfterTheSignalKeepsTheGainAndComesOutAsExactSilence()
    {
        // 8 s de seno a −26 dBFS e 5 s de silêncio: só os blocos de transição mexem no integrado
        // (≈ +0,08 dB no alvo); depois o ganho fica parado e o silêncio sai como zero exato.
        const int rate = 48000;
        var signal = Sine(rate, 2, (997, -26, 8));
        var normalizer = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        // Processa uma cópia: o medidor de referência no fim precisa da entrada original.
        normalizer.Process(signal.ToArray());
        double before = normalizer.GainDb;
        Assert.Equal(10, before, .01);

        var firstSecond = new float[2 * rate];
        normalizer.Process(firstSecond);
        double settled = normalizer.GainDb;
        Assert.Equal(before, settled, .1);

        var rest = new float[2 * rate * 4];
        normalizer.Process(rest);
        Assert.Equal(settled, normalizer.GainDb);
        Assert.All(firstSecond, sample => Assert.Equal(0f, sample));
        Assert.All(rest, sample => Assert.Equal(0f, sample));

        var reference = new LoudnessMeter(rate, 2);
        reference.Process(signal);
        reference.Process(new float[2 * rate * 5]);
        Assert.Equal(Math.Clamp(-16 - reference.IntegratedLufs!.Value, -12, 12), normalizer.TargetGainDb);
    }

    [Fact]
    public void RelativeGateKeepsAQuietPassageFromPullingTheGainUp()
    {
        // 10 s a −20 dBFS e 10 s a −45: sem portão a média cairia para perto de −23 LUFS e o alvo
        // subiria ~3 dB; com o portão relativo (−10 LU) a parte baixa sai do integrado e o alvo
        // fica a menos de 0,1 dB do valor de antes (só os blocos de transição entram).
        const int rate = 48000;
        var normalizer = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        normalizer.Process(Sine(rate, 2, (997, -20, 10)));
        double loud = normalizer.TargetGainDb;
        Assert.Equal(4, loud, .01);
        Assert.Equal(loud, normalizer.GainDb);

        normalizer.Process(Sine(rate, 2, (997, -45, 10)));
        Assert.Equal(loud, normalizer.TargetGainDb, .1);
        Assert.Equal(normalizer.TargetGainDb, normalizer.GainDb);
    }

    [Fact]
    public void BoostedBurstStaysWithinTheCeiling()
    {
        // 10 s a −30 dBFS levam o ganho a +12 dB; um trecho a −3 dBFS chegaria a +9 dBFS e o teto
        // de −1 dBFS segura toda amostra; o ganho então começa a descer.
        const int rate = 48000;
        var normalizer = new LoudnessNormalizer(rate, 2, new LoudnessNormalizerSettings(true));
        normalizer.Process(Sine(rate, 2, (997, -30, 10)));
        Assert.Equal(12d, normalizer.GainDb);
        Assert.Equal(0, normalizer.LimitedFrames);

        var burst = Sine(rate, 2, (997, -3, .5));
        normalizer.Process(burst);

        Assert.True(normalizer.LimitedFrames > 0);
        Assert.True(normalizer.GainDb < 12);
        foreach (float sample in burst)
        {
            Assert.True(float.IsFinite(sample));
            Assert.True(MathF.Abs(sample) <= normalizer.Ceiling, $"amostra {sample} acima do teto {normalizer.Ceiling}");
        }
    }

    [Fact]
    public void ActiveNormalizerSanitizesInvalidSamplesAsSilence()
    {
        // NaN, infinito e valores fora de ±1e12 viram silêncio antes do medidor e do teto.
        var normalizer = new LoudnessNormalizer(48000, 2, new LoudnessNormalizerSettings(true));
        float[] pcm = [float.NaN, .5f, float.PositiveInfinity, -.25f, float.NegativeInfinity, 2e12f, -0f, .125f];

        normalizer.Process(pcm);

        Assert.Equal(new[] { 0f, .5f, 0f, -.25f, 0f, 0f, -0f, .125f }, pcm);
        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[6]));
        Assert.Equal(0, normalizer.LimitedFrames);
        Assert.Equal(0d, normalizer.GainDb);
    }

    [Fact]
    public void MonoMatchesTheLeftChannelOfStereoWithASilentRight()
    {
        // Ruído ±0,3 por 6 s (≈ −12 LUFS) com alvo −10: o ganho sobe ≈ 2 dB nos últimos ~2,7 s.
        var random = new Random(31);
        var mono = new float[44100 * 6];
        for (int index = 0; index < mono.Length; index++) mono[index] = (float)(random.NextDouble() * .6 - .3);
        var stereo = new float[2 * mono.Length];
        for (int frame = 0; frame < mono.Length; frame++) stereo[2 * frame] = mono[frame];

        var settings = new LoudnessNormalizerSettings(true, -10, 12, 12, 20, -3, 35);
        var single = new LoudnessNormalizer(44100, 1, settings);
        var pair = new LoudnessNormalizer(44100, 2, settings);
        single.Process(mono);
        pair.Process(stereo);

        Assert.NotEqual(0d, single.GainDb);
        Assert.Equal(single.GainDb, pair.GainDb);
        Assert.Equal(single.LimitedFrames, pair.LimitedFrames);
        for (int frame = 0; frame < mono.Length; frame++)
        {
            Assert.Equal(mono[frame], stereo[2 * frame]);
            Assert.Equal(0f, stereo[2 * frame + 1]);
        }
    }

    [Fact]
    public void NormalizerContinuesAcrossBlocksResetsAndDoesNotAllocate()
    {
        var settings = new LoudnessNormalizerSettings(true, -8, 12, 12, 20, -2, 50);
        var random = new Random(37);
        // Ruído ±0,9 por 6 s (≈ +0,5 LUFS): o teto de −2 dBFS atua desde o início e o ganho desce
        // até o corte de ≈ −8,5 dB.
        var input = new float[2 * 44100 * 6];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.8 - .9);

        var whole = input.ToArray();
        var reference = new LoudnessNormalizer(44100, 2, settings);
        reference.Process(whole);
        Assert.NotEqual(0d, reference.GainDb);
        Assert.True(reference.LimitedFrames > 0);

        // Blocos de tamanhos variados, incluindo vazio, cobrem os mesmos quadros.
        var chunked = input.ToArray();
        var normalizer = new LoudnessNormalizer(44100, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7, 256, 257];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            normalizer.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);
        Assert.Equal(reference.GainDb, normalizer.GainDb);
        Assert.Equal(reference.TargetGainDb, normalizer.TargetGainDb);
        Assert.Equal(reference.LimitedFrames, normalizer.LimitedFrames);

        // Depois do Reset, a normalização se comporta como uma recém-criada.
        normalizer.Reset();
        Assert.Equal(0d, normalizer.GainDb);
        Assert.Equal(0d, normalizer.TargetGainDb);
        Assert.Null(normalizer.InputIntegratedLufs);
        Assert.Equal(0, normalizer.LimitedFrames);
        var again = input.ToArray();
        normalizer.Process(again);
        Assert.Equal(whole, again);
        Assert.Equal(reference.GainDb, normalizer.GainDb);

        // Nem o Process, nem o Reset, nem as leituras alocam.
        var block = input.AsSpan(0, 2 * 4096).ToArray();
        normalizer.Process(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        normalizer.Process(block);
        double gain = normalizer.GainDb;
        double? integrated = normalizer.InputIntegratedLufs;
        normalizer.Reset();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(double.IsFinite(gain));
        Assert.True(integrated.HasValue);
    }

    // Senos (o mesmo valor em todos os canais) em sequência; cada parte começa na fase zero, como
    // na emulação.
    private static float[] Sine(int rate, int channels, params (double Hz, double Db, double Seconds)[] parts)
    {
        int total = 0;
        foreach (var part in parts) total += (int)Math.Round(rate * part.Seconds);
        var pcm = new float[channels * total];
        int frame = 0;
        foreach (var part in parts)
        {
            double amplitude = Math.Pow(10, part.Db / 20);
            int frames = (int)Math.Round(rate * part.Seconds);
            for (int local = 0; local < frames; local++, frame++)
            {
                float sample = (float)(amplitude * Math.Sin(2 * Math.PI * part.Hz * local / rate));
                for (int channel = 0; channel < channels; channel++) pcm[channels * frame + channel] = sample;
            }
        }
        return pcm;
    }
}
