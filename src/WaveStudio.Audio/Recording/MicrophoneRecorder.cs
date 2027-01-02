using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio.Recording;

public enum RecordingState { Idle, Recording, Paused, Stopping, Error, Disposed }

public sealed record RecordingSnapshot(RecordingState State, TimeSpan Duration, string Message, bool CanStart)
{
    // Caminho do arquivo entregue pela última gravação, ou nulo.
    public string? SavedPath { get; init; }
    public bool Active => State is RecordingState.Recording or RecordingState.Paused or RecordingState.Stopping;
}

// Máquina de estados da gravação do microfone em arquivo (F11-I1), operada só pela thread proprietária.
// Grava o sinal do microfone como o Windows o entrega ou, quando pedido no início, com a cadeia de voz
// (F11-I2), aplicada nesta thread e nunca no callback. A redução de ruído fica de fora: o perfil pertence
// ao teste de microfone. Toda interrupção (limite, troca de dispositivo, falha de captura ou de disco)
// salva o que já tinha sido gravado.
internal sealed class MicrophoneRecorder
{
    internal const int MaximumMinutes = 60;
    internal const long MaximumBytes = 1L << 30;
    private const int BufferSeconds = 5;
    private readonly IMicrophoneTestBackend backend;
    private readonly TransportActivityGuard guard;
    private readonly Func<string, WaveFormat, IRecordingSink> createSink;
    private readonly long maximumBytes;
    private readonly byte[] chunk = new byte[64 * 1024];
    private readonly float[] voiceBlock = new float[32 * 1024]; // Um bloco inteiro em PCM de 16 bits.
    private MicrophoneVoiceChain? voice;
    private IDisposable? activity;
    private ITestCapture? capture;
    private RecordingBuffer? buffer;
    private IRecordingSink? sink;
    private WaveFormat? format;
    private string? captureId;
    private string path = "";
    private string? savedPath;
    private long written, limit;
    private bool captureStarted, stopRequested, failed, cleanupFailed;
    private string message = StudioStrings.Get("Recording.Ready");
    internal RecordingState State { get; private set; }
    internal bool Busy => capture is not null;

    internal MicrophoneRecorder(IMicrophoneTestBackend backend, TransportActivityGuard guard,
        Func<string, WaveFormat, IRecordingSink>? createSink = null, long maximumBytes = MaximumBytes)
    {
        this.backend = backend;
        this.guard = guard;
        this.createSink = createSink ?? ((target, waveFormat) => new WavFileSink(target, waveFormat));
        this.maximumBytes = maximumBytes;
    }

    internal RecordingSnapshot Snapshot => new(State,
        format is null ? TimeSpan.Zero : TimeSpan.FromSeconds((double)written / format.AverageBytesPerSecond),
        message, !Busy && !cleanupFailed && captureId is not null && State != RecordingState.Disposed)
    {
        SavedPath = savedPath
    };

    // Outro microfone, ou nenhum, encerra e salva a gravação em andamento.
    internal void Select(string? input)
    {
        if (input == captureId) return;
        captureId = input;
        if (State is RecordingState.Recording or RecordingState.Paused) Finish("Recording.DeviceChanged");
    }

    internal void Start(string target, MicrophoneVoiceChainSettings? effects = null)
    {
        if (Busy || cleanupFailed || captureId is null || State == RecordingState.Disposed) return;
        activity = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        if (activity is null)
        {
            message = StudioStrings.Get("MicrophoneTestEngine.OutraOperacaoDeAudioEsta");
            return;
        }
        path = target;
        written = 0;
        format = null;
        savedPath = null;
        failed = stopRequested = captureStarted = false;
        voice = null;
        try
        {
            capture = backend.OpenCapture(captureId);
            format = BoundedTestAudio.ValidateFormat(capture.Format);
            limit = Math.Min(maximumBytes, (long)format.AverageBytesPerSecond * 60 * MaximumMinutes);
            limit -= limit % format.BlockAlign;
            // Recusa antes de criar o arquivo: com efeitos pedidos, nunca grava o sinal sem eles.
            var chain = effects?.WithoutNoiseSuppression();
            if (chain is not null)
            {
                if (!chain.IsActive) throw new InvalidOperationException(StudioStrings.Get("Recording.VoiceInactive"));
                if (!PreviewDsp.SupportsRate(format.SampleRate))
                    throw new NotSupportedException(StudioStrings.Get("Recording.VoiceUnsupportedRate"));
                voice = new MicrophoneVoiceChain(format.SampleRate, format.Channels, chain);
            }
            var ring = new RecordingBuffer(format.AverageBytesPerSecond * BufferSeconds);
            buffer = ring;
            sink = createSink(target, format);
            captureStarted = true; // Uma falha em Start pode ocorrer depois da criação da thread de callback.
            capture.Start(ring.Append);
            State = RecordingState.Recording;
            message = RecordingMessage();
        }
        catch (Exception error)
        {
            failed = true;
            stopRequested = true;
            buffer?.Clear();
            sink?.Discard();
            sink = null;
            message = StudioStrings.Format("Recording.StartFailed", Describe(error));
            if (capture is null || !captureStarted) Release();
            else { State = RecordingState.Stopping; RequestStop(); }
        }
    }

    internal void Pause()
    {
        if (State != RecordingState.Recording) return;
        buffer!.Paused = true;
        State = RecordingState.Paused;
        message = StudioStrings.Get("Recording.Paused");
    }

    internal void Resume()
    {
        if (State != RecordingState.Paused) return;
        buffer!.Paused = false;
        State = RecordingState.Recording;
        message = RecordingMessage();
    }

    internal void Stop()
    {
        if (State is RecordingState.Recording or RecordingState.Paused) Finish(null);
    }

    internal void Tick()
    {
        if (!Busy) return;
        if (State is RecordingState.Recording or RecordingState.Paused)
        {
            try { Drain(); }
            catch (Exception error) { Finish("Recording.WriteFailed", error); }
        }
        if (State is RecordingState.Recording or RecordingState.Paused)
        {
            if (written >= limit) Finish("Recording.LimitReached");
            else if (buffer!.Overflowed) Finish("Recording.Overflow");
        }
        if (stopRequested) RequestStop();
        bool completed;
        Exception? captureError = null;
        try
        {
            completed = !captureStarted || capture!.Completed;
            if (completed) captureError = capture!.Error;
        }
        catch (Exception error) { completed = false; captureError = error; }
        // A captura terminou sozinha ou falhou (microfone desconectado, por exemplo): salva o que chegou.
        if ((completed || captureError is not null) && State is RecordingState.Recording or RecordingState.Paused)
            Finish("Recording.CaptureFailed", captureError);
        if (completed) Release();
    }

    internal void MarkDisposed()
    {
        buffer?.Clear();
        State = RecordingState.Disposed;
    }

    // Fecha a entrada, grava o que sobrou, entrega o arquivo e só então pede a parada da captura.
    private void Finish(string? reason, Exception? cause = null)
    {
        buffer!.Close();
        stopRequested = true;
        State = RecordingState.Stopping;
        string prefix = reason is null ? "" : StudioStrings.Get(reason) + " ";
        if (cause is not null) prefix += Describe(cause) + " ";
        failed = reason is "Recording.CaptureFailed" or "Recording.WriteFailed" or "Recording.Overflow";
        try { if (reason != "Recording.WriteFailed") Drain(); }
        catch (Exception error)
        {
            failed = true;
            prefix = StudioStrings.Get("Recording.WriteFailed") + " " + Describe(error) + " ";
        }
        var target = sink!;
        sink = null;
        buffer.Clear();
        if (written == 0)
        {
            target.Discard();
            message = prefix + StudioStrings.Get("Recording.NoAudio");
        }
        else
        {
            try
            {
                target.Commit();
                savedPath = path;
                message = prefix + StudioStrings.Format("Recording.Saved", path);
            }
            catch (Exception error)
            {
                failed = true;
                message = prefix + StudioStrings.Format("Recording.SaveFailed", Describe(error), target.Abandon());
            }
        }
        RequestStop();
    }

    // Passa o áudio da fila para o arquivo, sem ultrapassar o limite.
    private void Drain()
    {
        while (written < limit)
        {
            int size = buffer!.Read(chunk.AsSpan(0, (int)Math.Min(chunk.Length, limit - written)));
            if (size == 0) return;
            if (voice is not null) ApplyVoiceChain(chunk.AsSpan(0, size));
            sink!.Append(chunk.AsSpan(0, size));
            written += size;
        }
    }

    private string RecordingMessage() => StudioStrings.Format(
        voice is null ? "Recording.Recording" : "Recording.RecordingWithVoice", Path.GetFileName(path));

    // A captura entrega quadros inteiros, e o bloco e o limite são múltiplos do quadro.
    private void ApplyVoiceChain(Span<byte> data)
    {
        bool floatingPoint = format!.Encoding == WaveFormatEncoding.IeeeFloat;
        int sampleSize = floatingPoint ? sizeof(float) : sizeof(short);
        var samples = voiceBlock.AsSpan(0, data.Length / format.BlockAlign * format.Channels);
        for (int i = 0; i < samples.Length; i++)
        {
            var bytes = data[(i * sampleSize)..];
            samples[i] = floatingPoint ? BinaryPrimitives.ReadSingleLittleEndian(bytes)
                : BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f;
        }
        voice!.Process(samples);
        for (int i = 0; i < samples.Length; i++)
        {
            var bytes = data[(i * sampleSize)..];
            float value = float.IsFinite(samples[i]) ? Math.Clamp(samples[i], -1f, 1f) : 0f;
            if (floatingPoint) BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
            else BinaryPrimitives.WriteInt16LittleEndian(bytes,
                (short)Math.Clamp((int)MathF.Round(value * 32768), short.MinValue, short.MaxValue));
        }
    }

    private void RequestStop()
    {
        if (!captureStarted) return;
        try { capture?.RequestStop(); }
        catch (Exception error)
        {
            failed = true;
            message += " " + Describe(error);
        }
    }

    private void Release()
    {
        var released = capture;
        capture = null;
        captureStarted = stopRequested = false;
        buffer?.Clear();
        buffer = null;
        voice = null; // Descarta também as caudas de áudio guardadas pelos efeitos.
        Array.Clear(voiceBlock);
        try { released?.Dispose(); }
        catch (Exception error)
        {
            // Sem confirmar a liberação do dispositivo, nada mais é aberto (mesma regra do teste de microfone).
            cleanupFailed = failed = true;
            WasapiResourceScope.Retain(released!);
            message += " " + StudioStrings.Get("MicrophoneTestEngine.LiberacaoDoDispositivoNaoConfirmada") + Describe(error);
        }
        if (!cleanupFailed)
        {
            activity?.Dispose();
            activity = null;
        }
        State = failed ? RecordingState.Error : RecordingState.Idle;
    }

    private static string Describe(Exception error) => error switch
    {
        NotSupportedException or InvalidOperationException or IOException => error.Message,
        UnauthorizedAccessException => StudioStrings.Get("Recording.AccessDenied"),
        COMException => StudioStrings.Format("MicrophoneTestEngine.OTesteDeAudioFalhou", error.HResult),
        _ => error.GetType().Name
    };
}
