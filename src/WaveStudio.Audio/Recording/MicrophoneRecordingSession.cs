using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio.Recording;

// Thread MTA própria da gravação: abre a captura, escreve no arquivo e fecha tudo; também conduz a
// reprodução das gravações (F11-I3). Os comandos são executados na ordem em que chegam.
public sealed class MicrophoneRecordingSession : IAsyncDisposable
{
    private readonly object sync = new();
    private readonly Queue<(Action<MicrophoneRecorder> Run, TaskCompletionSource Done)> commands = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly MicrophoneRecorder recorder;
    private readonly RecordingPlayer player;
    private RecordingPlaybackSnapshot playback;
    private readonly TimeSpan shutdownTimeout;
    private bool stopping;
    private RecordingSnapshot latest;
    public RecordingSnapshot Latest => Volatile.Read(ref latest);
    public RecordingPlaybackSnapshot Playback => Volatile.Read(ref playback);

    public MicrophoneRecordingSession() : this(new CoreAudioMicrophoneTestBackend(), TransportActivityGuard.Shared) { }
    internal MicrophoneRecordingSession(IMicrophoneTestBackend backend, TransportActivityGuard guard,
        TimeSpan? shutdownTimeout = null)
    {
        this.shutdownTimeout = shutdownTimeout ?? TimeSpan.FromSeconds(3);
        recorder = new MicrophoneRecorder(backend, guard);
        latest = recorder.Snapshot;
        player = new RecordingPlayer(backend, guard);
        playback = player.Snapshot;
        var thread = new Thread(Run) { IsBackground = true, Name = "Wave Studio - gravação" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public Task SelectAsync(string? captureId) => Submit(target => target.Select(captureId));
    public Task StartAsync(string path) => StartAsync(path, null);
    // Com effects, grava o sinal já passado pela cadeia de voz (F11-I2).
    internal Task StartAsync(string path, MicrophoneVoiceChainSettings? effects)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Submit(target => target.Start(path, effects));
    }
    public Task PauseAsync() => Submit(target => target.Pause());
    public Task ResumeAsync() => Submit(target => target.Resume());
    public Task StopAsync() => Submit(target => target.Stop());
    public Task SelectOutputAsync(string? outputId) => Submit(_ => player.Select(outputId));
    public Task PlayAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Submit(_ => player.Play(path));
    }
    public Task StopPlaybackAsync() => Submit(_ => player.Stop());

    private Task Submit(Action<MicrophoneRecorder> action)
    {
        lock (sync)
        {
            if (stopping) return Task.CompletedTask;
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            commands.Enqueue((action, done));
            wake.Set();
            return done.Task;
        }
    }

    private void Run()
    {
        try
        {
            while (true)
            {
                (Action<MicrophoneRecorder> Run, TaskCompletionSource Done)? command;
                bool end;
                lock (sync)
                {
                    end = stopping;
                    command = commands.Count > 0 ? commands.Dequeue() : null;
                }
                // No encerramento, comandos pendentes não abrem nada; a gravação em andamento é salva.
                if (command is { } next)
                {
                    try
                    {
                        if (!end) next.Run(recorder);
                        Publish();
                        next.Done.TrySetResult();
                    }
                    catch (Exception error) { Publish(); next.Done.TrySetException(error); }
                }
                if (end) { recorder.Stop(); player.Stop(); }
                recorder.Tick();
                player.Tick();
                Publish();
                if (end && !recorder.Busy && !player.Busy)
                {
                    recorder.MarkDisposed();
                    Publish();
                    break;
                }
                if (command is null) wake.WaitOne(recorder.Busy || player.Busy ? 20 : Timeout.Infinite);
            }
            completion.TrySetResult();
        }
        catch (Exception error)
        {
            Volatile.Write(ref latest, latest with { State = RecordingState.Error, CanStart = false,
                Message = StudioStrings.Format("Recording.WorkerFailed", error.GetType().Name) });
            Volatile.Write(ref playback, playback with { State = RecordingPlaybackState.Error, CanPlay = false });
            completion.TrySetException(error);
        }
        finally
        {
            lock (sync)
            {
                stopping = true;
                while (commands.TryDequeue(out var pending)) pending.Done.TrySetResult();
                wake.Dispose();
            }
        }
    }

    private void Publish()
    {
        Volatile.Write(ref latest, recorder.Snapshot);
        Volatile.Write(ref playback, player.Snapshot);
    }

    public async ValueTask DisposeAsync()
    {
        lock (sync)
        {
            if (!stopping)
            {
                stopping = true;
                wake.Set();
            }
            else if (!completion.Task.IsCompleted) wake.Set();
        }
        await completion.Task.WaitAsync(shutdownTimeout).ConfigureAwait(false);
    }
}
