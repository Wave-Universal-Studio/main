using System.Buffers.Binary;

namespace WaveStudio.Audio.Soundboard;

// Leitor de WAV para os pads (F8-I2). Somente leitura: abre o arquivo compartilhado
// para leitura e nunca o altera. Aceita PCM inteiro de 8 (sem sinal), 16, 24 e 32 bits,
// ponto flutuante de 32 e 64 bits e o cabeçalho WAVE_FORMAT_EXTENSIBLE com esses
// subformatos, de 1 a 8 canais e 8–192 kHz. Blocos desconhecidos (LIST, JUNK, bext...)
// são pulados. Arquivo malformado ou truncado gera InvalidDataException; codificação,
// taxa, canais ou duração fora do suportado geram NotSupportedException. Os limites são
// conferidos pelo cabeçalho antes de alocar o PCM.
public static class SoundboardWavReader
{
    // Teto de amostras decodificadas (10 min estéreo a 48 kHz), além do teto de duração.
    public const long MaximumSamples = 48_000L * SoundboardClip.MaximumSeconds * 2;

    private const int MaximumFormatChunkBytes = 1024;
    private const ushort FormatPcm = 1;
    private const ushort FormatFloat = 3;
    private const ushort FormatExtensible = 0xFFFE;

    // Parte fixa do GUID KSDATAFORMAT_SUBTYPE_* (xxxxxxxx-0000-0010-8000-00AA00389B71), após o código de 2 bytes.
    private static ReadOnlySpan<byte> SubFormatTail =>
        [0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];

    public static SoundboardClip ReadFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    public static SoundboardClip Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("O fluxo precisa permitir leitura.", nameof(stream));
        try
        {
            return ReadCore(stream);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("O arquivo WAV termina antes do esperado.", exception);
        }
    }

    private static SoundboardClip ReadCore(Stream stream)
    {
        var (format, size) = ReadHeader(stream);
        return ReadData(stream, format, size);
    }

    // Lê o cabeçalho e deixa o fluxo no primeiro byte das amostras. Também serve à reprodução de gravações,
    // que lê o arquivo aos poucos. Um fluxo truncado no cabeçalho gera EndOfStreamException.
    internal static (WavFormat Format, uint Size) ReadHeader(Stream stream)
    {
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        if (header[..4].SequenceEqual("RF64"u8))
            throw new NotSupportedException("WAV RF64 (acima de 4 GB) não é suportado nos pads.");
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8))
            throw new InvalidDataException("O arquivo não é WAV (RIFF/WAVE).");

        WavFormat? format = null;
        Span<byte> chunk = stackalloc byte[8];
        while (true)
        {
            if (!TryReadChunkHeader(stream, chunk))
                throw new InvalidDataException("O arquivo WAV não tem bloco de dados.");
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (chunk[..4].SequenceEqual("fmt "u8))
            {
                if (format is not null) throw new InvalidDataException("O arquivo WAV tem dois blocos de formato.");
                if (size is < 16 or > MaximumFormatChunkBytes)
                    throw new InvalidDataException("O bloco de formato do WAV tem tamanho inválido.");
                var body = new byte[size];
                stream.ReadExactly(body);
                Skip(stream, size & 1);
                format = ParseFormat(body);
            }
            else if (chunk[..4].SequenceEqual("data"u8))
            {
                if (format is not { } known) throw new InvalidDataException("O bloco de dados do WAV vem antes do formato.");
                return (known, size);
            }
            else
            {
                // Blocos RIFF têm tamanho par: o byte de preenchimento acompanha o bloco ímpar.
                // Soma em long: um tamanho de 0xFFFFFFFF não pode transbordar para zero.
                Skip(stream, (long)size + (size & 1));
            }
        }
    }

    private static bool TryReadChunkHeader(Stream stream, Span<byte> chunk)
    {
        int read = stream.ReadAtLeast(chunk, chunk.Length, throwOnEndOfStream: false);
        if (read == 0) return false;
        if (read < chunk.Length) throw new EndOfStreamException();
        return true;
    }

    private static void Skip(Stream stream, long count)
    {
        if (count == 0) return;
        if (stream.CanSeek)
        {
            if (count > stream.Length - stream.Position) throw new EndOfStreamException();
            stream.Seek(count, SeekOrigin.Current);
            return;
        }
        Span<byte> buffer = stackalloc byte[512];
        while (count > 0)
        {
            int step = (int)Math.Min(count, buffer.Length);
            stream.ReadExactly(buffer[..step]);
            count -= step;
        }
    }

    private static WavFormat ParseFormat(ReadOnlySpan<byte> body)
    {
        ushort tag = BinaryPrimitives.ReadUInt16LittleEndian(body);
        int channels = BinaryPrimitives.ReadUInt16LittleEndian(body[2..]);
        uint sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(body[4..]);
        int blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(body[12..]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(body[14..]);
        if (tag == FormatExtensible)
        {
            if (body.Length < 40 || BinaryPrimitives.ReadUInt16LittleEndian(body[16..]) < 22)
                throw new InvalidDataException("O cabeçalho WAV extensível está incompleto.");
            var subFormat = body.Slice(24, 16);
            if (!subFormat[2..].SequenceEqual(SubFormatTail))
                throw new NotSupportedException("Subformato WAV não suportado nos pads.");
            tag = BinaryPrimitives.ReadUInt16LittleEndian(subFormat);
        }

        bool isFloat = tag switch
        {
            FormatPcm => false,
            FormatFloat => true,
            _ => throw new NotSupportedException("Codificação WAV não suportada nos pads (use PCM ou ponto flutuante)."),
        };
        if (channels == 0) throw new InvalidDataException("O WAV declara zero canais.");
        if (channels > SoundboardEngine.MaximumChannels)
            throw new NotSupportedException("O WAV tem mais canais do que os pads aceitam.");
        if (sampleRate is < 8_000 or > 192_000)
            throw new NotSupportedException("Taxa de amostragem do WAV fora de 8–192 kHz.");
        bool supportedBits = isFloat ? bits is 32 or 64 : bits is 8 or 16 or 24 or 32;
        if (!supportedBits) throw new NotSupportedException("Resolução do WAV não suportada nos pads.");
        if (blockAlign != channels * bits / 8)
            throw new InvalidDataException("O alinhamento de bloco do WAV não corresponde aos canais e bits.");
        return new WavFormat(isFloat, channels, (int)sampleRate, bits, blockAlign);
    }

    private static SoundboardClip ReadData(Stream stream, WavFormat format, uint size)
    {
        // Um byte final que não forma quadro completo é ignorado.
        long frames = size / format.BlockAlign;
        if (frames == 0) throw new InvalidDataException("O WAV não tem amostras.");
        long sampleCount = frames * format.Channels;
        if (frames > (long)format.SampleRate * SoundboardClip.MaximumSeconds || sampleCount > MaximumSamples)
            throw new NotSupportedException("O som excede a duração máxima de um pad.");
        if (stream.CanSeek && frames * format.BlockAlign > stream.Length - stream.Position)
            throw new EndOfStreamException();

        var samples = new float[sampleCount];
        int bytesPerSample = format.Bits / 8;
        int framesPerRead = Math.Max(1, 65_536 / format.BlockAlign);
        var buffer = new byte[framesPerRead * format.BlockAlign];
        long remaining = frames;
        int index = 0;
        while (remaining > 0)
        {
            int step = (int)Math.Min(remaining, framesPerRead);
            var bytes = buffer.AsSpan(0, step * format.BlockAlign);
            stream.ReadExactly(bytes);
            for (int offset = 0; offset < bytes.Length; offset += bytesPerSample)
                samples[index++] = Decode(bytes.Slice(offset, bytesPerSample), format);
            remaining -= step;
        }
        return SoundboardClip.FromOwned(samples, format.SampleRate, format.Channels);
    }

    private static float Decode(ReadOnlySpan<byte> bytes, WavFormat format) => (format.IsFloat, format.Bits) switch
    {
        (false, 8) => (bytes[0] - 128) / 128f,
        (false, 16) => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
        // 24 bits: monta o inteiro com sinal deslocando para o topo e de volta (extensão de sinal).
        (false, 24) => ((bytes[0] | bytes[1] << 8 | bytes[2] << 16) << 8 >> 8) / 8388608f,
        (false, _) => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f,
        (true, 32) => BinaryPrimitives.ReadSingleLittleEndian(bytes),
        (true, _) => (float)BinaryPrimitives.ReadDoubleLittleEndian(bytes),
    };

    internal readonly record struct WavFormat(bool IsFloat, int Channels, int SampleRate, int Bits, int BlockAlign);
}
