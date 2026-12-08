using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Medidor de pico real (EFX-I10: sobreamostragem 4× por interpolação polifásica) com PCM sintético,
// sem dispositivo, rota ou arquivo. Os picos esperados vêm do sinal contínuo (amplitude do seno) e
// as folgas e os valores das sequências curtas foram conferidos antes por emulação em Python com
// float32 (não é teste do projeto).
public sealed class TruePeakMeterTests
{
    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormatsAndCoefficientsHaveUnitDcGain()
    {
        Assert.Throws<NotSupportedException>(() => new TruePeakMeter(96000, 2));
        Assert.Throws<NotSupportedException>(() => new TruePeakMeter(0, 2));
        Assert.Throws<NotSupportedException>(() => new TruePeakMeter(48000, 0));
        Assert.Throws<NotSupportedException>(() => new TruePeakMeter(48000, 3));

        var stereo = new TruePeakMeter(44100, 2);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(ReadOnlySpan<float>.Empty);
        Assert.Throws<ArgumentOutOfRangeException>(() => stereo.ChannelTruePeak(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => stereo.ChannelTruePeak(2));

        Assert.Equal(4, TruePeakMeter.OversamplingFactor);
        Assert.Equal(48, TruePeakMeter.TapsPerPhase);
        Assert.Equal(24, TruePeakMeter.LatencyFrames);

        // Três fases calculadas (a fase 0 é a própria amostra), cada uma com ganho 1 em contínua e
        // nenhum coeficiente chegando a 1 (um impulso isolado não passa do próprio valor).
        var coefficients = TruePeakMeter.PhaseCoefficients;
        Assert.Equal(3 * 48, coefficients.Length);
        for (int phase = 0; phase < 3; phase++)
        {
            double sum = 0;
            for (int tap = 0; tap < 48; tap++)
            {
                double value = coefficients[phase * 48 + tap];
                Assert.True(Math.Abs(value) < .95, $"fase {phase + 1}, coeficiente {tap}: {value}");
                sum += value;
            }
            Assert.Equal(1d, sum, 1e-12);
        }

        // A fase 2 (meio do intervalo) é simétrica.
        for (int tap = 0; tap < 48; tap++)
            Assert.Equal(coefficients[48 + tap], coefficients[48 + 47 - tap], 1e-15);

        // Série de Bessel: I0(0) = 1 e valor de tabela de I0(1).
        Assert.Equal(1d, TruePeakMeter.BesselI0(0));
        Assert.Equal(1.2660658777520082, TruePeakMeter.BesselI0(1), 1e-15);
    }

    [Fact]
    public void NewMeterAndSilenceMeasureExactlyZero()
    {
        var meter = new TruePeakMeter(48000, 2);
        Assert.Equal(0d, meter.SamplePeak);
        Assert.Equal(0d, meter.TruePeak);
        Assert.Equal(double.NegativeInfinity, meter.TruePeakDbtp);

        meter.Process(new float[2 * 48000]);
        Assert.Equal(0d, meter.TruePeak);
        Assert.Equal(0d, meter.ChannelTruePeak(0));
        Assert.Equal(0d, meter.ChannelTruePeak(1));
        Assert.Equal(double.NegativeInfinity, meter.TruePeakDbtp);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void IsolatedImpulseReadsExactlyItsOwnValue(int rate, int channels)
    {
        var pcm = new float[channels * 200];
        pcm[channels * 100] = -.5f;
        if (channels == 2) pcm[channels * 100 + 1] = .25f;

        var meter = new TruePeakMeter(rate, channels);
        meter.Process(pcm);

        Assert.Equal(.5, meter.SamplePeak);
        Assert.Equal(.5, meter.TruePeak);
        Assert.Equal(.5, meter.ChannelTruePeak(0));
        if (channels == 2) Assert.Equal(.25, meter.ChannelTruePeak(1));
        Assert.Equal(20 * Math.Log10(.5), meter.TruePeakDbtp, 1e-12);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void QuarterRateSamplesAtFullScaleRevealAPeakOfPlusThreeDbtp(int rate)
    {
        // Amostras 1, 1, −1, −1: seno em taxa/4 com fase de 45° e amplitude √2. O pico de amostra é
        // 0 dBFS e o pico real é +3,01 dBTP, num dos pontos interpolados (meio do intervalo).
        var pcm = new float[rate];
        for (int frame = 0; frame < rate; frame++)
            pcm[frame] = (float)((frame % 4 < 2 ? 1 : -1) * FadeIn(frame, rate));

        var meter = new TruePeakMeter(rate, 1);
        meter.Process(pcm);

        Assert.Equal(1d, meter.SamplePeak);
        Assert.Equal(Math.Sqrt(2), meter.TruePeak, 1e-4);
        Assert.Equal(20 * Math.Log10(Math.Sqrt(2)), meter.TruePeakDbtp, 1e-3);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void SinesUpToTwentyKilohertzReadTheirAmplitudeWithinATenthOfAPercent(int rate)
    {
        // Em 1 s de um seno sem relação inteira com a taxa, algum pico cai perto de um ponto
        // interpolado; o erro restante é o do filtro (emulação: abaixo de 5e-4 nos dois sentidos).
        const double amplitude = .5;
        foreach (double hz in new[] { 997d, 5000, 10000, 15000, 17000, 19000, 20000 })
        {
            var pcm = new float[rate];
            for (int frame = 0; frame < rate; frame++)
                pcm[frame] = (float)(amplitude * FadeIn(frame, rate) * Math.Sin(2 * Math.PI * hz * frame / rate + .3));

            var meter = new TruePeakMeter(rate, 1);
            meter.Process(pcm);

            Assert.True(Math.Abs(meter.TruePeak / amplitude - 1) < 1e-3, $"{hz} Hz a {rate} Hz: {meter.TruePeak}");
            Assert.True(meter.TruePeak >= meter.SamplePeak);
        }

        // A 48 kHz, 20 kHz repete as mesmas fases a cada 12 quadros e o pico de amostra fica
        // 2,5% abaixo; o pico real recupera a amplitude.
        if (rate == 48000)
        {
            var pcm = new float[rate];
            for (int frame = 0; frame < rate; frame++)
                pcm[frame] = (float)(amplitude * FadeIn(frame, rate) * Math.Sin(2 * Math.PI * 20000 * frame / rate + .3));
            var meter = new TruePeakMeter(rate, 1);
            meter.Process(pcm);
            Assert.True(meter.SamplePeak < .98 * amplitude, $"{meter.SamplePeak}");
            Assert.True(meter.TruePeak > .999 * amplitude, $"{meter.TruePeak}");
        }
    }

    [Fact]
    public void InterSamplePeakAppearsOnlyAfterTheLatencyFrames()
    {
        // Duas amostras iguais seguidas de silêncio: o sinal reconstruído passa delas no meio do
        // intervalo (0,6358 pela emulação), mas esse ponto só é calculado no quadro 0 + 24.
        var pcm = new float[200];
        pcm[0] = pcm[1] = .5f;
        var meter = new TruePeakMeter(48000, 1);

        meter.Process(pcm.AsSpan(0, TruePeakMeter.LatencyFrames));
        Assert.Equal(.5, meter.SamplePeak);
        Assert.Equal(.5, meter.TruePeak);

        meter.Process(pcm.AsSpan(TruePeakMeter.LatencyFrames, 1));
        Assert.Equal(.63577173, meter.TruePeak, 1e-6);

        meter.Process(pcm.AsSpan(TruePeakMeter.LatencyFrames + 1));
        Assert.Equal(.63577173, meter.TruePeak, 1e-6);
        Assert.Equal(.5, meter.SamplePeak);
    }

    [Fact]
    public void InvalidSamplesCountAsSilenceAndInputIsNotModified()
    {
        float[] pcm = new float[200];
        pcm[10] = float.NaN;
        pcm[20] = float.PositiveInfinity;
        pcm[30] = float.NegativeInfinity;
        pcm[40] = float.MaxValue;
        pcm[50] = -2e12f;
        pcm[100] = .25f;
        var copy = pcm.ToArray();

        var meter = new TruePeakMeter(44100, 1);
        meter.Process(pcm);

        Assert.Equal(.25, meter.SamplePeak);
        Assert.Equal(.25, meter.TruePeak);
        Assert.Equal(copy, pcm);
    }

    [Fact]
    public void PolarityDoesNotMatterAndPowerOfTwoScalingIsExact()
    {
        const int rate = 48000;
        var input = new float[rate / 2];
        for (int frame = 0; frame < input.Length; frame++)
            input[frame] = (float)(.7 * FadeIn(frame, rate) * Math.Sin(2 * Math.PI * 11025.5 * frame / rate + 1));

        double Measure(Func<float, float> map)
        {
            var meter = new TruePeakMeter(rate, 1);
            meter.Process(input.Select(map).ToArray());
            return meter.TruePeak;
        }

        double original = Measure(sample => sample);
        Assert.Equal(original, Measure(sample => -sample));
        Assert.Equal(original / 2, Measure(sample => sample / 2));
        Assert.True(original > .7 * (1 - 1e-3));
    }

    [Fact]
    public void MonoMatchesTheLeftChannelAndChannelsAreIndependent()
    {
        const int rate = 44100;
        var left = new float[rate / 2];
        var right = new float[rate / 2];
        for (int frame = 0; frame < left.Length; frame++)
        {
            left[frame] = (float)(.6 * FadeIn(frame, rate) * Math.Sin(2 * Math.PI * 9000 * frame / rate));
            right[frame] = (float)(.3 * FadeIn(frame, rate) * Math.Sin(2 * Math.PI * 15500 * frame / rate + 2));
        }
        var stereo = new float[2 * left.Length];
        for (int frame = 0; frame < left.Length; frame++)
        {
            stereo[2 * frame] = left[frame];
            stereo[2 * frame + 1] = right[frame];
        }

        var mono = new TruePeakMeter(rate, 1);
        mono.Process(left);
        var monoRight = new TruePeakMeter(rate, 1);
        monoRight.Process(right);
        var both = new TruePeakMeter(rate, 2);
        both.Process(stereo);

        Assert.Equal(mono.TruePeak, both.ChannelTruePeak(0));
        Assert.Equal(monoRight.TruePeak, both.ChannelTruePeak(1));
        Assert.Equal(mono.TruePeak, both.TruePeak);
        Assert.Equal(Math.Max(mono.SamplePeak, monoRight.SamplePeak), both.SamplePeak);
        Assert.Equal(.3, both.ChannelTruePeak(1), 3e-4);
    }

    [Fact]
    public void MeterContinuesAcrossBlocksResetsAndDoesNotAllocate()
    {
        const int rate = 44100;
        var input = new float[2 * rate];
        for (int frame = 0; frame < rate; frame++)
        {
            input[2 * frame] = (float)(.8 * Math.Sin(2 * Math.PI * 7350.3 * frame / rate));
            input[2 * frame + 1] = (float)(.4 * Math.Sin(2 * Math.PI * 18000 * frame / rate + .5));
        }

        var whole = new TruePeakMeter(rate, 2);
        whole.Process(input);

        var chunked = new TruePeakMeter(rate, 2);
        int[] frameSizes = [1, 0, 23, 24, 25, 333, 4096, 7, 48, 257];
        int start = 0;
        for (int i = 0; start < input.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], input.Length - start);
            chunked.Process(input.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole.ChannelTruePeak(0), chunked.ChannelTruePeak(0));
        Assert.Equal(whole.ChannelTruePeak(1), chunked.ChannelTruePeak(1));
        Assert.Equal(whole.SamplePeak, chunked.SamplePeak);

        // Depois do Reset, o medidor se comporta como um recém-criado.
        chunked.Reset();
        Assert.Equal(0d, chunked.TruePeak);
        Assert.Equal(0d, chunked.SamplePeak);
        chunked.Process(input);
        Assert.Equal(whole.ChannelTruePeak(0), chunked.ChannelTruePeak(0));
        Assert.Equal(whole.ChannelTruePeak(1), chunked.ChannelTruePeak(1));

        // Nem o Process, nem o Reset, nem a leitura das medidas alocam.
        var block = input.AsSpan(0, 2 * 4096).ToArray();
        chunked.Process(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        chunked.Process(block);
        double read = chunked.TruePeak + chunked.SamplePeak + chunked.TruePeakDbtp + chunked.ChannelTruePeak(1);
        chunked.Reset();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(read > 0);
    }

    // Entrada suave em 100 ms (meio cosseno): evita o transitório de um início abrupto, que é um
    // pico real legítimo do sinal reconstruído e não o que estes testes medem.
    private static double FadeIn(int frame, int rate)
    {
        int length = rate / 10;
        return frame >= length ? 1 : .5 - .5 * Math.Cos(Math.PI * frame / length);
    }
}
