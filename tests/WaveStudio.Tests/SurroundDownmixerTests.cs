using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Downmix 5.1/7.1 → estéreo (F10-I1) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class SurroundDownmixerTests
{
    private static readonly double Minus3Db = 1 / Math.Sqrt(2);

    [Fact]
    public void SettingsFollowTheItuDefaultsAndValidateTheirRanges()
    {
        var defaults = SurroundDownmixSettings.Default;
        Assert.Equal(Minus3Db, defaults.CenterLevel);
        Assert.Equal(Minus3Db, defaults.SurroundLevel);
        Assert.Equal(0d, defaults.LfeLevel);
        Assert.True(defaults.Normalize);
        Assert.Equal(Minus3Db, SurroundDownmixSettings.MinusThreeDecibels);

        var custom = new SurroundDownmixSettings(0, 1, 1, false);
        Assert.Equal(0d, custom.CenterLevel);
        Assert.Equal(1d, custom.SurroundLevel);
        Assert.Equal(1d, custom.LfeLevel);
        Assert.False(custom.Normalize);

        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(centerLevel: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(centerLevel: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(centerLevel: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(surroundLevel: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(surroundLevel: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(lfeLevel: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurroundDownmixSettings(lfeLevel: double.NaN));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        Assert.Throws<ArgumentNullException>(() => new SurroundDownmixer(SurroundLayout.Surround51, null!));
        Assert.Throws<NotSupportedException>(() => new SurroundDownmixer((SurroundLayout)2, SurroundDownmixSettings.Default));
        Assert.Throws<NotSupportedException>(() => new SurroundDownmixer((SurroundLayout)7, SurroundDownmixSettings.Default));
        Assert.Throws<NotSupportedException>(() => new SurroundDownmixer(0, SurroundDownmixSettings.Default));

        var six = new SurroundDownmixer(SurroundLayout.Surround51, SurroundDownmixSettings.Default);
        Assert.Equal(SurroundLayout.Surround51, six.Layout);
        Assert.Equal(6, six.InputChannels);
        var eight = new SurroundDownmixer(SurroundLayout.Surround71, SurroundDownmixSettings.Default);
        Assert.Equal(SurroundLayout.Surround71, eight.Layout);
        Assert.Equal(8, eight.InputChannels);

        Assert.Throws<ArgumentException>(() => six.Process(new float[7], new float[2]));
        Assert.Throws<ArgumentException>(() => six.Process(new float[12], new float[2]));
        Assert.Throws<ArgumentException>(() => six.Process(new float[12], new float[6]));
        Assert.Throws<ArgumentException>(() => eight.Process(new float[6], new float[2]));
        six.Process(ReadOnlySpan<float>.Empty, Span<float>.Empty);
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51)]
    [InlineData(SurroundLayout.Surround71)]
    public void DefaultWeightsFollowTheItuMatrixNormalizedByTheSideSum(SurroundLayout layout)
    {
        var downmixer = new SurroundDownmixer(layout, SurroundDownmixSettings.Default);
        (double[] left, double[] right) = ExpectedWeights(layout, Minus3Db, Minus3Db, 0, true);

        for (int channel = 0; channel < downmixer.InputChannels; channel++)
        {
            Assert.Equal((float)left[channel], downmixer.LeftWeight(channel));
            Assert.Equal((float)right[channel], downmixer.RightWeight(channel));
        }

        // Soma por lado: 1 + 2·(1/√2) = 2,414 no 5.1 e 1 + 3·(1/√2) = 3,121 no 7.1.
        double sum = layout == SurroundLayout.Surround51 ? 1 + 2 * Minus3Db : 1 + 3 * Minus3Db;
        Assert.Equal(1 / sum, downmixer.LeftWeight(0), 1e-7);
        Assert.Equal(Minus3Db / sum, downmixer.LeftWeight(2), 1e-7);
        Assert.Equal(downmixer.LeftWeight(2), downmixer.RightWeight(2));
        Assert.Equal(0f, downmixer.LeftWeight(3));
        Assert.Equal(0f, downmixer.RightWeight(3));
        Assert.Equal(1d, Enumerable.Range(0, downmixer.InputChannels).Sum(c => (double)downmixer.LeftWeight(c)), 1e-6);
        Assert.Equal(1d, Enumerable.Range(0, downmixer.InputChannels).Sum(c => (double)downmixer.RightWeight(c)), 1e-6);
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51, true)]
    [InlineData(SurroundLayout.Surround51, false)]
    [InlineData(SurroundLayout.Surround71, true)]
    [InlineData(SurroundLayout.Surround71, false)]
    public void EachChannelReachesOnlyItsOwnSideWithItsWeight(SurroundLayout layout, bool normalize)
    {
        var settings = new SurroundDownmixSettings(.5, .25, .75, normalize);
        var downmixer = new SurroundDownmixer(layout, settings);
        int channels = (int)layout;
        (double[] left, double[] right) = ExpectedWeights(layout, .5, .25, .75, normalize);

        for (int channel = 0; channel < channels; channel++)
        {
            float[] input = new float[channels];
            input[channel] = 1;
            float[] output = new float[2];

            downmixer.Process(input, output);

            Assert.Equal((float)left[channel], output[0]);
            Assert.Equal((float)right[channel], output[1]);
        }

        // Canais de um lado nunca vazam para o outro: SL/BL só à esquerda e SR/BR só à direita.
        for (int channel = 4; channel < channels; channel += 2)
        {
            Assert.True(downmixer.LeftWeight(channel) > 0);
            Assert.Equal(0f, downmixer.RightWeight(channel));
            Assert.Equal(0f, downmixer.LeftWeight(channel + 1));
            Assert.True(downmixer.RightWeight(channel + 1) > 0);
        }
        Assert.Equal(0f, downmixer.RightWeight(0));
        Assert.Equal(0f, downmixer.LeftWeight(1));
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51)]
    [InlineData(SurroundLayout.Surround71)]
    public void NormalizedOutputNeverExceedsTheLargestInputPeak(SurroundLayout layout)
    {
        int channels = (int)layout;
        foreach (var settings in new[]
        {
            SurroundDownmixSettings.Default,
            new SurroundDownmixSettings(1, 1, 1),
            new SurroundDownmixSettings(0, 0, 0)
        })
        {
            var downmixer = new SurroundDownmixer(layout, settings);

            // Todos os canais em fase no fundo de escala: o pior caso soma exatamente ±1.
            foreach (float level in new[] { 1f, -1f })
            {
                float[] full = Enumerable.Repeat(level, channels).ToArray();
                float[] output = new float[2];
                downmixer.Process(full, output);
                Assert.Equal(level, output[0], 1e-6f);
                Assert.Equal(level, output[1], 1e-6f);
            }

            var random = new Random(1234 + channels);
            const int frames = 2048;
            float[] input = new float[frames * channels];
            for (int n = 0; n < input.Length; n++) input[n] = (float)(random.NextDouble() * 2 - 1);
            float[] stereo = new float[frames * 2];

            downmixer.Process(input, stereo);

            for (int frame = 0; frame < frames; frame++)
            {
                float peak = 0;
                for (int channel = 0; channel < channels; channel++)
                    peak = Math.Max(peak, Math.Abs(input[frame * channels + channel]));
                Assert.True(Math.Abs(stereo[frame * 2]) <= peak + 1e-6f);
                Assert.True(Math.Abs(stereo[frame * 2 + 1]) <= peak + 1e-6f);
            }
        }
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51, 0d, 1 + 2 * .70710678118654757)]
    [InlineData(SurroundLayout.Surround71, 0d, 1 + 3 * .70710678118654757)]
    [InlineData(SurroundLayout.Surround51, 1d, 2 + 2 * .70710678118654757)]
    [InlineData(SurroundLayout.Surround71, 1d, 2 + 3 * .70710678118654757)]
    public void WithoutNormalizationTheCoherentSumIsNotLimited(SurroundLayout layout, double lfe, double expected)
    {
        var downmixer = new SurroundDownmixer(layout, new SurroundDownmixSettings(lfeLevel: lfe, normalize: false));
        float[] input = Enumerable.Repeat(1f, (int)layout).ToArray();
        float[] output = new float[2];

        downmixer.Process(input, output);

        Assert.Equal(expected, output[0], 1e-6);
        Assert.Equal(expected, output[1], 1e-6);
        Assert.True(output[0] > 1);
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51)]
    [InlineData(SurroundLayout.Surround71)]
    public void MixedSignalsMatchTheWeightedSumPerSide(SurroundLayout layout)
    {
        // Tom de 1 kHz no centro, 300 Hz no surround esquerdo e 3 kHz no surround direito,
        // com frontais e LFE em silêncio: cada lado recebe só o que lhe pertence.
        const int rate = 48000;
        const int frames = 4800;
        int channels = (int)layout;
        int leftSurround = channels - 2;
        int rightSurround = channels - 1;
        float[] input = new float[frames * channels];
        for (int frame = 0; frame < frames; frame++)
        {
            input[frame * channels + 2] = (float)(.5 * Math.Sin(2 * Math.PI * 1000 * frame / rate));
            input[frame * channels + leftSurround] = (float)(.5 * Math.Sin(2 * Math.PI * 300 * frame / rate));
            input[frame * channels + rightSurround] = (float)(.5 * Math.Sin(2 * Math.PI * 3000 * frame / rate));
            input[frame * channels + 3] = .9f;
        }
        var downmixer = new SurroundDownmixer(layout, SurroundDownmixSettings.Default);
        float[] output = new float[frames * 2];

        downmixer.Process(input, output);

        double[] left = new double[frames];
        double[] right = new double[frames];
        for (int frame = 0; frame < frames; frame++)
        {
            double center = input[frame * channels + 2] * (double)downmixer.LeftWeight(2);
            double expectedLeft = center + input[frame * channels + leftSurround] * (double)downmixer.LeftWeight(leftSurround);
            double expectedRight = center + input[frame * channels + rightSurround] * (double)downmixer.RightWeight(rightSurround);
            Assert.Equal(expectedLeft, output[frame * 2], 1e-6);
            Assert.Equal(expectedRight, output[frame * 2 + 1], 1e-6);
            left[frame] = output[frame * 2];
            right[frame] = output[frame * 2 + 1];
        }

        // O LFE constante (descartado por padrão) não deixa componente DC.
        Assert.Equal(0, left.Average(), 1e-6);
        Assert.Equal(0, right.Average(), 1e-6);
        Assert.True(Amplitude(left, 300, rate) > .1);
        Assert.True(Amplitude(left, 3000, rate) < 1e-6);
        Assert.True(Amplitude(right, 3000, rate) > .1);
        Assert.True(Amplitude(right, 300, rate) < 1e-6);
        Assert.Equal(Amplitude(left, 1000, rate), Amplitude(right, 1000, rate), 1e-6);
    }

    [Fact]
    public void InvalidSamplesCountAsSilenceWithoutDisturbingTheOthers()
    {
        var downmixer = new SurroundDownmixer(SurroundLayout.Surround51, new SurroundDownmixSettings(normalize: false));
        float[] input =
        [
            .5f, float.NaN, float.PositiveInfinity, .2f, 2e12f, .25f,
            float.NegativeInfinity, -.5f, .1f, float.MaxValue, -.4f, float.NaN
        ];
        float[] output = new float[4];

        downmixer.Process(input, output);

        Assert.Equal(.5, output[0], 1e-6);
        Assert.Equal(.25 * Minus3Db, output[1], 1e-6);
        Assert.Equal(.1 * Minus3Db - .4 * Minus3Db, output[2], 1e-6);
        Assert.Equal(-.5 + .1 * Minus3Db, output[3], 1e-6);
        Assert.All(output, sample => Assert.True(float.IsFinite(sample)));
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51)]
    [InlineData(SurroundLayout.Surround71)]
    public void BlocksAreStatelessAndTheOutputMayReuseTheInputBuffer(SurroundLayout layout)
    {
        int channels = (int)layout;
        const int frames = 1024;
        var random = new Random(77);
        float[] input = new float[frames * channels];
        for (int n = 0; n < input.Length; n++) input[n] = (float)(random.NextDouble() * 2 - 1);
        var downmixer = new SurroundDownmixer(layout, SurroundDownmixSettings.Default);
        float[] reference = new float[frames * 2];
        downmixer.Process(input, reference);

        foreach (int block in new[] { 1, 333, 480 })
        {
            float[] split = new float[frames * 2];
            for (int start = 0; start < frames; start += block)
            {
                int count = Math.Min(block, frames - start);
                downmixer.Process(input.AsSpan(start * channels, count * channels), split.AsSpan(start * 2, count * 2));
            }
            Assert.Equal(reference, split);
        }

        float[] shared = (float[])input.Clone();
        downmixer.Process(shared, shared.AsSpan(0, frames * 2));
        Assert.Equal(reference, shared.AsSpan(0, frames * 2).ToArray());
    }

    private static (double[] Left, double[] Right) ExpectedWeights(
        SurroundLayout layout, double center, double surround, double lfe, bool normalize)
    {
        int channels = (int)layout;
        double[] left = new double[channels];
        double[] right = new double[channels];
        left[0] = 1;
        right[1] = 1;
        left[2] = right[2] = center;
        left[3] = right[3] = lfe;
        // 5.1: SL=4, SR=5. 7.1: BL=4, BR=5, SL=6, SR=7.
        left[4] = surround;
        right[5] = surround;
        if (layout == SurroundLayout.Surround71)
        {
            left[6] = surround;
            right[7] = surround;
        }
        if (normalize)
        {
            // Mesma conta da implementação: multiplica pelo inverso da soma de um lado.
            double scale = 1 / left.Sum();
            for (int channel = 0; channel < channels; channel++)
            {
                left[channel] *= scale;
                right[channel] *= scale;
            }
        }
        return (left, right);
    }

    // Amplitude de uma senoide pela correlação com seno e cosseno (janela de ciclos inteiros).
    private static double Amplitude(double[] signal, double frequency, int rate)
    {
        double sine = 0, cosine = 0;
        for (int n = 0; n < signal.Length; n++)
        {
            double angle = 2 * Math.PI * frequency * n / rate;
            sine += signal[n] * Math.Sin(angle);
            cosine += signal[n] * Math.Cos(angle);
        }
        return 2 * Math.Sqrt(sine * sine + cosine * cosine) / signal.Length;
    }
}
