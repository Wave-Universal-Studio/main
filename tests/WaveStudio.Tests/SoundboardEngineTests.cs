using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Núcleo do soundboard (F8-I1) com PCM sintético: nenhum dispositivo, arquivo ou rota.
// A 48 kHz a rampa de 5 ms tem 240 quadros; os valores esperados seguem essa contagem.
public sealed class SoundboardEngineTests
{
    private const int Rate = 48000;
    private const int Ramp = 240;

    [Fact]
    public void ClipCopiesSanitizesAndClampsPcmAndRejectsInvalidInput()
    {
        float[] pcm = [.5f, float.NaN, 2f, float.NegativeInfinity, -3f, -.25f];
        var clip = new SoundboardClip(pcm, Rate, 2);
        pcm[0] = 0;
        var engine = new SoundboardEngine(Rate, 2);
        engine.SetPad(0, new SoundboardPad(clip));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        float[] block = new float[6];
        engine.Render(block);

        Assert.Equal(3, clip.Frames);
        Assert.Equal(2, clip.Channels);
        Assert.Equal(TimeSpan.FromSeconds(3d / Rate), clip.Duration);
        Assert.Equal(new[] { .5f, 0, 1, 0, -1, -.25f }, block);
        Assert.Throws<ArgumentException>(() => new SoundboardClip([], Rate, 1));
        Assert.Throws<ArgumentException>(() => new SoundboardClip(new float[3], Rate, 2));
        Assert.Throws<ArgumentException>(() => new SoundboardClip(new float[8000 * SoundboardClip.MaximumSeconds + 1], 8000, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardClip(new float[2], Rate, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardClip(new float[9], Rate, 9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardClip(new float[2], 4000, 1));
    }

    [Fact]
    public void EngineAndPadRejectInvalidConfiguration()
    {
        var clip = Constant(.5f, 10);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 2, padCount: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 2, padCount: 65));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 2, voiceCapacity: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 2, voiceCapacity: 33));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 2, outputCeilingDb: .1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardEngine(Rate, 2, outputCeilingDb: -25));
        Assert.Throws<ArgumentNullException>(() => new SoundboardPad(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardPad(clip, (SoundboardPlaybackMode)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardPad(clip, volumeDb: .5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardPad(clip, volumeDb: -61));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardPad(clip, volumeDb: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardPad(clip, exclusiveGroup: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SoundboardPad(clip, exclusiveGroup: 65));
    }

    [Fact]
    public void IdleEngineRendersExactSilenceAndIgnoresCommandsOnEmptyPads()
    {
        var engine = new SoundboardEngine(Rate, 2, padCount: 4);
        float[] block = [1, -1, 1, -1];

        var meters = engine.Render(block);

        Assert.All(block, sample => Assert.Equal(0f, sample));
        Assert.Equal(new SoundboardRenderMeters(0, 0, 0), meters);
        Assert.Equal(4, engine.PadCount);
        Assert.Equal(Ramp, engine.RampFrames);
        Assert.Equal(SoundboardPadState.Empty, engine.GetState(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Press(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Release(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Stop(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Pause(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Resume(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.Press(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.GetState(-1));
        Assert.Throws<ArgumentException>(() => engine.Render(new float[3]));
    }

    [Fact]
    public void OneShotPlaysOnceBitExactAndRestartFadesThePreviousVoice()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Mono(.1f, .2f, .3f, .4f)));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(0));
        float[] block = new float[6];
        var meters = engine.Render(block);

        Assert.Equal(new[] { .1f, .2f, .3f, .4f, 0, 0 }, block);
        Assert.Equal(.4f, meters.Peak);
        Assert.Equal(1, meters.PlayingVoices);
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
        Assert.Equal(0, engine.ActiveVoices);

        engine.SetPad(1, new SoundboardPad(Constant(.5f, 1000)));
        engine.Press(1);
        engine.Render(new float[10]);
        Assert.Equal(SoundboardCommandResult.Restarted, engine.Press(1));
        Assert.Equal(2, engine.ActiveVoices);
        float[] restart = new float[Ramp + 1];
        engine.Render(restart);

        Assert.Equal(1f, restart[0]);
        Assert.Equal(.5f + .5f * (Ramp - 1) / Ramp, restart[1], 1e-6f);
        Assert.Equal(.5f + .5f / Ramp, restart[Ramp - 1], 1e-6f);
        Assert.Equal(.5f, restart[Ramp]);
        Assert.Equal(1, engine.ActiveVoices);
    }

    [Fact]
    public void PadVolumeOnlyAttenuates()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Constant(.5f, 10), volumeDb: -6));
        engine.Press(0);
        float[] block = new float[2];

        engine.Render(block);

        float expected = .5f * (float)Math.Pow(10, -6d / 20);
        Assert.Equal(expected, block[0], 1e-6f);
        Assert.Equal(expected, block[1], 1e-6f);
        Assert.Equal(-6, engine.GetPad(0)!.VolumeDb);
    }

    [Fact]
    public void ChannelsAreCopiedFromMonoOrAveragedToMonoAndOtherLayoutsAreRejected()
    {
        var stereo = new SoundboardEngine(Rate, 2);
        stereo.SetPad(0, new SoundboardPad(Mono(.1f, .2f)));
        stereo.Press(0);
        float[] stereoBlock = new float[4];
        stereo.Render(stereoBlock);
        Assert.Equal(new[] { .1f, .1f, .2f, .2f }, stereoBlock);

        var mono = new SoundboardEngine(Rate, 1);
        mono.SetPad(0, new SoundboardPad(new SoundboardClip([.2f, .4f, -.2f, .6f], Rate, 2)));
        mono.Press(0);
        float[] monoBlock = new float[2];
        mono.Render(monoBlock);
        Assert.Equal(.3f, monoBlock[0], 1e-6f);
        Assert.Equal(.2f, monoBlock[1], 1e-6f);

        var surround = new SoundboardEngine(Rate, 6);
        var stereoClip = new SoundboardClip(new float[4], Rate, 2);
        var otherRate = new SoundboardClip(new float[2], 44100, 1);
        Assert.False(surround.CanPlay(stereoClip));
        Assert.False(surround.CanPlay(otherRate));
        Assert.True(surround.CanPlay(new SoundboardClip(new float[2], Rate, 1)));
        Assert.Throws<ArgumentException>(() => surround.SetPad(0, new SoundboardPad(stereoClip)));
        Assert.Throws<ArgumentException>(() => surround.SetPad(0, new SoundboardPad(otherRate)));
        Assert.Equal(SoundboardPadState.Empty, surround.GetState(0));
    }

    [Fact]
    public void LoopRepeatsSeamlesslyUntilPressedAgainAndThenFadesOut()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Mono(.1f, .2f, .3f), SoundboardPlaybackMode.Loop));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        float[] block = new float[7];
        engine.Render(block);
        Assert.Equal(new[] { .1f, .2f, .3f, .1f, .2f, .3f, .1f }, block);

        Assert.Equal(SoundboardCommandResult.Stopped, engine.Press(0));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
        float[] fade = new float[Ramp + 20];
        engine.Render(fade);

        Assert.Equal(.2f, fade[0]);
        Assert.Equal(.3f * (Ramp - 1) / Ramp, fade[1], 1e-6f);
        Assert.Equal(.1f / Ramp, fade[Ramp - 1], 1e-6f);
        Assert.All(fade[Ramp..], sample => Assert.Equal(0f, sample));
        Assert.Equal(0, engine.ActiveVoices);
    }

    [Fact]
    public void HoldPlaysOnlyWhilePressedAndIgnoresKeyRepeat()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Constant(.5f, 1000), SoundboardPlaybackMode.Hold));
        engine.SetPad(1, new SoundboardPad(Mono(.1f, .2f), SoundboardPlaybackMode.Hold));
        engine.SetPad(2, new SoundboardPad(Constant(.5f, 1000)));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Press(0));
        engine.Render(new float[10]);
        Assert.Equal(SoundboardCommandResult.Stopped, engine.Release(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Release(0));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
        float[] fade = new float[Ramp + 1];
        engine.Render(fade);
        Assert.Equal(.5f, fade[0]);
        Assert.Equal(0f, fade[Ramp]);

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(1));
        float[] shortBlock = new float[4];
        engine.Render(shortBlock);
        Assert.Equal(new[] { .1f, .2f, 0, 0 }, shortBlock);
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Release(1));

        engine.Press(2);
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Release(2));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(2));
    }

    [Fact]
    public void ToggleStartsStopsAndEndsNaturally()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Mono(.1f, .2f, .3f), SoundboardPlaybackMode.Toggle));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        float[] block = new float[5];
        engine.Render(block);
        Assert.Equal(new[] { .1f, .2f, .3f, 0, 0 }, block);
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        Assert.Equal(SoundboardCommandResult.Stopped, engine.Press(0));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
    }

    [Fact]
    public void ExclusiveGroupStopsOnlyPadsOfTheSameGroup()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Constant(.1f, 1000), exclusiveGroup: 1));
        engine.SetPad(1, new SoundboardPad(Constant(.1f, 1000), exclusiveGroup: 1));
        engine.SetPad(2, new SoundboardPad(Constant(.1f, 1000)));
        engine.SetPad(3, new SoundboardPad(Constant(.1f, 1000), exclusiveGroup: 2));

        engine.Press(0);
        engine.Press(2);
        engine.Press(3);
        Assert.Equal(SoundboardCommandResult.Started, engine.Press(1));

        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(1));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(2));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(3));
        Assert.Equal(4, engine.ActiveVoices);
        engine.Render(new float[Ramp]);
        Assert.Equal(3, engine.ActiveVoices);
    }

    [Fact]
    public void PauseKeepsPositionAndResumeFadesBackIn()
    {
        float[] ramp = new float[1000];
        for (int i = 0; i < ramp.Length; i++) ramp[i] = i / 1000f;
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(new SoundboardClip(ramp, Rate, 1)));
        engine.Press(0);
        engine.Render(new float[100]);

        Assert.Equal(SoundboardCommandResult.Paused, engine.Pause(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Pause(0));
        Assert.Equal(SoundboardPadState.Paused, engine.GetState(0));
        float[] fade = new float[Ramp];
        engine.Render(fade);
        Assert.Equal(ramp[100], fade[0]);
        Assert.Equal(ramp[100 + Ramp - 1] / Ramp, fade[Ramp - 1], 1e-6f);

        float[] silent = new float[50];
        var meters = engine.Render(silent);
        Assert.All(silent, sample => Assert.Equal(0f, sample));
        Assert.Equal(0, meters.PlayingVoices);
        Assert.Equal(SoundboardPadState.Paused, engine.GetState(0));
        Assert.Equal(1, engine.ActiveVoices);

        Assert.Equal(SoundboardCommandResult.Resumed, engine.Resume(0));
        Assert.Equal(SoundboardCommandResult.Ignored, engine.Resume(0));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(0));
        float[] back = new float[Ramp + 1];
        engine.Render(back);
        int resumeAt = 100 + Ramp;
        Assert.Equal(0f, back[0]);
        Assert.Equal(ramp[resumeAt + 120] * 120 / Ramp, back[120], 1e-6f);
        Assert.Equal(ramp[resumeAt + Ramp], back[Ramp]);

        engine.Pause(0);
        engine.Render(new float[Ramp]);
        Assert.Equal(SoundboardCommandResult.Stopped, engine.Stop(0));
        Assert.Equal(0, engine.ActiveVoices);
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
    }

    [Fact]
    public void VoiceLimitIsReportedAndReleasingVoicesCanBeReused()
    {
        var engine = new SoundboardEngine(Rate, 1, padCount: 4, voiceCapacity: 2);
        for (int pad = 0; pad < 3; pad++) engine.SetPad(pad, new SoundboardPad(Constant(.25f, 1000)));

        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        Assert.Equal(SoundboardCommandResult.Started, engine.Press(1));
        Assert.Equal(SoundboardCommandResult.VoiceLimit, engine.Press(2));
        Assert.Equal(SoundboardCommandResult.VoiceLimit, engine.Press(0));
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(0));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(2));

        engine.Stop(1);
        Assert.Equal(SoundboardCommandResult.Started, engine.Press(2));
        Assert.Equal(2, engine.ActiveVoices);
        Assert.Equal(SoundboardPadState.Playing, engine.GetState(2));

        engine.StopAll();
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(2));
        engine.Render(new float[Ramp]);
        Assert.Equal(0, engine.ActiveVoices);
        float[] after = new float[10];
        engine.Render(after);
        Assert.All(after, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void OutputCeilingLimitsAndCountsClippedSamples()
    {
        var full = new SoundboardEngine(Rate, 1);
        full.SetPad(0, new SoundboardPad(Constant(.8f, 10)));
        full.SetPad(1, new SoundboardPad(Constant(.8f, 10)));
        full.Press(0);
        full.Press(1);
        float[] block = new float[2];
        var meters = full.Render(block);
        Assert.Equal(new[] { 1f, 1f }, block);
        Assert.Equal(new SoundboardRenderMeters(1, 2, 2), meters);

        var reduced = new SoundboardEngine(Rate, 1, outputCeilingDb: -6);
        float ceiling = (float)Math.Pow(10, -6d / 20);
        reduced.SetPad(0, new SoundboardPad(Mono(.25f, .8f, -.8f)));
        reduced.Press(0);
        float[] limited = new float[3];
        meters = reduced.Render(limited);
        Assert.Equal(.25f, limited[0]);
        Assert.Equal(ceiling, limited[1], 1e-6f);
        Assert.Equal(-ceiling, limited[2], 1e-6f);
        Assert.Equal(2, meters.ClippedSamples);
    }

    [Fact]
    public void MasterVolumeRampsToTheAttenuatedTarget()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Constant(.5f, 1000)));
        engine.Press(0);
        engine.SetMasterVolume(-6);
        float[] block = new float[Ramp + 10];

        engine.Render(block);

        float target = .5f * (float)Math.Pow(10, -6d / 20);
        Assert.InRange(block[0], target, .5f);
        Assert.True(block[0] > block[Ramp / 2]);
        Assert.Equal(target, block[Ramp - 1], 1e-6f);
        Assert.Equal(target, block[^1], 1e-6f);
        Assert.Equal(-6, engine.MasterVolumeDb);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetMasterVolume(1));
    }

    [Fact]
    public void ReplacingOrRemovingAPlayingPadFadesTheOldSound()
    {
        var engine = new SoundboardEngine(Rate, 1);
        engine.SetPad(0, new SoundboardPad(Constant(.5f, 1000)));
        engine.Press(0);

        engine.SetPad(0, new SoundboardPad(Constant(.1f, 1000), SoundboardPlaybackMode.Loop));
        Assert.Equal(SoundboardPadState.Idle, engine.GetState(0));
        Assert.Equal(1, engine.ActiveVoices);
        float[] fade = new float[Ramp + 1];
        engine.Render(fade);
        Assert.Equal(.5f, fade[0]);
        Assert.Equal(0f, fade[Ramp]);
        Assert.Equal(SoundboardPlaybackMode.Loop, engine.GetPad(0)!.Mode);

        engine.SetPad(0, null);
        Assert.Equal(SoundboardPadState.Empty, engine.GetState(0));
        Assert.Null(engine.GetPad(0));
    }

    private static SoundboardClip Mono(params float[] values) => new(values, Rate, 1);

    private static SoundboardClip Constant(float value, int frames) =>
        new(Enumerable.Repeat(value, frames).ToArray(), Rate, 1);
}
