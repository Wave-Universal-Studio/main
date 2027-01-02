using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Soundboard;

namespace WaveStudio.Audio.Recording;

public enum RecordingPlaybackState { Idle, Playing, Stopping, Error }

public sealed record RecordingPlaybackSnapshot(RecordingPlaybackState State, TimeSpan Position, TimeSpan Duration,
    string Message, bool CanPlay)
{
    public bool Busy => State is RecordingPlaybackState.Playing or RecordingPlaybackState.Stopping;
}

// Reprodução de uma gravação dentro do app (F11-I3), operada só pela thread proprietária da gravação.
// O arquivo é lido aos poucos para uma fila curta (uma gravação pode ter 60 minutos); o callback de áudio
// só copia da memória. Usa apenas a saída escolhida: trocar ou perder a saída silencia e para, sem passar
// para outro dispositivo. Divide o controle de exclusão com a gravação e com os demais sons do programa.
internal sealed class RecordingPlayer(IMicrophoneTestBackend backend, TransportActivityGuard guard)
{
    private const int QueueSeconds = 2;
    private readonly byte[] chunk = new byte[64 * 1024];
    private IDisposable? activity;
    private FileStream? file;
    private ITestPlayback? playback;
    private Source? source;
    private long remaining, total;
    private int bytesPerSecond;
    private string? outputId;
    private string name = "";
    private bool started, stopRequested, failed, cleanupFailed;
    private string message = "";
    internal RecordingPlaybackState State { get; private set; }
    internal bool Busy => file is not null || playback is not null;

    internal RecordingPlaybackSnapshot Snapshot => new(State, Time(source?.Delivered ?? 0), Time(total), message,
        !Busy && !cleanupFailed && outputId is not null);

    // Outra saída, ou nenhuma, silencia e encerra a reprodução em andamento.
    internal void Select(string? output)
    {
        if (output == outputId) return;
        outputId = output;
        if (State == RecordingPlaybackState.Playing) Finish(StudioStrings.Get("Recording.PlayOutputChanged"));
    }

    internal void Play(string path)
    {
        if (Busy || cleanupFailed || outputId is null) return;
        total = remaining = 0;
        source = null;
        failed = stopRequested = started = false;
        activity = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        if (activity is null)
        {
            State = RecordingPlaybackState.Error;
            message = StudioStrings.Get("MicrophoneTestEngine.OutraOperacaoDeAudioEsta");
            return;
        }
        name = Path.GetFileName(path);
        try
        {
            var format = Open(path);
            source = new Source(format, format.AverageBytesPerSecond * QueueSeconds);
            Fill();
            playback = backend.OpenPlayback(outputId, source);
            started = true; // Uma falha em Start pode ocorrer depois da criação da thread de áudio.
            playback.Start();
            State = RecordingPlaybackState.Playing;
            message = StudioStrings.Format("Recording.Playing", name);
        }
        catch (Exception error)
        {
            failed = true;
            message = StudioStrings.Format("Recording.PlayFailed", Describe(error));
            source?.Silence();
            if (playback is null || !started) Release();
            else { State = RecordingPlaybackState.Stopping; stopRequested = true; RequestStop(); }
        }
    }

    internal void Stop()
    {
        if (State == RecordingPlaybackState.Playing) Finish(StudioStrings.Get("Recording.PlayStopped"));
    }

    internal void Tick()
    {
        if (playback is null) return;
        if (State == RecordingPlaybackState.Playing)
        {
            try { Fill(); }
            catch (Exception error) { Fail(error); }
        }
        if (stopRequested) RequestStop();
        bool completed;
        Exception? playbackError = null;
        try
        {
            completed = playback.Completed;
            if (completed) playbackError = playback.Error;
        }
        catch (Exception error) { completed = false; playbackError = error; }
        if (State == RecordingPlaybackState.Playing)
        {
            if (playbackError is not null) Fail(playbackError);
            else if (completed)
            {
                // A saída terminou sozinha: só é o fim da gravação se o arquivo foi entregue inteiro.
                if (source!.Delivered >= total) message = StudioStrings.Get("Recording.PlayFinished");
                else
                {
                    failed = true;
                    message = StudioStrings.Get("Recording.PlayInterrupted");
                }
            }
        }
        if (completed) Release();
    }

    private void Finish(string reason)
    {
        source!.Silence();
        message = reason;
        stopRequested = true;
        State = RecordingPlaybackState.Stopping;
        RequestStop();
    }

    private void Fail(Exception error)
    {
        failed = true;
        Finish(StudioStrings.Format("Recording.PlayFailed", Describe(error)));
    }

    // Abre sem permitir escrita por outros: o tamanho conferido aqui vale até o fim.
    private WaveFormat Open(string path)
    {
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        WaveFormat format;
        long size;
        try
        {
            var (header, dataSize) = SoundboardWavReader.ReadHeader(file);
            var declared = header.IsFloat
                ? WaveFormat.CreateIeeeFloatWaveFormat(header.SampleRate, header.Channels)
                : new WaveFormat(header.SampleRate, header.Bits, header.Channels);
            if (header.IsFloat && header.Bits != 32) throw new NotSupportedException();
            format = BoundedTestAudio.ValidateFormat(declared);
            size = dataSize;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or EndOfStreamException
            or ArgumentException)
        {
            throw new NotSupportedException(StudioStrings.Get("Recording.PlayUnsupported"), error);
        }
        if (size > file.Length - file.Position)
            throw new NotSupportedException(StudioStrings.Get("Recording.PlayUnsupported"));
        size -= size % format.BlockAlign;
        if (size == 0) throw new NotSupportedException(StudioStrings.Get("Recording.PlayUnsupported"));
        bytesPerSecond = format.AverageBytesPerSecond;
        total = remaining = size;
        return format;
    }

    // Completa a fila com o que couber. A ordem importa: o fim só é avisado depois do último bloco.
    private void Fill()
    {
        int align = source!.WaveFormat.BlockAlign;
        while (remaining > 0)
        {
            int size = (int)Math.Min(Math.Min(chunk.Length, remaining), source.Free);
            size -= size % align;
            if (size == 0) return;
            file!.ReadExactly(chunk.AsSpan(0, size));
            source.Append(chunk.AsSpan(0, size));
            remaining -= size;
        }
        source.End();
    }

    private void RequestStop()
    {
        if (!started) return;
        try { playback?.RequestStop(); }
        catch (Exception error)
        {
            failed = true;
            message += " " + Describe(error);
        }
    }

    private void Release()
    {
        var released = playback;
        playback = null;
        started = stopRequested = false;
        try { released?.Dispose(); }
        catch (Exception error)
        {
            // Sem confirmar a liberação do dispositivo, nada mais é aberto.
            cleanupFailed = failed = true;
            WasapiResourceScope.Retain(released!);
            message += " " + StudioStrings.Get("MicrophoneTestEngine.LiberacaoDoDispositivoNaoConfirmada") + Describe(error);
        }
        file?.Dispose();
        file = null;
        source?.Clear();
        Array.Clear(chunk);
        if (!cleanupFailed)
        {
            activity?.Dispose();
            activity = null;
        }
        State = failed ? RecordingPlaybackState.Error : RecordingPlaybackState.Idle;
    }

    private TimeSpan Time(long bytes) =>
        bytesPerSecond == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)bytes / bytesPerSecond);

    private static string Describe(Exception error) => error switch
    {
        FileNotFoundException or DirectoryNotFoundException => StudioStrings.Get("Recording.FileMissing"),
        UnauthorizedAccessException => StudioStrings.Get("Recording.AccessDenied"),
        NotSupportedException or InvalidOperationException or IOException => error.Message,
        COMException => StudioStrings.Format("MicrophoneTestEngine.OTesteDeAudioFalhou", error.HResult),
        _ => error.GetType().Name
    };

    // Lado do callback de áudio: só copia da fila em memória. Enquanto o arquivo não acabou, uma fila
    // momentaneamente vazia vira silêncio; zero bytes, que encerra a saída, só no fim ou na parada.
    private sealed class Source(WaveFormat format, int capacity) : IWaveProvider
    {
        private readonly RecordingBuffer queue = new(capacity);
        private volatile bool ended;
        private volatile bool silenced;
        private long delivered;
        public WaveFormat WaveFormat => format;
        public long Delivered => Interlocked.Read(ref delivered);
        public int Free => queue.Free;
        public void Append(ReadOnlySpan<byte> data) => queue.Append(data);
        public void End() => ended = true;
        public void Silence() => silenced = true;
        public void Clear() => queue.Clear();

        public int Read(Span<byte> buffer)
        {
            var destination = buffer[..(buffer.Length - buffer.Length % format.BlockAlign)];
            if (silenced) return 0;
            bool last = ended; // Lido antes da fila: o que entrou antes do aviso é entregue.
            int size = queue.Read(destination);
            Interlocked.Add(ref delivered, size);
            // Arquivos de fora podem trazer valores inválidos ou acima do máximo em ponto flutuante.
            if (format.Encoding == WaveFormatEncoding.IeeeFloat)
                for (int i = 0; i < size; i += sizeof(float))
                {
                    float value = BinaryPrimitives.ReadSingleLittleEndian(destination[i..]);
                    if (!float.IsFinite(value) || value is < -1 or > 1)
                        BinaryPrimitives.WriteSingleLittleEndian(destination[i..],
                            float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : 0f);
                }
            if (!last && size < destination.Length)
            {
                destination[size..].Clear();
                size = destination.Length;
            }
            // Uma parada durante a leitura também suprime o pacote já copiado.
            if (silenced) { destination.Clear(); return 0; }
            return size;
        }
    }
}
