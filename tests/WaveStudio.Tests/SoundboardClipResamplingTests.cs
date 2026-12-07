using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Conversão de taxa do som inteiro dos pads (F8-I2b) com PCM sintético.
public sealed class SoundboardClipResamplingTests
{
    // Quadros de saída ignorados em cada ponta, onde o filtro enxerga o silêncio de antes e depois do som.
    private const int Edge = 200;

    // Tolerância do seno depois de descontar o atraso. Uma simulação do mesmo filtro (coeficientes
    // float, soma em double) mediu erro de até 4e-7 com o desconto correto; ignorar o desvio residual
    // de 0,075 quadro em 44,1→48 já dá 4,9e-3, e errar o desconto em um quadro dá mais de 6e-2.
    private const double SineTolerance = 1e-4;

    [Fact]
    public void SameRateReturnsTheSameImmutableClip()
    {
        var clip = new SoundboardClip(new float[] { .1f, .2f, .3f }, 22050, 3);

        Assert.Same(clip, SoundboardClipResampling.ConvertRate(clip, 22050));
    }

    [Theory]
    [InlineData(44100, 48000)]
    [InlineData(48000, 44100)]
    [InlineData(96000, 48000)]
    public void StereoSinesKeepAmplitudeAndTimingAfterTheFilterDelayIsRemoved(int source, int target)
    {
        int frames = source / 5;
        var input = new float[frames * 2];
        for (int frame = 0; frame < frames; frame++)
        {
            input[frame * 2] = (float)(.5 * Math.Sin(2 * Math.PI * 1000 * frame / source));
            input[frame * 2 + 1] = (float)(.25 * Math.Sin(2 * Math.PI * 3000 * frame / source));
        }
        var clip = new SoundboardClip(input, source, 2);

        var converted = SoundboardClipResampling.ConvertRate(clip, target);

        Assert.Equal(target, converted.SampleRate);
        Assert.Equal(2, converted.Channels);
        Assert.Equal(target / 5, converted.Frames);
        Assert.Equal(input, Samples(clip));

        // Cálculo independente do desvio residual: atraso exato do filtro em quadros de saída
        // menos o número inteiro de quadros descartados.
        double exactDelay = NominalResampler.Radius * (double)target / source;
        double residual = Math.Round(exactDelay, MidpointRounding.AwayFromZero) - exactDelay;
        Assert.InRange(Math.Abs(residual), 0, .5);
        Assert.Equal(residual, SoundboardClipResampling.AlignmentErrorFrames(source, target), 9);

        var output = Samples(converted);
        double worst = 0;
        for (int frame = Edge; frame < converted.Frames - Edge; frame++)
        {
            double time = (frame + residual) / target;
            worst = Math.Max(worst, Math.Abs(output[frame * 2] - .5 * Math.Sin(2 * Math.PI * 1000 * time)));
            worst = Math.Max(worst, Math.Abs(output[frame * 2 + 1] - .25 * Math.Sin(2 * Math.PI * 3000 * time)));
        }
        Assert.True(worst <= SineTolerance, $"{source}→{target}: erro máximo {worst:E3}");
    }

    [Theory]
    [InlineData(44100, 48000)]
    [InlineData(48000, 44100)]
    [InlineData(96000, 48000)]
    public void ConstantLevelIsPreservedInsideTheClip(int source, int target)
    {
        var clip = new SoundboardClip(Enumerable.Repeat(.25f, source / 10).ToArray(), source, 1);

        var output = Samples(SoundboardClipResampling.ConvertRate(clip, target));

        Assert.Equal(target / 10, output.Length);
        double worst = output[Edge..^Edge].Max(value => Math.Abs(value - .25));
        Assert.InRange(worst, 0, 1e-5);
    }

    [Theory]
    [InlineData(44100, 48000, 2)]
    [InlineData(48000, 44100, 1)]
    [InlineData(96000, 48000, 1)]
    public void ShortAndFullScaleClipsStayFiniteAndWithinTheCeiling(int source, int target, int singleFrameOutput)
    {
        var single = SoundboardClipResampling.ConvertRate(new SoundboardClip(new float[] { .5f }, source, 1), target);
        Assert.Equal(singleFrameOutput, single.Frames);
        Assert.All(Samples(single), value => Assert.True(float.IsFinite(value) && Math.Abs(value) <= .5f));

        // Onda quadrada em fundo de escala: o filtro passa de ±1 (Gibbs) e o som limita no teto.
        int frames = source / 10;
        var square = new float[frames];
        for (int frame = 0; frame < frames; frame++) square[frame] = frame / 10 % 2 == 0 ? 1f : -1f;

        var converted = SoundboardClipResampling.ConvertRate(new SoundboardClip(square, source, 1), target);

        Assert.All(Samples(converted), value => Assert.True(float.IsFinite(value) && Math.Abs(value) <= 1f));
        Assert.Equal(1f, SoundboardClipEditing.Peak(converted));
    }

    [Fact]
    public void UnsupportedRatesAndChannelLayoutsAreRejectedWithoutApproximation()
    {
        var mono = new SoundboardClip(new float[] { .1f, .2f }, 22050, 1);
        var surround = new SoundboardClip(new float[6], 44100, 3);

        Assert.Throws<NotSupportedException>(() => SoundboardClipResampling.ConvertRate(mono, 48000));
        Assert.Throws<NotSupportedException>(() => SoundboardClipResampling.ConvertRate(
            new SoundboardClip(new float[] { .1f }, 48000, 1), 96000));
        Assert.Throws<NotSupportedException>(() => SoundboardClipResampling.ConvertRate(
            new SoundboardClip(new float[] { .1f }, 44100, 1), 96000));
        Assert.Throws<NotSupportedException>(() => SoundboardClipResampling.ConvertRate(surround, 48000));
        Assert.Throws<ArgumentNullException>(() => SoundboardClipResampling.ConvertRate(null!, 48000));
        Assert.Equal(new[] { .1f, .2f }, Samples(mono));
    }

    [Fact]
    public void ConvertedClipPlaysInAnEngineAtTheTargetRate()
    {
        var clip = new SoundboardClip(Enumerable.Repeat(.25f, 4410).ToArray(), 44100, 1);
        var engine = new SoundboardEngine(48000, 2);
        Assert.False(engine.CanPlay(clip));

        var converted = SoundboardClipResampling.ConvertRate(clip, 48000);
        engine.SetPad(0, new SoundboardPad(converted));

        Assert.True(engine.CanPlay(converted));
        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
    }

    private static float[] Samples(SoundboardClip clip)
    {
        var samples = new float[clip.SampleCount];
        clip.CopySamples(samples);
        return samples;
    }
}
