using System.Buffers.Binary;
using NAudio.Wave;

namespace WaveStudio.Audio.Recording;

// Cabeçalho WAV canônico de 44 bytes (PCM de 16 bits ou ponto flutuante de 32), usado pela cópia do teste
// de microfone e pela gravação em arquivo.
internal static class WavHeader
{
    public const int Bytes = 44;

    public static void Write(Span<byte> header, WaveFormat format, int dataLength)
    {
        header = header[..Bytes];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], Bytes - 8 + dataLength);
        "WAVEfmt "u8.CopyTo(header[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], (short)(format.Encoding == WaveFormatEncoding.IeeeFloat ? 3 : 1));
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], (short)format.Channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], format.SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], format.AverageBytesPerSecond);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], (short)format.BlockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], (short)format.BitsPerSample);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], dataLength);
    }
}
