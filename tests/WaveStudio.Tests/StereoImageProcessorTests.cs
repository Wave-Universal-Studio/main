using System.Numerics;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Imagem estéreo de reprodução (F10-I2): troca L/R, crossfeed e mono com PCM sintético, sem
// dispositivo, rota ou arquivo.
public sealed class StereoImageProcessorTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        var off = StereoImageSettings.Off;
        Assert.False(off.SwapChannels);
        Assert.False(off.Mono);
        Assert.Equal(0d, off.CrossfeedLevel);
        Assert.Equal(700d, off.CrossfeedCutoffHz);
        Assert.False(off.HasCrossfeed);
        Assert.False(off.IsActive);
        Assert.False(new StereoImageSettings(crossfeedCutoffHz: 2000).IsActive);

        Assert.True(new StereoImageSettings(swapChannels: true).IsActive);
        Assert.True(new StereoImageSettings(mono: true).IsActive);
        var crossfeed = new StereoImageSettings(crossfeedLevel: .5);
        Assert.True(crossfeed.IsActive);
        Assert.True(crossfeed.HasCrossfeed);
        Assert.False(new StereoImageSettings(crossfeedLevel: .5, mono: true).HasCrossfeed);

        var lowest = new StereoImageSettings(crossfeedLevel: 0, crossfeedCutoffHz: 300);
        Assert.Equal(300d, lowest.CrossfeedCutoffHz);
        var highest = new StereoImageSettings(crossfeedLevel: 1, crossfeedCutoffHz: 2000);
        Assert.Equal(1d, highest.CrossfeedLevel);
        Assert.Equal(2000d, highest.CrossfeedCutoffHz);

        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedLevel: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedLevel: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedLevel: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedCutoffHz: 299.9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedCutoffHz: 2000.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoImageSettings(crossfeedCutoffHz: double.PositiveInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        Assert.Throws<ArgumentNullException>(() => new StereoImageProcessor(Rate, null!));
        Assert.Throws<NotSupportedException>(() => new StereoImageProcessor(96000, StereoImageSettings.Off));
        Assert.Throws<NotSupportedException>(() => new StereoImageProcessor(32000, StereoImageSettings.Off));

        var processor = new StereoImageProcessor(Rate, new StereoImageSettings(crossfeedLevel: .5));
        Assert.Throws<ArgumentException>(() => processor.Process(new float[3]));
        processor.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate)
    {
        foreach (var settings in new[] { StereoImageSettings.Off, new StereoImageSettings(crossfeedLevel: 0, crossfeedCutoffHz: 2000) })
        {
            var processor = new StereoImageProcessor(rate, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            processor.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Fact]
    public void SwapExchangesTheChannelsBitForBit()
    {
        var processor = new StereoImageProcessor(Rate, new StereoImageSettings(swapChannels: true));
        float[] pcm = [-0f, .5f, 1.25f, -.3f, float.NaN, .7f, float.NegativeInfinity, -2e12f];

        processor.Process(pcm);

        Assert.Equal(new[] { .5f, -0f, -.3f, 1.25f, .7f, 0, 0, 0 }, pcm);
        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[1]));
        Assert.Equal(BitConverter.SingleToInt32Bits(0f), BitConverter.SingleToInt32Bits(pcm[5]));
    }

    [Fact]
    public void MonoAveragesTheChannelsAndCancelsAntiPhase()
    {
        var processor = new StereoImageProcessor(Rate, new StereoImageSettings(mono: true));
        float[] input = [.3f, .1f, .5f, -.5f, 1f, 1f, -.8f, .2f, float.NaN, .6f];
        float[] pcm = (float[])input.Clone();

        processor.Process(pcm);

        for (int frame = 0; frame < 5; frame++)
        {
            float left = float.IsNaN(input[frame * 2]) ? 0 : input[frame * 2];
            float expected = (float)(.5 * left + .5 * input[frame * 2 + 1]);
            Assert.Equal(expected, pcm[frame * 2]);
            Assert.Equal(expected, pcm[frame * 2 + 1]);
        }
        Assert.Equal(.2f, pcm[0], 1e-7f);
        // Antifase some na soma mono, como em qualquer mono; fundo de escala em fase continua 1.
        Assert.Equal(0f, pcm[2]);
        Assert.Equal(1f, pcm[4]);
        Assert.Equal(.3f, pcm[8], 1e-7f);
    }

    [Fact]
    public void MonoIgnoresSwapAndCrossfeed()
    {
        const int frames = 2048;
        float[] input = RandomStereo(frames, 5);
        float[] plain = (float[])input.Clone();
        new StereoImageProcessor(Rate, new StereoImageSettings(mono: true)).Process(plain);

        foreach (var settings in new[]
        {
            new StereoImageSettings(swapChannels: true, mono: true),
            new StereoImageSettings(crossfeedLevel: 1, crossfeedCutoffHz: 300, mono: true),
            new StereoImageSettings(swapChannels: true, crossfeedLevel: .4, mono: true)
        })
        {
            float[] pcm = (float[])input.Clone();
            new StereoImageProcessor(Rate, settings).Process(pcm);
            Assert.Equal(plain, pcm);
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void CoefficientAndGainsFollowTheSettings(int rate)
    {
        var processor = new StereoImageProcessor(rate, new StereoImageSettings(crossfeedLevel: .6, crossfeedCutoffHz: 650));

        Assert.Equal(1 - Math.Exp(-2 * Math.PI * 650 / rate), processor.CrossfeedCoefficient, 1e-15);
        Assert.Equal(1 / 1.6, processor.DirectGain, 1e-15);
        Assert.Equal(.6 / 1.6, processor.CrossGain, 1e-15);
        Assert.Equal(1, processor.DirectGain + processor.CrossGain, 1e-15);
    }

    [Fact]
    public void CrossfeedMatchesTheDoublePrecisionReference()
    {
        // Cada saída é (direto + nível·passa-baixas do oposto) / (1 + nível), com a troca L/R
        // feita antes, contra uma referência em double escrita aqui, independente da classe.
        const int frames = 4096;
        float[] input = RandomStereo(frames, 11);
        foreach (var (swap, level, cutoff, rate) in new[]
        {
            (false, .5, 700d, 48000),
            (true, 1d, 300d, 44100),
            (false, .25, 2000d, 44100),
            (true, .8, 1200d, 48000)
        })
        {
            float[] pcm = (float[])input.Clone();
            new StereoImageProcessor(rate, new StereoImageSettings(swap, level, cutoff)).Process(pcm);

            double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
            double leftState = 0, rightState = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                double left = input[frame * 2 + (swap ? 1 : 0)];
                double right = input[frame * 2 + (swap ? 0 : 1)];
                leftState += a * (left - leftState);
                rightState += a * (right - rightState);
                Assert.Equal((left + level * rightState) / (1 + level), pcm[frame * 2], 1e-6);
                Assert.Equal((right + level * leftState) / (1 + level), pcm[frame * 2 + 1], 1e-6);
            }
        }
    }

    [Theory]
    // Seno só na esquerda, direita em silêncio: em regime, a direita recebe o tom com ganho
    // nível/(1 + nível)·H, em que H = a / (1 − (1 − a)·e^(−jω)) é o passa-baixas exponencial
    // (forma fechada). Graves cruzam quase inteiros; agudos bem acima do corte quase não cruzam.
    [InlineData(48000, 700d, .5, 100d, .329986)]
    [InlineData(44100, 300d, 1d, 1000d, .143796)]
    [InlineData(48000, 2000d, .3, 5000d, .087249)]
    [InlineData(44100, 700d, 1d, 700d, .353700)]
    public void CrossfeedSteadyStateFollowsTheOnePoleResponse(int rate, double cutoff, double level, double toneHz, double expectedCrossGain)
    {
        const int frames = 8000;
        const double amplitude = .8;
        double omega = 2 * Math.PI * toneHz / rate;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++) pcm[n * 2] = (float)(amplitude * Math.Sin(omega * n));
        float[] input = (float[])pcm.Clone();

        new StereoImageProcessor(rate, new StereoImageSettings(crossfeedLevel: level, crossfeedCutoffHz: cutoff)).Process(pcm);

        double a = 1 - Math.Exp(-2 * Math.PI * cutoff / rate);
        Complex lowPass = a / (1 - (1 - a) * Complex.Exp(new Complex(0, -omega)));
        Complex response = level / (1 + level) * lowPass;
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
    public void OutputPeakNeverExceedsTheLargestInputPeak()
    {
        // Direto e cruzado formam uma combinação convexa e o passa-baixas exponencial nunca
        // passa do maior valor já recebido: o pico da saída fica limitado ao da entrada.
        const int frames = 20000;
        float[] noise = RandomStereo(frames, 21);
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
            new StereoImageSettings(crossfeedLevel: 1, crossfeedCutoffHz: 2000),
            new StereoImageSettings(true, 1, 300),
            new StereoImageSettings(crossfeedLevel: .5)
        })
        {
            foreach (float[] input in new[] { noise, square, inPhase })
            {
                float peak = input.Max(sample => MathF.Abs(sample));
                float[] pcm = (float[])input.Clone();
                new StereoImageProcessor(Rate, settings).Process(pcm);
                Assert.All(pcm, sample => Assert.True(Math.Abs(sample) <= peak + 1e-6f));
            }

            // Fundo de escala em fase nos dois canais converge para exatamente ±1.
            float[] steady = (float[])inPhase.Clone();
            new StereoImageProcessor(Rate, settings).Process(steady);
            Assert.Equal(1f, steady[^2], 1e-6f);
            Assert.Equal(1f, steady[^1], 1e-6f);
        }
    }

    [Fact]
    public void InvalidSamplesBecomeSilenceAlsoInTheCrossfeedState()
    {
        const int frames = 1024;
        float[] clean = RandomStereo(frames, 31);
        float[] dirty = (float[])clean.Clone();
        float[] invalid = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, 2e12f];
        for (int i = 0; i < invalid.Length; i++)
        {
            int index = 37 + i * 101;
            dirty[index] = invalid[i];
            clean[index] = 0;
        }
        var settings = new StereoImageSettings(true, .9, 400);

        new StereoImageProcessor(Rate, settings).Process(clean);
        new StereoImageProcessor(Rate, settings).Process(dirty);

        Assert.Equal(clean, dirty);
        Assert.All(dirty, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void BlocksAreContinuousAndResetRestartsTheState()
    {
        const int frames = 4096;
        float[] input = RandomStereo(frames, 41);
        var processor = new StereoImageProcessor(44100, new StereoImageSettings(true, .7, 500));
        float[] reference = (float[])input.Clone();
        processor.Process(reference);

        foreach (int block in new[] { 1, 333, 480, frames })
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
    }

    private static float[] RandomStereo(int frames, int seed)
    {
        var random = new Random(seed);
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < pcm.Length; n++) pcm[n] = (float)(random.NextDouble() * 2 - 1);
        return pcm;
    }
}
