using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio.Soundboard;

public enum SoundboardSessionState { Idle, Active, Stopping, Error, Disposed }

public sealed record SoundboardSessionSnapshot(SoundboardSessionState State, bool OutputAvailable, string? Error,
    IReadOnlyList<SoundboardPadState> Pads);

internal interface ISoundboardBackend
{
    ITestPlayback OpenPlayback(string deviceId, IWaveProvider source);
}

// Ponte entre o motor dos pads e uma única saída de reprodução (Fase 8, F8-I6).
//
// - a saída só abre quando um pad com som é disparado, no dispositivo escolhido, e é liberada
//   depois de um tempo sem nenhum som, para não bloquear as outras operações de áudio;
// - divide com o teste de microfone e o roteamento o mesmo controle de exclusão;
// - trocar ou perder a saída silencia na hora e nunca leva o som para outro dispositivo;
// - se a liberação não for confirmada, a sessão fica bloqueada (fail-closed) e retém os recursos.
//
// O motor não é seguro entre threads: engineGate serializa comandos e Render. Só o worker MTA abre,
// inicia, para e descarta a saída.
public sealed class SoundboardSession : IAsyncDisposable
{
    public const int SampleRate = 48_000;
    public const int Channels = 2;
    public const int PadCount = SoundboardEngine.MaximumPads;
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(3);

    private readonly object sync = new();
    private readonly object engineGate = new();
    private readonly Queue<(long Revision, long Cancellation, Action Run, TaskCompletionSource Done)> commands = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SoundboardEngine engine = new(SampleRate, Channels, PadCount);
    private readonly float[] settle;
    private readonly ISoundboardBackend backend;
    private readonly TransportActivityGuard guard;
    private readonly TimeSpan idleTimeout;
    private long revision;
    private long cancellation;
    private volatile string? deviceId;
    private volatile string? error;
    private volatile bool stopping;
    private volatile bool blocked;
    private volatile int state = (int)SoundboardSessionState.Idle;

    // Só o worker acessa os campos abaixo.
    private ITestPlayback? playback;
    private IDisposable? lease;
    private long playbackRevision;
    private long closingSince;
    private long lastSound;

    public SoundboardSession() : this(new CoreAudioMicrophoneTestBackend(), TransportActivityGuard.Shared) { }

    internal SoundboardSession(ISoundboardBackend backend, TransportActivityGuard guard, TimeSpan? idleTimeout = null)
    {
        this.backend = backend;
        this.guard = guard;
        this.idleTimeout = idleTimeout ?? TimeSpan.FromSeconds(2);
        settle = new float[engine.RampFrames * 2 * Channels];
        var thread = new Thread(Run) { IsBackground = true, Name = "WaveStudio.Soundboard" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    // Formato imutável do motor, para preparar os sons fora da thread de áudio.
    public SoundboardEngine Engine => engine;

    public SoundboardSessionSnapshot Snapshot()
    {
        var pads = new SoundboardPadState[PadCount];
        lock (engineGate)
            for (int index = 0; index < pads.Length; index++) pads[index] = engine.GetState(index);
        return new((SoundboardSessionState)state, deviceId is not null, error, pads);
    }

    // Alteração curta do motor (pads e volume), serializada com a thread de áudio. Não fazer E/S aqui.
    public void Edit(Action<SoundboardEngine> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (engineGate) change(engine);
    }

    // Também pode ser chamado pelos callbacks de energia e de catálogo: silencia antes de voltar.
    public Task SelectOutputAsync(string? id)
    {
        lock (sync)
        {
            if (stopping) return Task.CompletedTask;
            Interlocked.Increment(ref revision);
            deviceId = id;
            return Enqueue(static () => { });
        }
    }

    public Task PressAsync(int index)
    {
        lock (sync) return stopping ? Task.CompletedTask : Enqueue(() => Press(index));
    }

    public Task ReleaseAsync(int index)
    {
        lock (sync)
            return stopping ? Task.CompletedTask : Enqueue(() => { lock (engineGate) engine.Release(index); });
    }

    // Alterna entre pausa e retomada do som de um pad; sem saída aberta não há o que pausar.
    public Task PauseOrResumeAsync(int index)
    {
        lock (sync) return stopping ? Task.CompletedTask : Enqueue(() => PauseOrResume(index));
    }

    private void PauseOrResume(int index)
    {
        if (playback is null) return;
        lock (engineGate)
        {
            if (engine.GetState(index) == SoundboardPadState.Paused) engine.Resume(index);
            else engine.Pause(index);
        }
        lastSound = Environment.TickCount64;
    }

    public void StopAll()
    {
        Interlocked.Increment(ref cancellation); // Descarta também os disparos ainda na fila.
        lock (engineGate) engine.StopAll();
    }

    private Task Enqueue(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        commands.Enqueue((revision, Interlocked.Read(ref cancellation), action, done));
        wake.Set();
        return done.Task;
    }

    private void Press(int index)
    {
        long requested = Interlocked.Read(ref cancellation);
        lock (engineGate)
        {
            if (engine.GetState(index) == SoundboardPadState.Empty) return;
            if (playback is not null) { engine.Press(index); lastSound = Environment.TickCount64; return; }
        }
        if (blocked || deviceId is not { } id) return;
        error = null;
        state = (int)SoundboardSessionState.Idle;
        lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        if (lease is null) { error = StudioStrings.Get("Soundboard.OutputBusy"); return; }
        Silence(); // Conclui rampas pendentes de comandos dados sem saída aberta.
        playbackRevision = Interlocked.Read(ref revision);
        try
        {
            playback = backend.OpenPlayback(id, new Source(this, playbackRevision));
            lock (engineGate)
                // Parar tudo durante a abertura da saída também cancela este disparo.
                if (requested == Interlocked.Read(ref cancellation)) engine.Press(index);
            lastSound = Environment.TickCount64;
            state = (int)SoundboardSessionState.Active;
            playback.Start();
        }
        catch (Exception failure)
        {
            Fail(failure);
            if (playback is null) Release();
            else BeginClose();
        }
    }

    private void Run()
    {
        while (true)
        {
            (long Revision, long Cancellation, Action Run, TaskCompletionSource Done)? command = null;
            Tick();
            lock (sync)
            {
                if (stopping && playback is null) { state = (int)SoundboardSessionState.Disposed; break; }
                // Enquanto a saída anterior fecha, os comandos esperam: o próximo disparo abre a nova.
                if (closingSince == 0 && commands.Count > 0) command = commands.Dequeue();
            }
            if (command is not { } next) { wake.WaitOne(playback is null ? Timeout.Infinite : 20); continue; }
            try
            {
                if (!stopping && next.Revision == Interlocked.Read(ref revision) &&
                    next.Cancellation == Interlocked.Read(ref cancellation)) next.Run();
                next.Done.TrySetResult();
            }
            catch (Exception failure) { next.Done.TrySetException(failure); }
        }
        lock (sync)
            while (commands.TryDequeue(out var pending)) pending.Done.TrySetResult();
        completion.TrySetResult();
    }

    private void Tick()
    {
        if (playback is null) return;
        long now = Environment.TickCount64;
        if (closingSince == 0)
        {
            int voices;
            lock (engineGate) voices = engine.ActiveVoices;
            if (voices > 0) lastSound = now;
            if (playback.Completed) Fail(playback.Error);
            else if (!stopping && playbackRevision == Interlocked.Read(ref revision) &&
                     now - lastSound < idleTimeout.TotalMilliseconds) return;
            BeginClose();
        }
        if (playback is null) return;
        if (playback.Completed) Dispose(playback);
        else if (now - closingSince > CloseTimeout.TotalMilliseconds) Block(playback);
        else RequestStop();
    }

    private void BeginClose()
    {
        closingSince = Environment.TickCount64;
        if (state != (int)SoundboardSessionState.Error) state = (int)SoundboardSessionState.Stopping;
        RequestStop();
        // Uma falha ao iniciar já marca Completed; nos demais casos o worker confirma nos próximos ciclos.
    }

    private void RequestStop()
    {
        try { playback!.RequestStop(); }
        catch (Exception failure) { Fail(failure); }
    }

    private void Dispose(ITestPlayback target)
    {
        try { target.Dispose(); }
        catch (Exception) { Block(target); return; }
        playback = null;
        Release();
    }

    // Sem confirmação da liberação, mantém o controle de exclusão e não abre outra saída.
    private void Block(ITestPlayback target)
    {
        WasapiResourceScope.Retain(target);
        blocked = true;
        playback = null;
        closingSince = 0;
        Silence();
        error = StudioStrings.Get("Soundboard.ReleaseUnconfirmed");
        state = (int)SoundboardSessionState.Error;
    }

    private void Release()
    {
        closingSince = 0;
        Silence();
        lease?.Dispose();
        lease = null;
        if (state != (int)SoundboardSessionState.Error) state = (int)SoundboardSessionState.Idle;
    }

    private void Fail(Exception? failure)
    {
        error = failure switch
        {
            NotSupportedException or InvalidOperationException => failure.Message,
            _ => StudioStrings.Format("Soundboard.OutputFailed", failure?.HResult ?? 0)
        };
        state = (int)SoundboardSessionState.Error;
    }

    private void Silence()
    {
        lock (engineGate) { engine.StopAll(); engine.Render(settle); }
    }

    private void Render(long expected, Span<byte> destination)
    {
        destination.Clear();
        if (Interlocked.Read(ref revision) != expected || stopping) return;
        int frame = Channels * sizeof(float);
        var samples = MemoryMarshal.Cast<byte, float>(destination[..(destination.Length / frame * frame)]);
        lock (engineGate) engine.Render(samples);
    }

    public async ValueTask DisposeAsync()
    {
        lock (sync)
        {
            stopping = true;
            wake.Set();
        }
        await completion.Task.WaitAsync(CloseTimeout + TimeSpan.FromSeconds(1)).ConfigureAwait(false);
    }

    private sealed class Source(SoundboardSession owner, long expected) : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);
        public int Read(Span<byte> buffer) { owner.Render(expected, buffer); return buffer.Length; }
    }
}
