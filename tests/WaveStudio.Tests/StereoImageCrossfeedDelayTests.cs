using System.Numerics;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Atraso no caminho cruzado do crossfeed (F10-I6) com PCM sintético, sem dispositivo, rota ou
// arquivo. Sem atraso, o processador continua idêntico ao da F10-I2.
public sealed class StereoImageCrossfeedDelayTests
{
    private const int Rate = 48000;

    [Fact]
    public void DelayIsZeroByDefaultValidatesItsRangeAndDoesNotActivateAlone()
    {
        Assert.Equal(0d, StereoImageSettings.Off.CrossfeedDelayMicroseconds);
        Assert.Equal(0d, new StereoImageSettings(crossfeedLevel: .5).CrossfeedDelayMicroseconds);
        Assert.Equal(700d, new StereoImageSettings(crossfeedDelayMicroseconds: 700).CrossfeedDelayMicroseconds);

        // Só o atraso, sem nível de crossfeed, não liga o processador.
        var delayOnly = new StereoImageSettings(crossfeedDelayMicroseconds: 300);
        Assert.False(delayOnly.IsActive);
        Assert.False(delayOnly.HasCrossfeed);

        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedDelayMicroseconds: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedDelayMicroseconds: 700.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedDelayMicroseconds: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedDelayMicroseconds: double.PositiveInfinity));
    }

    [Theory]
    [InlineData(48000, 0d, 0)]
    [InlineData(48000, 300d, 14)]
    [InlineData(44100, 300d, 13)]
    [InlineData(48000, 700d, 34)]
    [InlineData(44100, 700d, 31)]
    [InlineData(48000, 250d, 12)]
    [InlineData(44100, 250d, 11)]
    // 93,75 µs a 48 kHz são exatamente 4,5 quadros: meio para longe do zero dá 5, não 4.
    [InlineData(48000, 93.75, 5)]
    public void DelayIsRoundedToWholeFrames(int rate, double microseconds, int expectedFrames)
    {
        var processor = new StereoImageProcessor(rate, new StereoImageSettings(crossfeedLevel: .5, crossfeedDelayMicroseconds: microseconds));

        Assert.Equal(expectedFrames, processor.CrossfeedDelayFrames);
    }

    [Fact]
    public void DelayWithoutActiveCrossfeedHasNoEffect()
    {
        // Sem crossfeed ativo (nível zero ou mono) não há linha de atraso e o resultado é o mesmo
        // do processador sem atraso, bit a bit.
        const int frames = 2048;
        float[] input = RandomStereo(frames, 3);
        foreach (var (plain, delayed) in new[]
        {
            (StereoImageSettings.Off, new StereoImageSettings(crossfeedDelayMicroseconds: 700)),
            (new StereoImageSettings(swapChannels: true), new StereoImageSettings(swapChannels: true, crossfeedDelayMicroseconds: 500)),
            (new StereoImageSettings(crossfeedLevel: 1, mono: true), new StereoImageSettings(crossfeedLevel: 1, mono: true, crossfeedDelayMicroseconds: 700))
        })
        {
            var processor = new StereoImageProcessor(Rate, delayed);
            Assert.Equal(0, processor.CrossfeedDelayFrames);

            float[] expected = (float[])input.Clone();
            new StereoImageProcessor(Rate, plain).Process(expected);
            float[] pcm = (float[])input.Clone();
            processor.Process(pcm);
            Assert.Equal(expected, pcm);
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void ZeroDelayIsBitForBitTheUndelayedCrossfeed(int rate)
    {
        const int frames = 4096;
        float[] input = RandomStereo(frames, 7);
        foreach (var (swap, level, cutoff) in new[] { (false, .5, 700d), (true, 1d, 300d), (false, .25, 2000d) })
        {
            float[] expected = (float[])input.Clone();
            new StereoImageProcessor(rate, new StereoImageSettings(swap, level, cutoff)).Process(expected);
            float[] pcm = (float[])input.Clone();
            var processor = new StereoImageProcessor(rate, new StereoImageSettings(swap, level, cutoff, crossfeedDelayMicroseconds: 0));
            processor.Process(pcm);

            Assert.Equal(0, processor.CrossfeedDelayFrames);
            for (int i = 0; i < pcm.Length; i++)
                Assert.Equal(BitConverter.SingleToInt32Bits(expected[i]), BitConverter.SingleToInt32Bits(pcm[i]));
        }
    }

    [Theory]
    [InlineData(48000, 300d)]
    [InlineData(44100, 700d)]
    [InlineData(48000, 20.8333)]
    public void ImpulseCrossesExactlyDFramesLaterThroughTheLowPass(int rate, double microseconds)
    {
        // Impulso só na esquerda: a esquerda sai com o ganho direto no quadro 0 e zero depois; a
        // direita fica em zero exato por D quadros e depois recebe o passa-baixas do impulso,
        // a·0,8·(1 − a)^j, multiplicado pelo ganho cruzado (mesmas contas em double aqui).
        const int frames = 200;
        const double level = .8;
        const double cutoff = 900;
        float[] pcm = new float[frames * 2];
        pcm[0] = .8f;
        var processor = new StereoImageProcessor(rate, new StereoImageSettings(crossfeedLevel: level, crossfeedCutoffHz: cutoff, crossfeedDelayMicroseconds: microseconds));
        int delay = processor.CrossfeedDelayFrames;
        Assert.InRange(delay, 1, 34);

        processor.Process(pcm);

        double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
        double directGain = 1 / (1 + level);
        double crossGain = level / (1 + level);
        Assert.Equal((float)(directGain * .8f), pcm[0]);
        for (int n = 1; n < frames; n++) Assert.Equal(0f, pcm[n * 2]);
        for (int n = 0; n < delay; n++) Assert.Equal(0f, pcm[n * 2 + 1]);

        double state = 0;
        for (int j = 0; j + delay < frames; j++)
        {
            state += a * ((j == 0 ? .8f : 0f) - state);
            Assert.Equal((float)(directGain * 0f + crossGain * state), pcm[(j + delay) * 2 + 1]);
        }
        Assert.True(pcm[delay * 2 + 1] > 0);
    }

    [Fact]
    public void DelayedCrossfeedMatchesTheDoublePrecisionReference()
    {
        // Cada saída é (direto + nível·passa-baixas do oposto D quadros atrás) / (1 + nível), com
        // a troca L/R feita antes e silêncio antes do início, contra uma referência escrita aqui.
        const int frames = 4096;
        float[] input = RandomStereo(frames, 13);
        foreach (var (swap, level, cutoff, rate, microseconds) in new[]
        {
            (false, .5, 700d, 48000, 300d),
            (true, 1d, 300d, 44100, 700d),
            (false, .25, 2000d, 44100, 100d),
            (true, .8, 1200d, 48000, 650d)
        })
        {
            float[] pcm = (float[])input.Clone();
            var processor = new StereoImageProcessor(rate, new StereoImageSettings(swap, level, cutoff, crossfeedDelayMicroseconds: microseconds));
            int delay = processor.CrossfeedDelayFrames;
            Assert.Equal((int)Math.Round(microseconds * rate / 1e6, MidpointRounding.AwayFromZero), delay);
            processor.Process(pcm);

            double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
            double[] leftStates = new double[frames];
            double[] rightStates = new double[frames];
            double leftState = 0, rightState = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                double left = input[frame * 2 + (swap ? 1 : 0)];
                double right = input[frame * 2 + (swap ? 0 : 1)];
                leftState += a * (left - leftState);
                rightState += a * (right - rightState);
                leftStates[frame] = leftState;
                rightStates[frame] = rightState;
                double crossToLeft = frame >= delay ? rightStates[frame - delay] : 0;
                double crossToRight = frame >= delay ? leftStates[frame - delay] : 0;
                Assert.Equal((left + level * crossToLeft) / (1 + level), pcm[frame * 2], 1e-6);
                Assert.Equal((right + level * crossToRight) / (1 + level), pcm[frame * 2 + 1], 1e-6);
            }
        }
    }

    [Theory]
    // Seno só na esquerda: em regime, a direita recebe nível/(1 + nível)·H·e^(−jωD), em que H é o
    // passa-baixas exponencial; o atraso só muda a fase. A esquerda continua só com o direto.
    [InlineData(48000, 700d, .5, 100d, 300d, .329986)]
    [InlineData(44100, 300d, 1d, 1000d, 700d, .143796)]
    [InlineData(48000, 2000d, .3, 5000d, 250d, .087249)]
    public void DelayedCrossfeedSteadyStateOnlyShiftsThePhase(int rate, double cutoff, double level, double toneHz, double microseconds, double expectedCrossGain)
    {
        const int frames = 8000;
        const double amplitude = .8;
        double omega = 2 * Math.PI * toneHz / rate;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++) pcm[n * 2] = (float)(amplitude * Math.Sin(omega * n));
        float[] input = (float[])pcm.Clone();

        var processor = new StereoImageProcessor(rate, new StereoImageSettings(crossfeedLevel: level, crossfeedCutoffHz: cutoff, crossfeedDelayMicroseconds: microseconds));
        int delay = processor.CrossfeedDelayFrames;
        processor.Process(pcm);

        double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
        Complex lowPass = a / (1 - (1 - a) * Complex.Exp(new Complex(0, -omega)));
        Complex response = level / (1 + level) * lowPass * Complex.Exp(new Complex(0, -omega * delay));
        Assert.InRange(response.Magnitude, expectedCrossGain - 1e-5, expectedCrossGain + 1e-5);

        for (int n = 0; n < frames; n++)
            Assert.Equal(input[n * 2] / (1 + level), pcm[n * 2], 1e-6);
        for (int n = frames - 1000; n < frames; n++)
        {
            double expected = amplitude * response.Magnitude * Math.Sin(omega * n + response.Phase);
            Assert.Equal(expected, pcm[n * 2 + 1], 1e-6);
        }
    }

    [Fact]
    public void OutputPeakNeverExceedsTheLargestInputPeakWithDelay()
    {
        // O atraso só adia valores do passa-baixas, já limitados pelo maior pico recebido; direto
        // e cruzado continuam numa combinação convexa.
        const int frames = 20000;
        float[] noise = RandomStereo(frames, 23);
        float[] square = new float[frames * 2];
        float[] inPhase = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            float level = (n / 60) % 2 == 0 ? 1f : -1f;
            square[n * 2] = level;
            square[n * 2 + 1] = -level;
            inPhase[n * 2] = 1f;
            inPhase[n * 2 + 1] = 1f;
        }

        foreach (var settings in new[]
        {
            new StereoImageSettings(crossfeedLevel: 1, crossfeedCutoffHz: 2000, crossfeedDelayMicroseconds: 700),
            new StereoImageSettings(true, 1, 300, crossfeedDelayMicroseconds: 700),
            new StereoImageSettings(crossfeedLevel: .5, crossfeedDelayMicroseconds: 300)
        })
        {
            foreach (float[] input in new[] { noise, square, inPhase })
            {
                float peak = input.Max(sample => MathF.Abs(sample));
                float[] pcm = (float[])input.Clone();
                new StereoImageProcessor(Rate, settings).Process(pcm);
                Assert.All(pcm, sample => Assert.True(Math.Abs(sample) <= peak + 1e-6f));
            }

            float[] steady = (float[])inPhase.Clone();
            new StereoImageProcessor(Rate, settings).Process(steady);
            Assert.Equal(1f, steady[^2], 1e-6f);
            Assert.Equal(1f, steady[^1], 1e-6f);
        }
    }

    [Fact]
    public void InvalidSamplesBecomeSilenceAlsoInTheDelayLine()
    {
        const int frames = 1024;
        float[] clean = RandomStereo(frames, 33);
        float[] dirty = (float[])clean.Clone();
        float[] invalid = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, 2e12f];
        for (int i = 0; i < invalid.Length; i++)
        {
            int index = 37 + i * 101;
            dirty[index] = invalid[i];
            clean[index] = 0;
        }
        var settings = new StereoImageSettings(true, .9, 400, crossfeedDelayMicroseconds: 600);

        new StereoImageProcessor(Rate, settings).Process(clean);
        new StereoImageProcessor(Rate, settings).Process(dirty);

        Assert.Equal(clean, dirty);
        Assert.All(dirty, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void BlocksAreContinuousAndResetClearsTheDelayLine()
    {
        const int frames = 4096;
        float[] input = RandomStereo(frames, 43);
        var processor = new StereoImageProcessor(44100, new StereoImageSettings(true, .7, 500, crossfeedDelayMicroseconds: 450));
        Assert.Equal(20, processor.CrossfeedDelayFrames);
        float[] reference = (float[])input.Clone();
        processor.Process(reference);

        foreach (int block in new[] { 1, 7, 19, 20, 21, 333, 480, frames })
        {
            processor.Reset();
            float[] split = (float[])input.Clone();
            for (int start = 0; start < frames; start += block)
            {
                int count = Math.Min(block, frames - start);
                processor.Process(split.AsSpan(start * 2, count * 2));
            }
            Assert.Equal(reference, split);
        }

        // Depois do Reset, silêncio sai como zero exato: nada do conteúdo anterior fica na linha.
        processor.Reset();
        float[] silence = new float[256 * 2];
        processor.Process(silence);
        Assert.All(silence, sample => Assert.Equal(0, BitConverter.SingleToInt32Bits(sample)));
    }

    // Medição exata de alocação em subprocesso (AllocationIsolation), como os demais ensaios exatos.
    [Fact]
    public Task ProcessAndResetAllocateNothingWithDelay() =>
        AllocationIsolation.Run<StereoImageCrossfeedDelayTests>(MeasureAllocation, TestContext.Current.CancellationToken);

    private static void MeasureAllocation()
    {
        float[] block = RandomStereo(4096, 53);
        var processor = new StereoImageProcessor(48000, new StereoImageSettings(true, 1, 700, crossfeedDelayMicroseconds: 700));

        processor.Process((float[])block.Clone());
        float[] work = (float[])block.Clone();
        long before = GC.GetAllocatedBytesForCurrentThread();
        processor.Process(work);
        processor.Reset();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
    }

    private static float[] RandomStereo(int frames, int seed)
    {
        var random = new Random(seed);
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < pcm.Length; n++) pcm[n] = (float)(random.NextDouble() * 2 - 1);
        return pcm;
    }
}
