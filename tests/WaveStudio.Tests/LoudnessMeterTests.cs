using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Medidor de loudness BS.1770-4 / EBU R128 (EFX-I7: momentâneo, curto prazo e integrado com
// portões; EFX-I11: faixa de loudness, LRA, da EBU Tech 3342) com PCM sintético, sem dispositivo,
// rota ou arquivo. Os valores esperados com folga apertada foram conferidos antes por emulação em
// Python (não é teste do projeto); os casos 1 a 5 da EBU Tech 3341 usam a tolerância de ±0,1 LU e
// os casos 1 a 4 da EBU Tech 3342 a de ±1 LU, as das próprias normas.
public sealed class LoudnessMeterTests
{
    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormatsAndStartWithoutReadings()
    {
        Assert.Throws<NotSupportedException>(() => new LoudnessMeter(96000, 2));
        Assert.Throws<NotSupportedException>(() => new LoudnessMeter(0, 2));
        Assert.Throws<NotSupportedException>(() => new LoudnessMeter(48000, 0));
        Assert.Throws<NotSupportedException>(() => new LoudnessMeter(48000, 3));

        var meter = new LoudnessMeter(44100, 2);
        Assert.Throws<ArgumentException>(() => meter.Process(new float[3]));
        meter.Process(ReadOnlySpan<float>.Empty);
        Assert.Null(meter.MomentaryLufs);
        Assert.Null(meter.ShortTermLufs);
        Assert.Null(meter.IntegratedLufs);
        Assert.Equal(0, meter.Blocks);
        Assert.Equal(0, meter.GatedBlocks);
    }

    [Fact]
    public void KWeightingAt48kHzMatchesTheBs1770Table()
    {
        var shelf = LoudnessMeter.ShelfCoefficients(48000);
        Assert.Equal(1.53512485958697, shelf.B0, 1e-12);
        Assert.Equal(-2.69169618940638, shelf.B1, 1e-12);
        Assert.Equal(1.19839281085285, shelf.B2, 1e-12);
        Assert.Equal(-1.69065929318241, shelf.A1, 1e-12);
        Assert.Equal(.73248077421585, shelf.A2, 1e-12);

        var highPass = LoudnessMeter.HighPassCoefficients(48000);
        Assert.Equal(1d, highPass.B0);
        Assert.Equal(-2d, highPass.B1);
        Assert.Equal(1d, highPass.B2);
        Assert.Equal(-1.99004745483398, highPass.A1, 1e-12);
        Assert.Equal(.99007225036621, highPass.A2, 1e-12);

        // A 44,1 kHz as mesmas fórmulas dão a curva equivalente (valores da emulação).
        var shelf44 = LoudnessMeter.ShelfCoefficients(44100);
        Assert.Equal(1.5308412300503478, shelf44.B0, 1e-12);
        Assert.Equal(-1.6636551132560204, shelf44.A1, 1e-12);
        Assert.Equal(-1.989169673629796, LoudnessMeter.HighPassCoefficients(44100).A1, 1e-12);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void FullScale997HzSineReadsMinus3Lufs(int rate)
    {
        // BS.1770-4: seno de 997 Hz a 0 dBFS num canal indica −3,01 LKFS; nos dois canais, +3 dB.
        var mono = new LoudnessMeter(rate, 1);
        mono.Process(Sine(rate, 1, (997, 0, 10)));
        Assert.Equal(-3.01, mono.IntegratedLufs!.Value, .01);
        Assert.Equal(-3.01, mono.MomentaryLufs!.Value, .01);
        Assert.Equal(-3.01, mono.ShortTermLufs!.Value, .01);

        var stereo = new LoudnessMeter(rate, 2);
        stereo.Process(Sine(rate, 2, (997, 0, 10)));
        Assert.Equal(0, stereo.IntegratedLufs!.Value, .01);
        Assert.Equal(97, stereo.Blocks);
        Assert.Equal(97, stereo.GatedBlocks);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void EbuTech3341CasesOneToFiveReadWithinTolerance(int rate)
    {
        // Seno estéreo de 1 kHz; o pico em dBFS é a loudness esperada (casos 1 a 5 da Tech 3341).
        AssertIntegrated(rate, -23, (1000, -23, 20));
        AssertIntegrated(rate, -33, (1000, -33, 20));
        AssertIntegrated(rate, -23, (1000, -36, 10), (1000, -23, 60), (1000, -36, 10));
        AssertIntegrated(rate, -23, (1000, -72, 10), (1000, -36, 10), (1000, -23, 60), (1000, -36, 10), (1000, -72, 10));
        AssertIntegrated(rate, -23, (1000, -26, 20), (1000, -20, 20.1), (1000, -26, 20));

        static void AssertIntegrated(int rate, double expected, params (double Hz, double Db, double Seconds)[] parts)
        {
            var meter = new LoudnessMeter(rate, 2);
            meter.Process(Sine(rate, 2, parts));
            Assert.Equal(expected, meter.IntegratedLufs!.Value, .1);
        }
    }

    [Theory]
    [InlineData(44100, -23.023023945964326)]
    [InlineData(48000, -23.025781291718705)]
    public void RelativeGateDropsQuietPassagesFromTheIntegratedReading(int rate, double expected)
    {
        // 20 s a −23 e 60 s a −45: a média sem portão ficaria perto de −29 LUFS; o portão relativo
        // (média dos blocos menos 10 LU, ≈ −39) tira a parte a −45 e o integrado fica em −23.
        var meter = new LoudnessMeter(rate, 2);
        meter.Process(Sine(rate, 2, (1000, -23, 20), (1000, -45, 60)));

        Assert.Equal(expected, meter.IntegratedLufs!.Value, 1e-6);
        Assert.Equal(-45, meter.MomentaryLufs!.Value, .02);
        Assert.Equal(797, meter.Blocks);
        Assert.Equal(797, meter.GatedBlocks);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void MomentaryAndShortTermWindowsFollowAStepAndOnlyReadWhenFull(int rate)
    {
        int subBlock = rate / 10;
        var meter = new LoudnessMeter(rate, 2);

        // 399 ms não completam a janela momentânea; o quadro seguinte completa o quarto sub-bloco.
        var first = Sine(rate, 2, (1000, -23, 3));
        meter.Process(first.AsSpan(0, 2 * (4 * subBlock - 1)));
        Assert.Null(meter.MomentaryLufs);
        Assert.Equal(0, meter.Blocks);
        meter.Process(first.AsSpan(2 * (4 * subBlock - 1), 2));
        Assert.Equal(-23, meter.MomentaryLufs!.Value, .02);
        Assert.Equal(1, meter.Blocks);
        Assert.Null(meter.ShortTermLufs);

        // Os 3 s completam o curto prazo.
        meter.Process(first.AsSpan(2 * 4 * subBlock, 2 * 26 * subBlock - 2));
        Assert.Null(meter.ShortTermLufs);
        meter.Process(first.AsSpan(first.Length - 2));
        Assert.Equal(-23, meter.ShortTermLufs!.Value, .02);

        // Degrau para −33: depois de 400 ms o momentâneo já lê −33; o curto prazo mistura
        // 26 sub-blocos a −23 e 4 a −33.
        meter.Process(Sine(rate, 2, (1000, -33, .4)));
        double mixed = -.691 + 10 * Math.Log10((26 * Math.Pow(10, (-23 + .691) / 10) + 4 * Math.Pow(10, (-33 + .691) / 10)) / 30);
        Assert.Equal(-33, meter.MomentaryLufs!.Value, .02);
        Assert.Equal(mixed, meter.ShortTermLufs!.Value, .02);
    }

    [Theory]
    [InlineData(44100, 1, 9.999998000438968)]
    [InlineData(44100, 2, 5.0000001114334385)]
    [InlineData(44100, 3, 19.999999983794236)]
    [InlineData(44100, 4, 14.999999866694154)]
    [InlineData(48000, 1, 9.999998088593482)]
    [InlineData(48000, 2, 5.000000155761578)]
    [InlineData(48000, 3, 19.999999989513427)]
    [InlineData(48000, 4, 14.999996940475146)]
    public void LoudnessRangeMatchesEbuTech3342CasesOneToFour(int rate, int testCase, double emulated)
    {
        // Casos 1 a 4 da EBU Tech 3342 (seno estéreo de 1 kHz, 20 s por trecho): a norma pede
        // 10, 5, 20 e 15 LU com tolerância de ±1 LU; a emulação em Python do mesmo algoritmo dá os
        // valores com folga apertada. No caso 4 os trechos a −50 dBFS ficam abaixo do portão
        // relativo (20 LU abaixo da média dos valores de curto prazo), por isso a LRA é 15 e não 30.
        (double Hz, double Db, double Seconds)[] parts = testCase switch
        {
            1 => [(1000, -20, 20), (1000, -30, 20)],
            2 => [(1000, -20, 20), (1000, -15, 20)],
            3 => [(1000, -40, 20), (1000, -20, 20)],
            _ => [(1000, -50, 20), (1000, -35, 20), (1000, -20, 20), (1000, -35, 20), (1000, -50, 20)],
        };
        double nominal = testCase switch { 1 => 10, 2 => 5, 3 => 20, _ => 15 };

        var meter = new LoudnessMeter(rate, 2);
        meter.Process(Sine(rate, 2, parts));

        Assert.Equal(nominal, meter.LoudnessRangeLu!.Value, 1d);
        Assert.Equal(emulated, meter.LoudnessRangeLu!.Value, 1e-4);
        // Um valor de curto prazo a cada 100 ms a partir dos 3 s: 371 em 40 s, 971 em 100 s.
        Assert.Equal(testCase == 4 ? 971 : 371, meter.GatedShortTermValues);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void LoudnessRangeNeedsThreeSecondsAboveTheAbsoluteGateAndIsZeroForASteadyTone(int rate)
    {
        // Antes de completar 3 s não há valor de curto prazo; com exatamente 3 s há um, e a LRA é 0.
        var tone = Sine(rate, 2, (1000, -23, 3));
        var meter = new LoudnessMeter(rate, 2);
        meter.Process(tone.AsSpan(0, tone.Length - 2));
        Assert.Null(meter.LoudnessRangeLu);
        Assert.Equal(0, meter.GatedShortTermValues);
        meter.Process(tone.AsSpan(tone.Length - 2));
        Assert.Equal(0d, meter.LoudnessRangeLu!.Value);
        Assert.Equal(1, meter.GatedShortTermValues);

        // Tom estável de 10 s: 71 valores iguais, LRA exatamente 0.
        var steady = new LoudnessMeter(rate, 2);
        steady.Process(Sine(rate, 2, (1000, -23, 10)));
        Assert.Equal(0d, steady.LoudnessRangeLu!.Value);
        Assert.Equal(71, steady.GatedShortTermValues);

        // Abaixo do portão absoluto (−72 dBFS) e silêncio não entram na distribuição.
        var quiet = new LoudnessMeter(rate, 2);
        quiet.Process(Sine(rate, 2, (1000, -72, 5)));
        quiet.Process(new float[2 * rate * 4]);
        Assert.Null(quiet.LoudnessRangeLu);
        Assert.Equal(0, quiet.GatedShortTermValues);
    }

    [Fact]
    public void SilenceAndInvalidSamplesReadMinusInfinityAndNeverPassTheGate()
    {
        var silent = new LoudnessMeter(48000, 2);
        silent.Process(new float[2 * 48000 * 4]);
        Assert.Equal(double.NegativeInfinity, silent.MomentaryLufs!.Value);
        Assert.Equal(double.NegativeInfinity, silent.ShortTermLufs!.Value);
        Assert.Null(silent.IntegratedLufs);
        Assert.Equal(37, silent.Blocks);
        Assert.Equal(0, silent.GatedBlocks);

        // NaN, infinito e valores fora de ±1e12 contam como silêncio e a entrada não muda.
        var invalid = new float[2 * 48000];
        for (int index = 0; index < invalid.Length; index++)
            invalid[index] = (index % 3) switch { 0 => float.NaN, 1 => float.PositiveInfinity, _ => -2e12f };
        var copy = invalid.ToArray();
        var meter = new LoudnessMeter(48000, 2);
        meter.Process(invalid);
        Assert.Equal(copy, invalid);
        Assert.Equal(double.NegativeInfinity, meter.MomentaryLufs!.Value);
        Assert.Null(meter.IntegratedLufs);

        // Depois de um sinal forte, 2 s de silêncio levam os filtros a zero exato (estados abaixo de
        // 1e-30 são zerados a cada sub-bloco), então o momentâneo volta a −∞ sem resíduo subnormal.
        var settled = new LoudnessMeter(48000, 2);
        settled.Process(Sine(48000, 2, (60, 0, 1)));
        settled.Process(new float[2 * 48000 * 2]);
        Assert.Equal(double.NegativeInfinity, settled.MomentaryLufs!.Value);
        Assert.True(settled.IntegratedLufs!.Value > -10);

        // Um tom a −72 dBFS fica abaixo do portão absoluto de −70 LUFS.
        var quiet = new LoudnessMeter(44100, 2);
        quiet.Process(Sine(44100, 2, (1000, -72, 5)));
        Assert.Equal(-72, quiet.MomentaryLufs!.Value, .02);
        Assert.Null(quiet.IntegratedLufs);
        Assert.Equal(0, quiet.GatedBlocks);
    }

    [Fact]
    public void MonoMatchesTheLeftChannelOfStereoWithASilentRight()
    {
        var random = new Random(17);
        var mono = new float[44100 * 5];
        for (int index = 0; index < mono.Length; index++) mono[index] = (float)(random.NextDouble() * 1.2 - .6);
        var stereo = new float[2 * mono.Length];
        for (int frame = 0; frame < mono.Length; frame++) stereo[2 * frame] = mono[frame];

        var single = new LoudnessMeter(44100, 1);
        var pair = new LoudnessMeter(44100, 2);
        single.Process(mono);
        pair.Process(stereo);

        Assert.Equal(single.MomentaryLufs, pair.MomentaryLufs);
        Assert.Equal(single.ShortTermLufs, pair.ShortTermLufs);
        Assert.Equal(single.IntegratedLufs, pair.IntegratedLufs);
        Assert.Equal(single.GatedBlocks, pair.GatedBlocks);
        Assert.Equal(single.LoudnessRangeLu, pair.LoudnessRangeLu);
        Assert.Equal(single.GatedShortTermValues, pair.GatedShortTermValues);
    }

    [Fact]
    public void MeterContinuesAcrossBlocksResetsAndDoesNotAllocate()
    {
        var random = new Random(23);
        var input = new float[2 * 48000 * 4];
        for (int index = 0; index < input.Length; index++)
            input[index] = (float)((random.NextDouble() * 2 - 1) * (index < input.Length / 2 ? .5 : .02));

        var reference = new LoudnessMeter(48000, 2);
        reference.Process(input);

        // Blocos de tamanhos variados, incluindo vazio, cobrem os mesmos quadros.
        var meter = new LoudnessMeter(48000, 2);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7, 256, 257];
        int start = 0;
        for (int i = 0; start < input.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], input.Length - start);
            meter.Process(input.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(reference.MomentaryLufs, meter.MomentaryLufs);
        Assert.Equal(reference.ShortTermLufs, meter.ShortTermLufs);
        Assert.Equal(reference.IntegratedLufs, meter.IntegratedLufs);
        Assert.Equal(reference.Blocks, meter.Blocks);
        Assert.Equal(reference.GatedBlocks, meter.GatedBlocks);
        Assert.Equal(reference.LoudnessRangeLu, meter.LoudnessRangeLu);
        Assert.Equal(reference.GatedShortTermValues, meter.GatedShortTermValues);
        Assert.True(meter.GatedBlocks > 0);
        // 4 s de ruído forte e depois fraco: 11 valores de curto prazo e LRA positiva.
        Assert.Equal(11, meter.GatedShortTermValues);
        Assert.True(meter.LoudnessRangeLu > 0);

        // Depois do Reset, o medidor se comporta como um recém-criado.
        meter.Reset();
        Assert.Null(meter.MomentaryLufs);
        Assert.Null(meter.IntegratedLufs);
        Assert.Equal(0, meter.Blocks);
        Assert.Null(meter.LoudnessRangeLu);
        Assert.Equal(0, meter.GatedShortTermValues);
        var fresh = new LoudnessMeter(48000, 2);
        fresh.Process(input.AsSpan(0, 2 * 48000));
        meter.Process(input.AsSpan(0, 2 * 48000));
        Assert.Equal(fresh.MomentaryLufs, meter.MomentaryLufs);
        Assert.Equal(fresh.IntegratedLufs, meter.IntegratedLufs);

        // Nem o Process, nem o Reset, nem a leitura das medidas alocam.
        var block = input.AsSpan(0, 2 * 4096).ToArray();
        meter.Process(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        meter.Process(block);
        double? momentary = meter.MomentaryLufs;
        double? shortTerm = meter.ShortTermLufs;
        double? integrated = meter.IntegratedLufs;
        double? range = meter.LoudnessRangeLu;
        meter.Reset();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // Depois do Reset havia só ~1,17 s: o curto prazo (3 s) ainda não tem leitura.
        Assert.True(momentary.HasValue && double.IsFinite(momentary.Value));
        Assert.Null(shortTerm);
        Assert.True(integrated.HasValue && double.IsFinite(integrated.Value));
        Assert.Null(range);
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
