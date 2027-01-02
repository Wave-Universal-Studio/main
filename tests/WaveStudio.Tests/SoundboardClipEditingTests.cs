using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Edição não destrutiva dos sons dos pads (F8-I3) com PCM sintético.
public sealed class SoundboardClipEditingTests
{
    private const int Rate = 48000;

    [Fact]
    public void SpeedChangesLengthAndPitchTogetherWithoutAliasing()
    {
        var level = Mono([.. Enumerable.Repeat(.5f, 4800)]);
        Assert.Same(level, SoundboardClipEditing.ChangeSpeed(level, 100));
        var fast = SoundboardClipEditing.ChangeSpeed(level, 200)!;
        Assert.Equal(2400, fast.Frames);
        Assert.All(Samples(fast)[100..^100], sample => Assert.Equal(.5f, sample, 1e-4f));
        var slow = SoundboardClipEditing.ChangeSpeed(level, 50)!;
        Assert.Equal(9600, slow.Frames);
        Assert.All(Samples(slow)[100..^100], sample => Assert.Equal(.5f, sample, 1e-4f));
        Assert.Equal(3841, SoundboardClipEditing.ChangeSpeed(Mono(new float[4801]), 125)!.Frames);

        // 440 Hz a 200% vira 880 Hz: em meio segundo, 440 cruzamentos de subida.
        var doubled = Samples(SoundboardClipEditing.ChangeSpeed(Sine(440, Rate), 200)!);
        Assert.InRange(RisingCrossings(doubled), 438, 442);
        // 15 kHz acelerado 2x passaria de Nyquist: o filtro remove em vez de criar outra frequência.
        var filtered = Samples(SoundboardClipEditing.ChangeSpeed(Sine(15_000, Rate), 200)!);
        Assert.All(filtered[200..^200], sample => Assert.InRange(sample, -.02f, .02f));

        // Cada canal continua no seu lugar.
        var stereo = new SoundboardClip([.. Enumerable.Range(0, 2000).SelectMany(_ => new[] { .25f, -.5f })], Rate, 2);
        var changed = Samples(SoundboardClipEditing.ChangeSpeed(stereo, 150)!);
        Assert.Equal(.25f, changed[1000], 1e-4f);
        Assert.Equal(-.5f, changed[1001], 1e-4f);

        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ChangeSpeed(level, 49));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ChangeSpeed(level, 201));
        // 301 s a 50% passariam dos 600 s de um pad.
        Assert.Null(SoundboardClipEditing.ChangeSpeed(new SoundboardClip(new float[301 * 8000], 8000, 1), 50));
    }

    [Fact]
    public void PitchShiftsTheToneAndKeepsTheLength()
    {
        var clip = Sine(440, Rate);
        Assert.Same(clip, SoundboardClipEditing.ShiftPitch(clip, 0));

        var up = SoundboardClipEditing.ShiftPitch(clip, 12);

        Assert.Equal(clip.Frames, up.Frames);
        Assert.Equal(Rate, up.SampleRate);
        var shifted = Samples(up);
        Assert.True(BandEnergy(shifted, 880) > 10 * BandEnergy(shifted, 440));
        var down = Samples(SoundboardClipEditing.ShiftPitch(clip, -12));
        Assert.True(BandEnergy(down, 220) > 10 * BandEnergy(down, 440));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ShiftPitch(clip, 13));
        Assert.Throws<NotSupportedException>(() => SoundboardClipEditing.ShiftPitch(Sine(440, 96_000), 1));
    }

    private static SoundboardClip Sine(double hertz, int rate) =>
        new([.. Enumerable.Range(0, rate).Select(n => (float)(.5 * Math.Sin(2 * Math.PI * hertz * n / rate)))], rate, 1);

    private static int RisingCrossings(float[] samples) =>
        Enumerable.Range(1, samples.Length - 1).Count(n => samples[n - 1] < 0 && samples[n] >= 0);

    // Energia ao redor de uma frequência; a troca entre as leituras do pitch espalha o tom em bandas laterais.
    private static double BandEnergy(float[] samples, int center)
    {
        double total = 0;
        for (int hertz = center - 60; hertz <= center + 60; hertz++)
        {
            double real = 0, imaginary = 0;
            for (int n = 0; n < samples.Length; n++)
            {
                double angle = 2 * Math.PI * hertz * n / Rate;
                real += samples[n] * Math.Cos(angle);
                imaginary += samples[n] * Math.Sin(angle);
            }
            total += real * real + imaginary * imaginary;
        }
        return total;
    }

    [Fact]
    public void PeakIsTheLargestAbsoluteSample()
    {
        Assert.Equal(.6f, SoundboardClipEditing.Peak(Mono(.1f, -.6f, .3f)));
        Assert.Equal(0f, SoundboardClipEditing.Peak(Mono(0, 0)));
        Assert.Throws<ArgumentNullException>(() => SoundboardClipEditing.Peak(null!));
    }

    [Fact]
    public void TrimKeepsTheRequestedFramesAndLeavesTheOriginalUntouched()
    {
        var clip = new SoundboardClip([.1f, -.1f, .2f, -.2f, .3f, -.3f, .4f, -.4f], Rate, 2);

        var trimmed = SoundboardClipEditing.Trim(clip, 1, 2);

        Assert.Equal(2, trimmed.Frames);
        Assert.Equal(2, trimmed.Channels);
        Assert.Equal(Rate, trimmed.SampleRate);
        Assert.Equal(new[] { .2f, -.2f, .3f, -.3f }, Samples(trimmed));
        Assert.Equal(new[] { .1f, -.1f, .2f, -.2f, .3f, -.3f, .4f, -.4f }, Samples(clip));
        Assert.Equal(new[] { .4f, -.4f }, Samples(SoundboardClipEditing.Trim(clip, 3, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.Trim(clip, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.Trim(clip, 4, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.Trim(clip, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.Trim(clip, 2, 3));
        Assert.Throws<ArgumentNullException>(() => SoundboardClipEditing.Trim(null!, 0, 1));
    }

    [Fact]
    public void FadesStartAndEndInSilenceWithoutOverlapping()
    {
        var clip = Mono(.8f, .8f, .8f, .8f, .8f, .8f, .8f, .8f, .8f, .8f);

        var faded = SoundboardClipEditing.ApplyFades(clip, 4, 3);

        float[] expected = [0, .2f, .4f, .6f, .8f, .8f, .8f, .8f * 2 / 3, .8f / 3, 0];
        var actual = Samples(faded);
        for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], actual[i], 1e-6f);
        Assert.All(Samples(clip), sample => Assert.Equal(.8f, sample));

        var stereo = new SoundboardClip([.8f, -.8f, .8f, -.8f, .8f, -.8f], Rate, 2);
        Assert.Equal(new[] { 0f, -0f, .4f, -.4f, .8f, -.8f }, Samples(SoundboardClipEditing.ApplyFades(stereo, 2, 0)));
        Assert.Equal(Samples(clip), Samples(SoundboardClipEditing.ApplyFades(clip, 0, 0)));
        Assert.Equal(0f, Samples(SoundboardClipEditing.ApplyFades(clip, 10, 0))[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ApplyFades(clip, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ApplyFades(clip, 11, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ApplyFades(clip, 6, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.ApplyFades(clip, 0, -1));
    }

    [Fact]
    public void NormalizePeakReachesTheTargetAndKeepsSilenceUnchanged()
    {
        var clip = Mono(.25f, -.5f);

        Assert.Equal(new[] { .5f, -1f }, Samples(SoundboardClipEditing.NormalizePeak(clip, 0)));

        var quieter = SoundboardClipEditing.NormalizePeak(clip, -6);
        float target = (float)Math.Pow(10, -6d / 20);
        Assert.Equal(target, SoundboardClipEditing.Peak(quieter), 1e-6f);
        Assert.True(SoundboardClipEditing.Peak(quieter) <= target);
        Assert.Equal(target / 2, Samples(quieter)[0], 1e-6f);
        Assert.Equal(new[] { .25f, -.5f }, Samples(clip));

        var silent = Mono(0, 0, 0);
        Assert.Same(silent, SoundboardClipEditing.NormalizePeak(silent));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.NormalizePeak(clip, .5));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.NormalizePeak(clip, -25));
        Assert.Throws<ArgumentOutOfRangeException>(() => SoundboardClipEditing.NormalizePeak(clip, double.NaN));
    }

    [Fact]
    public void EditedClipPlaysThroughTheEngine()
    {
        var edited = SoundboardClipEditing.NormalizePeak(SoundboardClipEditing.Trim(Mono(.1f, .2f, .4f, .1f), 1, 2), 0);
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(edited));
        engine.Press(0);
        float[] block = new float[3];

        engine.Render(block);

        Assert.Equal(new[] { .5f, 1f, 0f }, block);
    }

    private static SoundboardClip Mono(params float[] values) => new(values, Rate, 1);

    private static float[] Samples(SoundboardClip clip)
    {
        var samples = new float[clip.SampleCount];
        clip.CopySamples(samples);
        return samples;
    }
}
