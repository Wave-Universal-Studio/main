using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Largura estéreo por mid/side e inversão de polaridade por canal (F10-I4) com PCM sintético,
// sem dispositivo, rota ou arquivo.
public sealed class StereoWidthProcessorTests
{
    [Fact]
    public void SettingsAreNeutralByDefaultAndValidateTheirRanges()
    {
        var off = StereoWidthSettings.Off;
        Assert.Equal(1d, off.Width);
        Assert.False(off.InvertLeftPolarity);
        Assert.False(off.InvertRightPolarity);
        Assert.True(off.Normalize);
        Assert.False(off.HasWidthChange);
        Assert.False(off.IsActive);
        Assert.False(new StereoWidthSettings(normalize: false).IsActive);

        Assert.True(new StereoWidthSettings(invertLeftPolarity: true).IsActive);
        Assert.False(new StereoWidthSettings(invertLeftPolarity: true).HasWidthChange);
        Assert.True(new StereoWidthSettings(invertRightPolarity: true).IsActive);
        Assert.True(new StereoWidthSettings(0).HasWidthChange);
        Assert.True(new StereoWidthSettings(0).IsActive);
        Assert.True(new StereoWidthSettings(2).IsActive);
        Assert.Equal(0d, new StereoWidthSettings(0).Width);
        Assert.Equal(2d, new StereoWidthSettings(2).Width);
        Assert.Equal(1.37d, new StereoWidthSettings(1.37).Width);

        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoWidthSettings(-.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoWidthSettings(2.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoWidthSettings(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoWidthSettings(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StereoWidthSettings(double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectInvalidInput()
    {
        Assert.Throws<ArgumentNullException>(() => new StereoWidthProcessor(null!));

        var processor = new StereoWidthProcessor(new StereoWidthSettings(1.5));
        Assert.Throws<ArgumentException>(() => processor.Process(new float[3]));
        processor.Process(Span<float>.Empty);
    }

    [Fact]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput()
    {
        foreach (var settings in new[] { StereoWidthSettings.Off, new StereoWidthSettings(normalize: false) })
        {
            var processor = new StereoWidthProcessor(settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            processor.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PolarityInversionAloneNegatesEachSelectedChannelExactly(bool invertLeft, bool invertRight)
    {
        float[] input = RandomStereo(1024, 3);
        input[0] = 1.25f;
        input[1] = -0f;
        float[] pcm = (float[])input.Clone();

        new StereoWidthProcessor(new StereoWidthSettings(invertLeftPolarity: invertLeft, invertRightPolarity: invertRight)).Process(pcm);

        for (int frame = 0; frame < 1024; frame++)
        {
            float left = invertLeft ? -input[frame * 2] : input[frame * 2];
            float right = invertRight ? -input[frame * 2 + 1] : input[frame * 2 + 1];
            Assert.Equal(BitConverter.SingleToInt32Bits(left), BitConverter.SingleToInt32Bits(pcm[frame * 2]));
            Assert.Equal(BitConverter.SingleToInt32Bits(right), BitConverter.SingleToInt32Bits(pcm[frame * 2 + 1]));
        }
    }

    [Fact]
    public void ZeroWidthEqualsTheMonoOfTheStereoImageProcessor()
    {
        const int frames = 2048;
        float[] input = RandomStereo(frames, 5);
        input[0] = .5f;
        input[1] = -.5f;
        float[] mono = (float[])input.Clone();
        new StereoImageProcessor(48000, new StereoImageSettings(mono: true)).Process(mono);

        foreach (bool normalize in new[] { true, false })
        {
            float[] pcm = (float[])input.Clone();
            new StereoWidthProcessor(new StereoWidthSettings(0, normalize: normalize)).Process(pcm);
            Assert.Equal(mono, pcm);
        }
        // Antifase some, como em qualquer mono.
        Assert.Equal(0f, mono[0]);
        Assert.Equal(0f, mono[1]);
    }

    [Theory]
    [InlineData(0d, true, 1d, .5, .5)]
    [InlineData(.5, true, 1d, .75, .25)]
    [InlineData(1.5, true, 1.5, 2.5 / 3, -.5 / 3)]
    [InlineData(2d, true, 2d, .75, -.25)]
    [InlineData(1.5, false, 1d, 1.25, -.25)]
    [InlineData(2d, false, 1d, 1.5, -.5)]
    public void GainsFollowTheWidthAndTheNormalization(double width, bool normalize, double expectedNormalization, double expectedDirect, double expectedCross)
    {
        var processor = new StereoWidthProcessor(new StereoWidthSettings(width, normalize: normalize));

        Assert.Equal(expectedNormalization, processor.NormalizationGain, 1e-15);
        Assert.Equal(expectedDirect, processor.DirectGain, 1e-15);
        Assert.Equal(expectedCross, processor.CrossGain, 1e-15);
        // d + c = 1/g preserva o central; d − c = w/g escala o lateral.
        Assert.Equal(1 / expectedNormalization, processor.DirectGain + processor.CrossGain, 1e-15);
        Assert.Equal(width / expectedNormalization, processor.DirectGain - processor.CrossGain, 1e-15);
        if (normalize)
            Assert.Equal(1, Math.Abs(processor.DirectGain) + Math.Abs(processor.CrossGain), 1e-15);
    }

    [Fact]
    public void ProcessingMatchesTheDoublePrecisionMidSideReference()
    {
        // Referência escrita aqui na forma mid/side, independente da forma direta da classe:
        // polaridade, M = (L + R)/2, S = (L − R)/2, L' = (M + w·S)/g e R' = (M − w·S)/g.
        const int frames = 4096;
        float[] input = RandomStereo(frames, 11);
        foreach (var (width, invertLeft, invertRight, normalize) in new[]
        {
            (0d, false, false, true),
            (.3, true, false, true),
            (1d, true, true, false),
            (1.4, false, true, true),
            (1.8, false, false, false),
            (2d, true, false, true),
            (2d, false, false, false)
        })
        {
            float[] pcm = (float[])input.Clone();
            new StereoWidthProcessor(new StereoWidthSettings(width, invertLeft, invertRight, normalize)).Process(pcm);

            double g = normalize ? Math.Max(1, width) : 1;
            for (int frame = 0; frame < frames; frame++)
            {
                double left = invertLeft ? -input[frame * 2] : input[frame * 2];
                double right = invertRight ? -input[frame * 2 + 1] : input[frame * 2 + 1];
                double mid = (left + right) / 2;
                double side = (left - right) / 2;
                Assert.Equal((mid + width * side) / g, pcm[frame * 2], 1e-6);
                Assert.Equal((mid - width * side) / g, pcm[frame * 2 + 1], 1e-6);
            }
        }
    }

    [Theory]
    // Um tom só no central (L = R) e outro só no lateral (L = −R), em frequências diferentes:
    // na saída, o central sai com ganho 1/g e o lateral com w/g, sem vazar um para o outro.
    [InlineData(0d, true)]
    [InlineData(.5, true)]
    [InlineData(1.5, true)]
    [InlineData(2d, true)]
    [InlineData(2d, false)]
    public void MidAndSideAreScaledIndependently(double width, bool normalize)
    {
        const int frames = 4800;
        const double midAmplitude = .4, sideAmplitude = .3;
        float[] pcm = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            double mid = midAmplitude * Math.Sin(2 * Math.PI * 300 * n / 48000);
            double side = sideAmplitude * Math.Sin(2 * Math.PI * 1100 * n / 48000);
            pcm[n * 2] = (float)(mid + side);
            pcm[n * 2 + 1] = (float)(mid - side);
        }
        float[] input = (float[])pcm.Clone();

        new StereoWidthProcessor(new StereoWidthSettings(width, normalize: normalize)).Process(pcm);

        double g = normalize ? Math.Max(1, width) : 1;
        for (int n = 0; n < frames; n++)
        {
            double inMid = (input[n * 2] + (double)input[n * 2 + 1]) / 2;
            double inSide = (input[n * 2] - (double)input[n * 2 + 1]) / 2;
            double outMid = (pcm[n * 2] + (double)pcm[n * 2 + 1]) / 2;
            double outSide = (pcm[n * 2] - (double)pcm[n * 2 + 1]) / 2;
            Assert.Equal(inMid / g, outMid, 1e-6);
            Assert.Equal(width * inSide / g, outSide, 1e-6);
        }
    }

    [Fact]
    public void NormalizedOutputNeverExceedsTheFramePeak()
    {
        // Com normalização, |d| + |c| = 1: cada quadro de saída fica limitado ao maior valor
        // absoluto entre os dois canais do mesmo quadro, inclusive em antifase e num canal só.
        const int frames = 20000;
        float[] noise = RandomStereo(frames, 21);
        float[] antiPhase = new float[frames * 2];
        float[] leftOnly = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            float level = (n / 60) % 2 == 0 ? 1f : -1f;
            antiPhase[n * 2] = level;
            antiPhase[n * 2 + 1] = -level;
            leftOnly[n * 2] = level;
        }

        foreach (var settings in new[]
        {
            new StereoWidthSettings(2),
            new StereoWidthSettings(1.6, invertLeftPolarity: true),
            new StereoWidthSettings(.4, invertRightPolarity: true),
            new StereoWidthSettings(0)
        })
        {
            foreach (float[] input in new[] { noise, antiPhase, leftOnly })
            {
                float[] pcm = (float[])input.Clone();
                new StereoWidthProcessor(settings).Process(pcm);
                for (int frame = 0; frame < frames; frame++)
                {
                    float peak = MathF.Max(MathF.Abs(input[frame * 2]), MathF.Abs(input[frame * 2 + 1]));
                    Assert.True(MathF.Abs(pcm[frame * 2]) <= peak + 1e-6f);
                    Assert.True(MathF.Abs(pcm[frame * 2 + 1]) <= peak + 1e-6f);
                }
            }
        }

        // Fundo de escala só no lateral com largura 2 continua em ±1 com normalização.
        float[] normalized = (float[])antiPhase.Clone();
        new StereoWidthProcessor(new StereoWidthSettings(2)).Process(normalized);
        Assert.Equal(1f, normalized[0]);
        Assert.Equal(-1f, normalized[1]);
    }

    [Fact]
    public void WithoutNormalizationTheExpandedSideIsNotLimited()
    {
        // Documenta o limite: sem normalização, largura 2 dobra o lateral e passa de ±1; o teto
        // fica para a ligação futura. O central (L = R) continua inalterado.
        float[] pcm = [1f, -1f, -.5f, .5f, .7f, .7f];

        new StereoWidthProcessor(new StereoWidthSettings(2, normalize: false)).Process(pcm);

        Assert.Equal(new[] { 2f, -2f, -1f, 1f, .7f, .7f }, pcm);
    }

    [Fact]
    public void InvalidSamplesBecomeSilenceBeforeTheMatrix()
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
        var settings = new StereoWidthSettings(1.7, invertLeftPolarity: true);

        new StereoWidthProcessor(settings).Process(clean);
        new StereoWidthProcessor(settings).Process(dirty);

        Assert.Equal(clean, dirty);
        Assert.All(dirty, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void BlocksOfAnySizeGiveTheSameResult()
    {
        // Sem estado entre quadros: dividir o sinal em blocos não muda nada.
        const int frames = 4096;
        float[] input = RandomStereo(frames, 41);
        var processor = new StereoWidthProcessor(new StereoWidthSettings(1.3, invertRightPolarity: true, normalize: false));
        float[] reference = (float[])input.Clone();
        processor.Process(reference);

        foreach (int block in new[] { 1, 333, 480, frames })
        {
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
