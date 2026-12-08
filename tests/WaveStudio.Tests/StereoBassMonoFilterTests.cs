using System.Numerics;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Graves mono por passa-altas Linkwitz-Riley de quarta ordem só no lateral (F10-I5) com PCM
// sintético, sem dispositivo, rota ou arquivo.
public sealed class StereoBassMonoFilterTests
{
    private const double ButterworthQ = .7071067811865476;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        var off = StereoBassMonoSettings.Off;
        Assert.False(off.Enabled);
        Assert.False(off.IsActive);
        Assert.Equal(120d, off.CrossoverHz);
        Assert.False(new StereoBassMonoSettings(false, 80).IsActive);

        var on = new StereoBassMonoSettings(true);
        Assert.True(on.Enabled);
        Assert.True(on.IsActive);
        Assert.Equal(StereoBassMonoSettings.DefaultCrossoverHz, on.CrossoverHz);
        Assert.Equal(40d, new StereoBassMonoSettings(true, 40).CrossoverHz);
        Assert.Equal(300d, new StereoBassMonoSettings(true, 300).CrossoverHz);
        Assert.Equal(87.5, new StereoBassMonoSettings(true, 87.5).CrossoverHz);

        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoBassMonoSettings(true, 39.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoBassMonoSettings(true, 300.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoBassMonoSettings(false, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoBassMonoSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoBassMonoSettings(true, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoBassMonoSettings(true, double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectInvalidInput()
    {
        var settings = new StereoBassMonoSettings(true);
        Assert.Throws<ArgumentNullException>(() => new StereoBassMonoFilter(48000, null!));
        Assert.Throws<NotSupportedException>(() => new StereoBassMonoFilter(96000, settings));
        Assert.Throws<NotSupportedException>(() => new StereoBassMonoFilter(0, settings));

        var filter = new StereoBassMonoFilter(44100, settings);
        Assert.Throws<ArgumentException>(() => filter.Process(new float[3]));
        filter.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate)
    {
        var filter = new StereoBassMonoFilter(rate, new StereoBassMonoSettings(false, 200));
        float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

        filter.Process(pcm);

        Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
    }

    [Theory]
    [InlineData(44100, 40d)]
    [InlineData(48000, 120d)]
    [InlineData(48000, 300d)]
    public void CentralContentPassesBitExact(int rate, double crossoverHz)
    {
        // Com L = R o lateral é zero e o central sai exatamente igual, em qualquer frequência.
        const int frames = 4096;
        var random = new Random(7);
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            float sample = (float)(random.NextDouble() * 1.8 - .9);
            pcm[n * 2] = sample;
            pcm[n * 2 + 1] = sample;
        }
        float[] input = (float[])pcm.Clone();

        new StereoBassMonoFilter(rate, new StereoBassMonoSettings(true, crossoverHz)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
            Assert.Equal(BitConverter.SingleToInt32Bits(input[n]), BitConverter.SingleToInt32Bits(pcm[n]));
    }

    [Theory]
    // No corte o lateral cai para a metade (−6 dB); a um quarto do corte, cerca de (1/4)^4; bem
    // acima do corte, praticamente 1.
    [InlineData(48000, 120d, 120d, .5)]
    [InlineData(44100, 120d, 120d, .5)]
    [InlineData(48000, 120d, 30d, .003891)]
    [InlineData(44100, 80d, 1000d, .999959)]
    [InlineData(48000, 300d, 100d, .012190)]
    [InlineData(44100, 40d, 20d, .058823)]
    [InlineData(48000, 200d, 5000d, .999998)]
    public void SideSteadyStateFollowsTheLinkwitzRileyResponse(int rate, double crossoverHz, double toneHz, double expectedGain)
    {
        // Um tom só no lateral (L = −R): depois do transitório, sai com o ganho e a fase do
        // Linkwitz-Riley de quarta ordem obtido pela transformada bilinear com pré-distorção no
        // corte (forma fechada, independente dos coeficientes do biquad), e o central continua
        // zero, então R' = −L' exatamente.
        const int frames = 8000;
        const double amplitude = .8;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            float sample = (float)(amplitude * Math.Sin(2 * Math.PI * toneHz * n / rate));
            pcm[n * 2] = sample;
            pcm[n * 2 + 1] = -sample;
        }

        new StereoBassMonoFilter(rate, new StereoBassMonoSettings(true, crossoverHz)).Process(pcm);

        var response = LinkwitzRiley(rate, crossoverHz, toneHz);
        Assert.InRange(response.Magnitude, expectedGain - 1e-5, expectedGain + 1e-5);
        double omega = 2 * Math.PI * toneHz / rate;
        for (int n = frames - 1000; n < frames; n++)
        {
            double expected = amplitude * response.Magnitude * Math.Sin(omega * n + response.Phase);
            Assert.Equal(expected, pcm[n * 2], 1e-5);
        }
        for (int n = 0; n < frames; n++)
            Assert.Equal(-pcm[n * 2], pcm[n * 2 + 1]);
    }

    [Theory]
    [InlineData(48000, 120d)]
    [InlineData(44100, 40d)]
    [InlineData(48000, 300d)]
    public void ProcessingMatchesAnIndependentReferenceAndKeepsTheCentral(int rate, double crossoverHz)
    {
        // Referência escrita aqui na forma direta I, com coeficientes da transformada bilinear
        // derivados à parte (K = tan(π·corte/taxa)), aplicada ao lateral de ruído estéreo; o
        // central da saída é o da entrada.
        const int frames = 4096;
        float[] input = RandomStereo(frames, 13);
        float[] pcm = (float[])input.Clone();

        new StereoBassMonoFilter(rate, new StereoBassMonoSettings(true, crossoverHz)).Process(pcm);

        double k = Math.Tan(Math.PI * crossoverHz / rate);
        double a0 = 1 + k / ButterworthQ + k * k;
        double a1 = 2 * (k * k - 1) / a0;
        double a2 = (1 - k / ButterworthQ + k * k) / a0;
        double b0 = 1 / a0, b1 = -2 / a0, b2 = 1 / a0;
        double[] x1 = new double[2], x2 = new double[2], y1 = new double[2], y2 = new double[2];
        for (int n = 0; n < frames; n++)
        {
            double left = input[n * 2], right = input[n * 2 + 1];
            double mid = (left + right) / 2;
            double side = (left - right) / 2;
            for (int stage = 0; stage < 2; stage++)
            {
                double output = b0 * side + b1 * x1[stage] + b2 * x2[stage] - a1 * y1[stage] - a2 * y2[stage];
                x2[stage] = x1[stage];
                x1[stage] = side;
                y2[stage] = y1[stage];
                y1[stage] = output;
                side = output;
            }
            Assert.Equal(mid + side, pcm[n * 2], 1e-6);
            Assert.Equal(mid - side, pcm[n * 2 + 1], 1e-6);
            Assert.Equal(mid, (pcm[n * 2] + (double)pcm[n * 2 + 1]) / 2, 1e-6);
        }
    }

    [Fact]
    public void BassOnOneChannelIsCenteredInBoth()
    {
        // Um grave de 40 Hz só no canal esquerdo, com corte em 150 Hz: depois do transitório,
        // sai com a metade da amplitude nos dois lados (diferença abaixo de 1% do fundo de
        // escala; sem o filtro ela seria 0,8).
        const int rate = 48000, frames = 9600;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++) pcm[n * 2] = (float)(.8 * Math.Sin(2 * Math.PI * 40 * n / rate));
        float[] input = (float[])pcm.Clone();

        new StereoBassMonoFilter(rate, new StereoBassMonoSettings(true, 150)).Process(pcm);

        for (int n = frames / 2; n < frames; n++)
        {
            Assert.InRange(pcm[n * 2] - (double)pcm[n * 2 + 1], -.01, .01);
            Assert.InRange(pcm[n * 2] - input[n * 2] / 2d, -.005, .005);
        }
    }

    [Fact]
    public void ConstantDifferenceBetweenChannelsIsCentered()
    {
        // Corrente contínua diferente em cada canal: o lateral constante some e os dois lados
        // convergem para o central (0,7 + 0,1)/2 = 0,4.
        const int frames = 48000;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            pcm[n * 2] = .7f;
            pcm[n * 2 + 1] = .1f;
        }

        new StereoBassMonoFilter(48000, new StereoBassMonoSettings(true)).Process(pcm);

        Assert.Equal(.4, pcm[^2], 1e-6);
        Assert.Equal(.4, pcm[^1], 1e-6);
        Assert.All(pcm, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void PeakIsNotLimited()
    {
        // Documenta o limite: um quadrado de 50 Hz em fundo de escala só no lateral sai do
        // passa-altas com sobressinal acima de 1,5 (cerca de 1,9 com corte em 300 Hz); o teto
        // fica para a ligação futura.
        const int frames = 4800;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            float level = (n / 480) % 2 == 0 ? 1f : -1f;
            pcm[n * 2] = level;
            pcm[n * 2 + 1] = -level;
        }

        new StereoBassMonoFilter(48000, new StereoBassMonoSettings(true, 300)).Process(pcm);

        float peak = 0;
        foreach (float sample in pcm) peak = MathF.Max(peak, MathF.Abs(sample));
        Assert.InRange(peak, 1.5f, 2.5f);
    }

    [Fact]
    public void ActiveFilterSanitizesInvalidSamplesBeforeTheFilter()
    {
        const int frames = 2048;
        float[] clean = RandomStereo(frames, 17);
        float[] dirty = (float[])clean.Clone();
        float[] invalid = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, 2e12f];
        for (int i = 0; i < invalid.Length; i++)
        {
            int index = 41 + i * 97;
            dirty[index] = invalid[i];
            clean[index] = 0;
        }
        var settings = new StereoBassMonoSettings(true, 90);

        new StereoBassMonoFilter(44100, settings).Process(clean);
        new StereoBassMonoFilter(44100, settings).Process(dirty);

        Assert.Equal(clean, dirty);
        Assert.All(dirty, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void FilteringContinuesAcrossBlocksAndResetRestartsIt()
    {
        const int frames = 4096;
        float[] input = RandomStereo(frames, 19);
        var settings = new StereoBassMonoSettings(true, 160);
        float[] whole = (float[])input.Clone();
        new StereoBassMonoFilter(48000, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem os mesmos quadros.
        foreach (int block in new[] { 1, 333, 480, frames })
        {
            float[] split = (float[])input.Clone();
            var filter = new StereoBassMonoFilter(48000, settings);
            filter.Process(Span<float>.Empty);
            for (int start = 0; start < frames; start += block)
            {
                int count = Math.Min(block, frames - start);
                filter.Process(split.AsSpan(start * 2, count * 2));
            }
            Assert.Equal(whole, split);

            // Depois do Reset, os estados voltam a zero, como num filtro recém-criado.
            filter.Reset();
            float[] again = input.AsSpan(0, 1200).ToArray();
            filter.Process(again);
            Assert.Equal(whole.AsSpan(0, 1200).ToArray(), again);
        }
    }

    [Fact]
    public void WithoutPolarityInversionTheOrderWithTheStereoWidthDoesNotMatter()
    {
        // Largura e graves mono só escalam ou filtram o lateral (e a largura escala o central
        // por 1/g): sem inversão de polaridade, aplicar um antes do outro dá o mesmo resultado,
        // salvo o arredondamento intermediário para float.
        const int frames = 4096;
        float[] input = RandomStereo(frames, 23);
        foreach (var widthSettings in new[]
        {
            new StereoWidthSettings(1.6),
            new StereoWidthSettings(.5),
            new StereoWidthSettings(2, normalize: false)
        })
        {
            var bassMono = new StereoBassMonoSettings(true, 120);
            float[] widthFirst = (float[])input.Clone();
            new StereoWidthProcessor(widthSettings).Process(widthFirst);
            new StereoBassMonoFilter(48000, bassMono).Process(widthFirst);

            float[] bassFirst = (float[])input.Clone();
            new StereoBassMonoFilter(48000, bassMono).Process(bassFirst);
            new StereoWidthProcessor(widthSettings).Process(bassFirst);

            for (int n = 0; n < widthFirst.Length; n++)
                Assert.Equal((double)widthFirst[n], bassFirst[n], 1e-6);
        }
    }

    // Resposta do Linkwitz-Riley de quarta ordem passa-altas (o quadrado do Butterworth de
    // segunda ordem) pela transformada bilinear com pré-distorção: em z = e^jω,
    // s/ωc = j·tan(ω/2)/tan(π·corte/taxa), e cada seção é p²/(p² + p/Q + 1).
    private static Complex LinkwitzRiley(int rate, double crossoverHz, double toneHz)
    {
        var p = new Complex(0, Math.Tan(Math.PI * toneHz / rate) / Math.Tan(Math.PI * crossoverHz / rate));
        var section = p * p / (p * p + p / ButterworthQ + 1);
        return section * section;
    }

    private static float[] RandomStereo(int frames, int seed)
    {
        var random = new Random(seed);
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < pcm.Length; n++) pcm[n] = (float)(random.NextDouble() * 2 - 1);
        return pcm;
    }
}
