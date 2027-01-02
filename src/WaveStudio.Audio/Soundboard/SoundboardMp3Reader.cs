using System.Runtime.InteropServices;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace WaveStudio.Audio.Soundboard;

// Leitor de MP3 para os pads (F8-I13), com o decodificador do próprio Windows (Media Foundation):
// nenhuma dependência ou codec é distribuído com o app. Somente leitura: o arquivo é aberto aqui,
// compartilhado para leitura, e entregue como fluxo com o tipo "audio/mpeg", então o Windows não
// adivinha outro formato pelo conteúdo nem interpreta o caminho como endereço. Aceita mono ou
// estéreo; a taxa segue o arquivo e a carga do banco converte só os pares medidos. A duração é
// limitada enquanto decodifica. Conteúdo que o Windows não decodifica gera InvalidDataException;
// Windows sem Media Foundation (edições N sem o pacote de mídia) ou duração acima do limite geram
// NotSupportedException. O silêncio que o codificador MP3 acrescenta nas pontas não é removido aqui.
public static class SoundboardMp3Reader
{
    private const int ReadFrames = 16_384;

    public static SoundboardClip ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    public static SoundboardClip Read(Stream stream) => Read(stream, SoundboardWavReader.MaximumSamples);

    // O teto é injetável só para testar o limite sem decodificar dez minutos de som.
    internal static SoundboardClip Read(Stream stream, long maximumSamples)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("O fluxo precisa permitir leitura e reposicionamento.", nameof(stream));
        // Um arquivo vazio não chega ao decodificador.
        if (stream.Length == 0) throw new InvalidDataException("O arquivo MP3 está vazio.");
        try
        {
            MediaFoundationApi.Startup();
            var settings = new MediaFoundationReader.MediaFoundationReaderSettings
            {
                RequestFloatOutput = true,
                // Criação e leitura acontecem na mesma thread desta chamada.
                SingleReaderObject = true,
            };
            using var reader = new StreamMediaFoundationReader(stream, settings, "audio/mpeg");
            return Decode(reader, maximumSamples);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new NotSupportedException("Este Windows não tem o decodificador de MP3 (Media Foundation).", error);
        }
        // Os erros do decodificador chegam como COMException ou como as exceções que o .NET associa ao HRESULT.
        catch (Exception error) when (error is not (IOException or UnauthorizedAccessException or InvalidDataException
            or NotSupportedException or OutOfMemoryException))
        {
            throw new InvalidDataException("O Windows não conseguiu decodificar o arquivo como MP3.", error);
        }
    }

    private static SoundboardClip Decode(WaveStream reader, long maximumSamples)
    {
        var format = reader.WaveFormat;
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
        if (!isFloat && !(format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16))
            throw new NotSupportedException("O decodificador entregou um formato que os pads não aceitam.");
        int channels = format.Channels;
        int sampleRate = format.SampleRate;
        if (channels is < 1 or > 2 || sampleRate is < 8_000 or > 192_000)
            throw new NotSupportedException("Canais ou taxa do MP3 fora do que os pads aceitam.");

        long limit = Math.Min(maximumSamples, (long)sampleRate * SoundboardClip.MaximumSeconds * channels);
        int bytesPerSample = format.BitsPerSample / 8;
        int frameBytes = channels * bytesPerSample;
        var buffer = new byte[ReadFrames * frameBytes];
        var blocks = new List<float[]>();
        long total = 0;
        int pending = 0; // Bytes de um quadro incompleto, guardados para a próxima leitura.
        int read;
        while ((read = reader.Read(buffer.AsSpan(pending))) > 0)
        {
            int available = pending + read;
            int whole = available - available % frameBytes;
            if (whole > 0)
            {
                var block = new float[whole / bytesPerSample];
                total += block.Length;
                if (total > limit) throw new NotSupportedException("O som excede a duração máxima de um pad.");
                var bytes = buffer.AsSpan(0, whole);
                if (isFloat) MemoryMarshal.Cast<byte, float>(bytes).CopyTo(block);
                else
                {
                    var integers = MemoryMarshal.Cast<byte, short>(bytes);
                    for (int index = 0; index < block.Length; index++) block[index] = integers[index] / 32768f;
                }
                blocks.Add(block);
            }
            pending = available - whole;
            buffer.AsSpan(whole, pending).CopyTo(buffer);
        }

        if (total == 0) throw new InvalidDataException("O MP3 não tem amostras.");
        var current = reader.WaveFormat;
        if (current.SampleRate != sampleRate || current.Channels != channels || current.BitsPerSample != format.BitsPerSample)
            throw new NotSupportedException("O MP3 muda de formato no meio do arquivo.");

        var samples = new float[total];
        int written = 0;
        foreach (var block in blocks)
        {
            block.CopyTo(samples, written);
            written += block.Length;
        }
        return SoundboardClip.FromOwned(samples, sampleRate, channels);
    }
}
