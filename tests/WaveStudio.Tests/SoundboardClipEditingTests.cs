using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Edição não destrutiva dos sons dos pads (F8-I3) com PCM sintético.
public sealed class SoundboardClipEditingTests
{
    private const int Rate = 48000;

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
