using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Ponte entre o motor dos pads e uma saída (F8-I6), com saída simulada: nenhum dispositivo é aberto.
public sealed class SoundboardSessionTests
{
    [Fact]
    public async Task OpensTheChosenOutputOnlyWhenAPadStartsAndPlaysItsSound()
    {
        var backend = new FakeSoundboardBackend();
        await using var session = Create(backend);
        await session.SelectOutputAsync("saida");
        await session.PressAsync(1); // Pad vazio.
        Assert.Empty(backend.Opened);
        Assert.Equal(SoundboardSessionState.Idle, session.Snapshot().State);

        await session.PressAsync(0);

        var playback = Assert.Single(backend.Opened);
        Assert.Equal("saida", playback.DeviceId);
        Assert.True(playback.Started);
        Assert.Equal(SoundboardSessionState.Active, session.Snapshot().State);
        Assert.Equal(SoundboardPadState.Playing, session.Snapshot().Pads[0]);
        Assert.All(playback.Render(64), sample => Assert.Equal(.5f, sample));

        await session.PressAsync(0); // A saída já aberta é reaproveitada.
        Assert.Single(backend.Opened);
    }

    [Fact]
    public async Task WithoutAnOutputNothingIsOpenedOrLeftPlaying()
    {
        var backend = new FakeSoundboardBackend();
        await using var session = Create(backend);
        await session.PressAsync(0);
        Assert.Empty(backend.Opened);
        Assert.Equal(SoundboardPadState.Idle, session.Snapshot().Pads[0]);
        Assert.False(session.Snapshot().OutputAvailable);
    }

    [Fact]
    public async Task StopAllSilencesAndTheIdleOutputIsReleasedForOtherAudioOperations()
    {
        var backend = new FakeSoundboardBackend();
        var guard = new TransportActivityGuard();
        await using var session = Create(backend, guard, idle: TimeSpan.FromMilliseconds(60));
        await session.SelectOutputAsync("saida");
        await session.PressAsync(0);
        Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic));

        session.StopAll();
        backend.Opened[0].Render(480);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));
        await Until(() => session.Snapshot().State == SoundboardSessionState.Idle);

        Assert.True(backend.Opened[0].Disposed);
        using (var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic)) Assert.NotNull(lease);
        await session.PressAsync(0);
        Assert.Equal(2, backend.Opened.Count);
        Assert.All(backend.Opened[1].Render(64), sample => Assert.Equal(.5f, sample));
    }

    [Fact]
    public async Task PauseSilencesAndResumeContinuesInTheSameOutput()
    {
        var backend = new FakeSoundboardBackend();
        await using var session = Create(backend);
        await session.PauseOrResumeAsync(0); // Sem saída aberta, nada acontece.
        Assert.Empty(backend.Opened);
        await session.SelectOutputAsync("saida");
        await session.PressAsync(0);
        backend.Opened[0].Render(64);

        await session.PauseOrResumeAsync(0);
        backend.Opened[0].Render(480); // Rampa de saída.
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));
        Assert.Equal(SoundboardPadState.Paused, session.Snapshot().Pads[0]);

        await session.PauseOrResumeAsync(0);
        backend.Opened[0].Render(480); // Rampa de entrada.
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(.5f, sample));
        Assert.Equal(SoundboardPadState.Playing, session.Snapshot().Pads[0]);
        Assert.Single(backend.Opened);
    }

    [Fact]
    public async Task HoldStopsWhenThePadIsReleased()
    {
        var backend = new FakeSoundboardBackend();
        await using var session = Create(backend, mode: SoundboardPlaybackMode.Hold);
        await session.SelectOutputAsync("saida");
        await session.PressAsync(0);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(.5f, sample));
        await session.ReleaseAsync(0);
        backend.Opened[0].Render(480);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));
    }

    [Fact]
    public async Task ChangingTheOutputStopsTheSoundAndNeverMovesItToTheNewDevice()
    {
        var backend = new FakeSoundboardBackend();
        await using var session = Create(backend);
        await session.SelectOutputAsync("a");
        await session.PressAsync(0);
        await session.SelectOutputAsync("b");
        await Until(() => session.Snapshot().State == SoundboardSessionState.Idle);
        Assert.True(backend.Opened[0].Disposed);
        Assert.Single(backend.Opened);
        Assert.Equal(SoundboardPadState.Idle, session.Snapshot().Pads[0]);

        await session.PressAsync(0);
        Assert.Equal("b", backend.Opened[1].DeviceId);
    }

    [Fact]
    public async Task RefusesToPlayWhileAnotherAudioOperationIsActive()
    {
        var backend = new FakeSoundboardBackend();
        var guard = new TransportActivityGuard();
        await using var session = Create(backend, guard);
        await session.SelectOutputAsync("saida");
        using (guard.TryAcquire(AudioActivity.ShortDiagnostic))
        {
            await session.PressAsync(0);
            Assert.Empty(backend.Opened);
            Assert.Equal(StudioStrings.Get("Soundboard.OutputBusy"), session.Snapshot().Error);
            Assert.Equal(SoundboardPadState.Idle, session.Snapshot().Pads[0]);
        }
        await session.PressAsync(0);
        Assert.Single(backend.Opened);
        Assert.Null(session.Snapshot().Error);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OutputFailureIsReportedAndCanBeRetried(bool onOpen)
    {
        var backend = new FakeSoundboardBackend();
        await using var session = Create(backend);
        await session.SelectOutputAsync("saida");
        if (onOpen) backend.OpenError = new InvalidOperationException("saída muda");
        await session.PressAsync(0);
        if (!onOpen) backend.Opened[0].Fail(new InvalidOperationException("saída muda"));
        await Until(() => session.Snapshot().State == SoundboardSessionState.Error);
        Assert.Equal("saída muda", session.Snapshot().Error);
        Assert.Equal(SoundboardPadState.Idle, session.Snapshot().Pads[0]);

        backend.OpenError = null;
        await session.PressAsync(0);
        Assert.Equal(SoundboardSessionState.Active, session.Snapshot().State);
    }

    [Fact]
    public async Task DisposeStopsAndReleasesTheOutput()
    {
        var backend = new FakeSoundboardBackend();
        var guard = new TransportActivityGuard();
        var session = Create(backend, guard);
        await session.SelectOutputAsync("saida");
        await session.PressAsync(0);

        await session.DisposeAsync();

        Assert.True(backend.Opened[0].Disposed);
        Assert.Equal(SoundboardSessionState.Disposed, session.Snapshot().State);
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
        await session.PressAsync(0);
        Assert.Single(backend.Opened);
    }

    [Fact]
    public async Task AnUnconfirmedReleaseKeepsTheOutputBlocked()
    {
        var backend = new FakeSoundboardBackend();
        var guard = new TransportActivityGuard();
        await using var session = Create(backend, guard);
        await session.SelectOutputAsync("saida");
        await session.PressAsync(0);
        backend.Opened[0].DisposeError = new InvalidOperationException("liberação");
        await session.SelectOutputAsync("b");
        await Until(() => session.Snapshot().State == SoundboardSessionState.Error);

        await session.PressAsync(0);
        Assert.Single(backend.Opened);
        Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic));
    }

    private static SoundboardSession Create(FakeSoundboardBackend backend, TransportActivityGuard? guard = null,
        SoundboardPlaybackMode mode = SoundboardPlaybackMode.Loop, TimeSpan? idle = null)
    {
        var session = new SoundboardSession(backend, guard ?? new(), idleTimeout: idle ?? TimeSpan.FromSeconds(30));
        session.Edit(engine =>
        {
            engine.SetMasterVolume(0);
            engine.SetPad(0, new SoundboardPad(new SoundboardClip(Enumerable.Repeat(.5f, 48000).ToArray(), 48000, 1), mode));
        });
        return session;
    }

    internal static async Task Until(Func<bool> condition)
    {
        var limit = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < limit, "Prazo esgotado.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }
}

internal sealed class FakeSoundboardBackend : ISoundboardBackend
{
    private readonly List<Playback> opened = [];
    // A thread de áudio acrescenta e a do teste lê: cada leitura recebe uma cópia feita sob trava (CI-T20).
    internal IReadOnlyList<Playback> Opened { get { lock (opened) return [.. opened]; } }
    internal Exception? OpenError { get; set; }

    public ITestPlayback OpenPlayback(string deviceId, IWaveProvider source)
    {
        if (OpenError is not null) throw OpenError;
        var playback = new Playback(deviceId, source);
        lock (opened) opened.Add(playback);
        return playback;
    }

    internal sealed class Playback(string deviceId, IWaveProvider source) : ITestPlayback
    {
        private volatile bool completed;
        internal string DeviceId => deviceId;
        internal bool Started { get; private set; }
        internal bool Disposed { get; private set; }
        internal Exception? DisposeError { get; set; }
        public bool Completed => completed;
        public Exception? Error { get; private set; }
        public void Start() => Started = true;
        public void RequestStop() => completed = true;
        internal void Fail(Exception error) { Error = error; completed = true; }

        public void Dispose()
        {
            if (DisposeError is not null) throw DisposeError;
            Disposed = true;
        }

        internal float[] Render(int frames)
        {
            float[] samples = new float[frames * 2];
            var bytes = MemoryMarshal.AsBytes(samples.AsSpan());
            Assert.Equal(bytes.Length, source.Read(bytes));
            return samples;
        }
    }
}
