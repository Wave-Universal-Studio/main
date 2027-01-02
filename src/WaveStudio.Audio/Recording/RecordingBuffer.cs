namespace WaveStudio.Audio.Recording;

// Fila circular entre o callback de captura e a thread que escreve no disco. O callback só copia para a
// memória já reservada, sem I/O nem alocação; a trava protege apenas essas cópias. Cada gravação tem a
// própria fila: um callback atrasado de uma captura antiga escreve numa fila já fechada.
internal sealed class RecordingBuffer(int capacity)
{
    private readonly object sync = new();
    private readonly byte[] data = new byte[capacity];
    private int start, count;
    private bool closed, overflowed, paused;

    public bool Paused { get { lock (sync) return paused; } set { lock (sync) paused = value; } }
    // O disco não acompanhou a captura: a partir daí nada mais é aceito, para não gravar com buracos.
    public bool Overflowed { get { lock (sync) return overflowed; } }

    // Espaço ainda disponível na fila.
    public int Free { get { lock (sync) return data.Length - count; } }

    public void Append(ReadOnlySpan<byte> source)
    {
        lock (sync)
        {
            if (closed || paused || overflowed) return;
            if (source.Length > data.Length - count) { overflowed = true; return; }
            int end = (start + count) % data.Length;
            int first = Math.Min(source.Length, data.Length - end);
            source[..first].CopyTo(data.AsSpan(end));
            source[first..].CopyTo(data);
            count += source.Length;
        }
    }

    public int Read(Span<byte> destination)
    {
        lock (sync)
        {
            int size = Math.Min(destination.Length, count);
            int first = Math.Min(size, data.Length - start);
            data.AsSpan(start, first).CopyTo(destination);
            data.AsSpan(0, size - first).CopyTo(destination[first..]);
            start = (start + size) % data.Length;
            count -= size;
            return size;
        }
    }

    public void Close() { lock (sync) closed = true; }

    // Apaga o áudio que ficou na memória.
    public void Clear()
    {
        lock (sync)
        {
            closed = true;
            start = count = 0;
            Array.Clear(data);
        }
    }
}
