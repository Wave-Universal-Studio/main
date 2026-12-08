using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Detecção de pico real no teto com lookahead (EFX-I13: o pico de cada quadro inclui os picos
// entre amostras, com a interpolação 4× do TruePeakMeter) com PCM sintético, sem dispositivo, rota
// ou arquivo. Os limites dos casos com ruído e com rajada foram medidos antes por emulação em
// Python com float32 (não é teste do projeto) e têm folga sobre o medido; a referência direta
// abaixo recalcula detector, mínimo e média quadro a quadro, sem filas nem somas correntes.
public sealed class PlaybackLookaheadTruePeakTests
{
    private const int Taps = TruePeakMeter.TapsPerPhase;
    private static readonly double CeilingMinusOne = Math.Pow(10, -1d / 20);

    [Fact]
    public void TruePeakDetectionAddsTheInterpolatorLatencyOnlyWhenTheLimiterIsOn()
    {
        var on = new LimiterSettings(true);
        var bySample = new PlaybackLookaheadLimiter(48000, 2, on);
        Assert.False(bySample.TruePeakDetection);
        Assert.Equal(240, bySample.LatencyFrames);

        // L + 24 quadros: 5 ms a 44,1 kHz = 221; 0,5 ms a 48 kHz = 24; 20 ms a 48 kHz = 960.
        var limiter = new PlaybackLookaheadLimiter(44100, 2, on, 5, true);
        Assert.True(limiter.TruePeakDetection);
        Assert.Equal(221 + 24, limiter.LatencyFrames);
        Assert.Equal(24 + 24, new PlaybackLookaheadLimiter(48000, 1, on, .5, true).LatencyFrames);
        Assert.Equal(960 + 24, new PlaybackLookaheadLimiter(48000, 2, on, 20, true).LatencyFrames);
        Assert.Throws<ArgumentException>(() => limiter.Process(new float[3]));
        limiter.Process(Span<float>.Empty);
        Assert.Equal(0, limiter.LimitedFrames);

        // Desligado: sem atraso, amostras válidas bit a bit intactas e inválidas em silêncio.
        var off = new PlaybackLookaheadLimiter(48000, 2, LimiterSettings.Off, 20, true);
        Assert.Equal(0, off.LatencyFrames);
        float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];
        off.Process(pcm);
        Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        Assert.Equal(0, off.LimitedFrames);
    }

    [Theory]
    [InlineData(44100, 1, .5)]
    [InlineData(48000, 2, 5)]
    public void SignalWhoseInterpolationCannotPassTheCeilingComesOutDelayedBitForBit(int rate, int channels, double lookaheadMs)
    {
        // Nenhum valor interpolado passa de Σ|coeficientes da fase|·max|x|; com ruído até ±0,33
        // (0,331 com o arredondamento para float) esse limite fica abaixo do teto de −1 dBFS em
        // todas as fases, então o ganho fica 1 exato e a saída é a entrada atrasada de L + 24.
        var coefficients = TruePeakMeter.PhaseCoefficients;
        for (int phase = 0; phase < TruePeakMeter.OversamplingFactor - 1; phase++)
        {
            double sum = 0;
            for (int tap = 0; tap < Taps; tap++) sum += Math.Abs(coefficients[phase * Taps + tap]);
            Assert.True(sum * .331 < CeilingMinusOne, $"fase {phase + 1}: Σ|c| = {sum}");
        }

        var random = new Random(23);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * .66 - .33);
        input[0] = -0f;
        var pcm = input.ToArray();

        var limiter = new PlaybackLookaheadLimiter(rate, channels, new LimiterSettings(true), lookaheadMs, true);
        limiter.Process(pcm);

        Assert.Equal(0, limiter.LimitedFrames);
        int delay = limiter.LatencyFrames * channels;
        for (int index = 0; index < delay; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(0f), BitConverter.SingleToInt32Bits(pcm[index]));
        for (int index = delay; index < pcm.Length; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(input[index - delay]), BitConverter.SingleToInt32Bits(pcm[index]));
    }

    [Theory]
    [InlineData(44100, .5)]
    [InlineData(48000, 5)]
    public void QuarterRateSineIsHeldAtTheCeilingBetweenSamples(int rate, double lookaheadMs)
    {
        // Amostras 0,8; 0,8; −0,8; −0,8 (seno de 1/4 da taxa com fase de 45°): o pico de amostra
        // fica abaixo do teto de −1 dBFS (0,8913), mas o sinal reconstruído chega a 0,8·√2 = 1,131.
        const int frames = 6000, steady = 3000;
        float[] pattern = [.8f, .8f, -.8f, -.8f];
        var input = new float[frames];
        for (int frame = 0; frame < frames; frame++) input[frame] = pattern[frame % 4];
        var settings = new LimiterSettings(true, -1, 20);

        // Só por amostra: nada é limitado e o pico real da saída passa 25% do teto.
        var bySample = input.ToArray();
        var sampleLimiter = new PlaybackLookaheadLimiter(rate, 1, settings, lookaheadMs);
        sampleLimiter.Process(bySample);
        Assert.Equal(0, sampleLimiter.LimitedFrames);
        double samplePeak = InterpolatedPeak(bySample, steady, frames);
        Assert.Equal(.8 * Math.Sqrt(2), samplePeak, 2e-3);
        Assert.True(samplePeak > 1.25 * CeilingMinusOne, $"pico real {samplePeak}");

        // Com o pico real: todo quadro que saiu do detector passa do teto entre amostras; o ganho
        // estabiliza em teto/q e o pico real da saída fica no teto (a menos do arredondamento).
        var byTruePeak = input.ToArray();
        var limiter = new PlaybackLookaheadLimiter(rate, 1, settings, lookaheadMs, true);
        limiter.Process(byTruePeak);
        Assert.Equal(frames - TruePeakMeter.LatencyFrames, limiter.LimitedFrames);
        foreach (float sample in byTruePeak) Assert.True(MathF.Abs(sample) <= limiter.Ceiling);

        double peak = InterpolatedPeak(byTruePeak, steady, frames);
        Assert.True(peak <= CeilingMinusOne * (1 + 1e-6), $"pico real {peak} acima do teto {CeilingMinusOne}");
        Assert.True(peak >= CeilingMinusOne * (1 - 1e-6), $"pico real {peak} abaixo do teto {CeilingMinusOne}");
        float level = MathF.Abs(byTruePeak[steady]);
        Assert.True(level < .8f * CeilingMinusOne / 1.13, $"nível {level}");
        for (int frame = steady; frame < frames; frame++) Assert.Equal(level, MathF.Abs(byTruePeak[frame]));
    }

    [Theory]
    [InlineData(.5, 1)]
    [InlineData(.5, 80)]
    [InlineData(5, 80)]
    [InlineData(20, 1)]
    public void BurstStaysAtTheCeilingBetweenSamplesWhereSampleDetectionOvershoots(double lookaheadMs, double releaseMs)
    {
        // 48 kHz mono: 1.000 quadros de silêncio, 2.000 do seno de 1/4 da taxa a 45° (amostras
        // ±0,8) e silêncio. O início e o fim da rajada ainda criam picos entre amostras acima de
        // 1,131. Medido em Python: pico real da saída até 2,7e-6 acima do teto com a detecção e
        // 28% acima só por amostra.
        const int rate = 48000, frames = 6000;
        float[] pattern = [.8f, .8f, -.8f, -.8f];
        var input = new float[frames];
        for (int frame = 1000; frame < 3000; frame++) input[frame] = pattern[frame % 4];
        var settings = new LimiterSettings(true, -1, releaseMs);

        var bySample = input.ToArray();
        var sampleLimiter = new PlaybackLookaheadLimiter(rate, 1, settings, lookaheadMs);
        sampleLimiter.Process(bySample);
        Assert.Equal(0, sampleLimiter.LimitedFrames);
        Assert.True(MeasureTruePeak(bySample, rate, 1) > 1.25 * CeilingMinusOne);

        var byTruePeak = input.ToArray();
        var limiter = new PlaybackLookaheadLimiter(rate, 1, settings, lookaheadMs, true);
        limiter.Process(byTruePeak);
        Assert.True(limiter.LimitedFrames > 0);
        foreach (float sample in byTruePeak) Assert.True(MathF.Abs(sample) <= limiter.Ceiling);
        double peak = MeasureTruePeak(byTruePeak, rate, 1);
        Assert.True(peak <= CeilingMinusOne * (1 + 1e-5), $"pico real {peak} acima do teto {CeilingMinusOne}");
        Assert.True(peak >= CeilingMinusOne * (1 - 1e-3), $"pico real {peak}");
    }

    [Theory]
    [InlineData(.5, 1.03)]
    [InlineData(5, 1.005)]
    public void StrongNoiseStaysCloseToTheCeilingBetweenSamples(double lookaheadMs, double bound)
    {
        // Ruído branco estéreo de ±2 a 44,1 kHz, teto de −1 dBFS, release de 50 ms. O ganho varia o
        // tempo todo, então a garantia entre amostras é aproximada (ver a classe). Medido em Python
        // com seis sementes: pico real da saída até 1,1% acima do teto com 0,5 ms e até 0,08% com
        // 5 ms; só por amostra, cerca de 70% acima. Toda amostra fica dentro do teto.
        const int rate = 44100, frames = 3000;
        var random = new Random(29);
        var input = new float[2 * frames];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 4 - 2);
        var settings = new LimiterSettings(true, -1, 50);

        var bySample = input.ToArray();
        new PlaybackLookaheadLimiter(rate, 2, settings, lookaheadMs).Process(bySample);
        Assert.True(MeasureTruePeak(bySample, rate, 2) > 1.3 * CeilingMinusOne);

        var byTruePeak = input.ToArray();
        var limiter = new PlaybackLookaheadLimiter(rate, 2, settings, lookaheadMs, true);
        limiter.Process(byTruePeak);
        foreach (float sample in byTruePeak)
        {
            Assert.True(float.IsFinite(sample));
            Assert.True(MathF.Abs(sample) <= limiter.Ceiling, $"amostra {sample} acima do teto {limiter.Ceiling}");
        }
        double peak = MeasureTruePeak(byTruePeak, rate, 2);
        Assert.True(peak <= CeilingMinusOne * bound, $"pico real {peak / CeilingMinusOne} vezes o teto");
    }

    [Theory]
    [InlineData(48000, 1, -3d, 5d, .5)]
    [InlineData(44100, 2, -1d, 40d, .5)]
    [InlineData(44100, 2, -6d, 120d, 2)]
    public void TruePeakDetectionMatchesADirectReference(int rate, int channels, double ceilingDb, double releaseMs, double lookaheadMs)
    {
        var random = new Random(31 + channels);
        var input = new float[channels * 2500];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 3.2 - 1.6);
        // Trecho baixo no meio para exercitar o release e a volta ao ganho 1.
        for (int index = channels * 1200; index < channels * 1700; index++) input[index] *= .05f;

        var pcm = input.ToArray();
        var limiter = new PlaybackLookaheadLimiter(rate, channels, new LimiterSettings(true, ceilingDb, releaseMs), lookaheadMs, true);
        limiter.Process(pcm);

        var (expected, limited) = Reference(input, rate, channels, ceilingDb, releaseMs, lookaheadMs);
        Assert.True(limited > 0);
        Assert.Equal(limited, limiter.LimitedFrames);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6f);
    }

    [Fact]
    public void TruePeakDetectionContinuesAcrossBlocksResetsAndMonoMatchesTheLeftChannel()
    {
        var settings = new LimiterSettings(true, -3, 50);
        var random = new Random(37);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 3.6 - 1.8);

        var whole = input.ToArray();
        var reference = new PlaybackLookaheadLimiter(44100, 2, settings, 5, true);
        reference.Process(whole);
        Assert.True(reference.LimitedFrames > 0);

        // Blocos de tamanhos variados, incluindo vazio e menores que o detector e o lookahead.
        var chunked = input.ToArray();
        var limiter = new PlaybackLookaheadLimiter(44100, 2, settings, 5, true);
        int[] frameSizes = [1, 0, 23, 333, 480, 4096, 7, 256, 257];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            limiter.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);
        Assert.Equal(reference.LimitedFrames, limiter.LimitedFrames);

        // Depois do Reset, detector, linha de atraso, ganho e contador voltam ao estado inicial.
        limiter.Reset();
        Assert.Equal(0, limiter.LimitedFrames);
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        limiter.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);

        // Mono igual ao esquerdo de um estéreo com o direito em silêncio.
        var mono = new float[48000];
        for (int index = 0; index < mono.Length; index++) mono[index] = (float)(random.NextDouble() * 3 - 1.5);
        var stereo = new float[2 * mono.Length];
        for (int frame = 0; frame < mono.Length; frame++) stereo[2 * frame] = mono[frame];
        var monoSettings = new LimiterSettings(true, -3, 35);
        new PlaybackLookaheadLimiter(48000, 1, monoSettings, 3, true).Process(mono);
        new PlaybackLookaheadLimiter(48000, 2, monoSettings, 3, true).Process(stereo);
        for (int frame = 0; frame < mono.Length; frame++)
        {
            Assert.Equal(mono[frame], stereo[2 * frame]);
            Assert.Equal(0f, stereo[2 * frame + 1]);
        }
    }

    // Medição exata de alocação em subprocesso (AllocationIsolation), como os demais ensaios exatos.
    [Fact]
    public Task ProcessAndResetAllocateNothingWithTruePeakDetection() =>
        AllocationIsolation.Run<PlaybackLookaheadTruePeakTests>(MeasureAllocation, TestContext.Current.CancellationToken);

    private static void MeasureAllocation()
    {
        var random = new Random(41);
        var block = new float[2 * 4096];
        for (int index = 0; index < block.Length; index++) block[index] = (float)(random.NextDouble() * 4 - 2);
        var limiter = new PlaybackLookaheadLimiter(48000, 2, new LimiterSettings(true, -6, 30), 20, true);

        limiter.Process(block.ToArray());
        var work = block.ToArray();
        long before = GC.GetAllocatedBytesForCurrentThread();
        limiter.Process(work);
        limiter.Reset();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(0, limiter.LimitedFrames);
    }

    // Pico real de toda a sequência com o TruePeakMeter, mais 24 quadros de silêncio para avaliar
    // o fim.
    private static double MeasureTruePeak(float[] interleaved, int rate, int channels)
    {
        var meter = new TruePeakMeter(rate, channels);
        meter.Process(interleaved);
        meter.Process(new float[channels * TruePeakMeter.LatencyFrames]);
        return meter.TruePeak;
    }

    // Maior |amostra| e |valor interpolado| (fases 1 a 3) de um sinal mono, só nos intervalos cuja
    // janela de 48 quadros fica inteira em [start, end) (sem o efeito das bordas).
    private static double InterpolatedPeak(float[] mono, int start, int end)
    {
        double peak = 0;
        for (int frame = start; frame < end; frame++) peak = Math.Max(peak, Math.Abs(mono[frame]));
        for (int m = start + Taps / 2 - 1; m + Taps / 2 < end; m++)
            peak = Math.Max(peak, Interpolate(index => mono[m - (Taps / 2 - 1) + index]));
        return peak;
    }

    // Maior |valor interpolado| das fases 1 a 3 sobre uma janela de 48 quadros (do mais antigo ao
    // mais novo), na mesma ordem de soma do medidor.
    private static double Interpolate(Func<int, double> window)
    {
        var coefficients = TruePeakMeter.PhaseCoefficients;
        double peak = 0;
        for (int phase = 0; phase < TruePeakMeter.OversamplingFactor - 1; phase++)
        {
            double value = 0;
            for (int tap = 0; tap < Taps; tap++) value += coefficients[phase * Taps + tap] * window(tap);
            peak = Math.Max(peak, Math.Abs(value));
        }
        return peak;
    }

    // Referência direta das fórmulas da classe: na etapa i entra o quadro i e sai do detector o
    // quadro d = i − 24 com pico[d] = max(|x[d]|, q[d − 1], q[d]); r[i] = min(1, teto/pico[d]);
    // h[k] = min(r[k..k + L]); b[j] = média de h[j − L..j]; g[j] = min(b[j], release, r[j]); a
    // etapa k devolve o quadro d = k − L − 24 multiplicado por g[k − L]. Quadros fora da entrada
    // valem silêncio e r fora da sequência vale 1.
    private static (float[] Output, long Limited) Reference(float[] input, int rate, int channels,
        double ceilingDb, double releaseMs, double lookaheadMs)
    {
        const int detector = TruePeakMeter.LatencyFrames;
        double ceiling = Math.Pow(10, ceilingDb / 20);
        float ceilingFloat = (float)ceiling;
        double release = Math.Exp(-1 / (releaseMs * .001 * rate));
        int lookahead = (int)Math.Round(lookaheadMs * .001 * rate, MidpointRounding.AwayFromZero);
        int frames = input.Length / channels;

        double X(int frame, int channel) => frame >= 0 && frame < frames ? input[frame * channels + channel] : 0;
        // q[m]: janela do quadro m − 23 ao m + 24.
        double Q(int m)
        {
            double peak = 0;
            for (int channel = 0; channel < channels; channel++)
                peak = Math.Max(peak, Interpolate(index => X(m - (Taps / 2 - 1) + index, channel)));
            return peak;
        }

        var required = new double[frames];
        long limited = 0;
        for (int i = 0; i < frames; i++)
        {
            int d = i - detector;
            double peak = Math.Max(Q(d - 1), Q(d));
            for (int channel = 0; channel < channels; channel++) peak = Math.Max(peak, Math.Abs(X(d, channel)));
            required[i] = 1;
            if (peak > ceiling)
            {
                required[i] = ceiling / peak;
                if (d >= 0) limited++;
            }
        }
        double R(int k) => k >= 0 && k < frames ? required[k] : 1;
        double H(int k)
        {
            double minimum = 1;
            for (int m = k; m <= k + lookahead; m++) minimum = Math.Min(minimum, R(m));
            return minimum;
        }

        var output = new float[input.Length];
        double gain = 1;
        for (int k = lookahead; k < frames; k++)
        {
            int j = k - lookahead;
            double sum = 0;
            for (int m = j - lookahead; m <= j; m++) sum += H(m);
            double average = sum / (lookahead + 1);
            gain = Math.Min(Math.Min(average, 1 + (gain - 1) * release), R(j));
            for (int channel = 0; channel < channels; channel++)
            {
                float value = (float)((float)X(j - detector, channel) * gain);
                output[k * channels + channel] = MathF.Abs(value) > ceilingFloat ? MathF.CopySign(ceilingFloat, value) : value;
            }
        }
        return (output, limited);
    }
}
