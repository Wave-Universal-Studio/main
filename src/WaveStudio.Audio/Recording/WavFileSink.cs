using NAudio.Wave;

namespace WaveStudio.Audio.Recording;

// Destino de uma gravação. Commit entrega o arquivo no caminho escolhido; Discard apaga o que foi criado;
// Abandon fecha sem apagar e devolve onde o trecho ficou. Nenhum deles é chamado pelo callback de áudio.
internal interface IRecordingSink
{
    void Append(ReadOnlySpan<byte> data);
    void Commit();
    void Discard();
    string Abandon();
}

// Escreve em um arquivo temporário novo, na mesma pasta do destino, e só o move para o destino no fim.
// Um arquivo que já existia no destino continua inteiro enquanto a gravação não termina bem.
internal sealed class WavFileSink : IRecordingSink
{
    private readonly string path;
    private readonly string temporary;
    private readonly WaveFormat format;
    private readonly FileStream stream;
    private int length;

    public WavFileSink(string path, WaveFormat format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = path;
        this.format = format;
        temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        // Sem buffer próprio: cada bloco vai direto ao sistema, e uma escrita aceita não falha mais tarde.
        stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0);
        try { WriteHeader(); }
        catch { Discard(); throw; }
    }

    public void Append(ReadOnlySpan<byte> data)
    {
        stream.Write(data);
        length = checked(length + data.Length);
    }

    public void Commit()
    {
        // Corta o resto de uma escrita que tenha falhado no meio; o cabeçalho conta só o que foi aceito.
        stream.SetLength(WavHeader.Bytes + (long)length);
        stream.Position = 0;
        WriteHeader();
        stream.Dispose();
        File.Move(temporary, path, overwrite: true);
    }

    public void Discard()
    {
        try { stream.Dispose(); File.Delete(temporary); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public string Abandon()
    {
        try { stream.Dispose(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return temporary;
    }

    private void WriteHeader()
    {
        Span<byte> header = stackalloc byte[WavHeader.Bytes];
        WavHeader.Write(header, format, length);
        stream.Write(header);
        stream.Flush();
    }
}
