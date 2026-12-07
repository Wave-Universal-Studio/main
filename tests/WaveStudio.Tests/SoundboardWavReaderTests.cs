using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using WaveStudio.Audio.Soundboard;
using Xunit;

namespace WaveStudio.Tests;

// Leitor de WAV dos pads (F8-I2). Os arquivos são montados byte a byte no teste;
// nenhum áudio real é versionado ou lido do disco além de um arquivo temporário sintético.
public sealed class SoundboardWavReaderTests
{
    [Fact]
    public void DecodesIntegerPcmAtEveryResolution()
    {
        var pcm16 = Read(Riff(("fmt ", Fmt(1, 2, 48000, 16)), ("data", Bytes<short>(0, 16384, -32768, 32767))));
        Assert.Equal(48000, pcm16.SampleRate);
        Assert.Equal(2, pcm16.Channels);
        Assert.Equal(2, pcm16.Frames);
        Assert.Equal(new[] { 0f, .5f, -1f, 32767 / 32768f }, Samples(pcm16));

        var pcm8 = Read(Riff(("fmt ", Fmt(1, 1, 44100, 8)), ("data", new byte[] { 128, 255, 0 })));
        Assert.Equal(44100, pcm8.SampleRate);
        Assert.Equal(new[] { 0f, 127 / 128f, -1f }, Samples(pcm8));

        var pcm24 = Read(Riff(("fmt ", Fmt(1, 1, 96000, 24)),
            ("data", new byte[] { 0, 0, 0x40, 0, 0, 0x80, 0xFF, 0xFF, 0x7F, 0xFF, 0xFF, 0xFF })));
        Assert.Equal(new[] { .5f, -1f, 8388607 / 8388608f, -1 / 8388608f }, Samples(pcm24));

        var pcm32 = Read(Riff(("fmt ", Fmt(1, 1, 48000, 32)), ("data", Bytes(int.MinValue, 1 << 30))));
        Assert.Equal(new[] { -1f, .5f }, Samples(pcm32));
    }

    [Fact]
    public void DecodesFloatAndSanitizesInvalidSamples()
    {
        var float32 = Read(Riff(("fmt ", Fmt(3, 2, 48000, 32)), ("data", Bytes(.25f, float.NaN, 2f, -.5f))));
        Assert.Equal(new[] { .25f, 0f, 1f, -.5f }, Samples(float32));

        var float64 = Read(Riff(("fmt ", Fmt(3, 1, 48000, 64)), ("data", Bytes(.25, -.75))));
        Assert.Equal(new[] { .25f, -.75f }, Samples(float64));
    }

    [Fact]
    public void ReadsExtensibleHeadersWithPcmAndFloatSubformats()
    {
        var pcm = Read(Riff(("fmt ", FmtExtensible(1, 2, 48000, 16)), ("data", Bytes<short>(16384, -16384))));
        Assert.Equal(new[] { .5f, -.5f }, Samples(pcm));

        var ieee = Read(Riff(("fmt ", FmtExtensible(3, 1, 48000, 32)), ("data", Bytes(.125f))));
        Assert.Equal(new[] { .125f }, Samples(ieee));
    }

    [Fact]
    public void SkipsUnknownChunksAndIgnoresAnIncompleteFinalFrame()
    {
        var wav = Riff(("JUNK", new byte[4]), ("fmt ", Fmt(1, 1, 48000, 16)), ("LIST", new byte[3]),
            ("data", new byte[] { 0x00, 0x40, 0x01 }), ("LIST", new byte[2]));

        var seekable = Read(wav);
        using var forwardOnly = new ForwardOnlyStream(wav);
        var streamed = SoundboardWavReader.Read(forwardOnly);

        Assert.Equal(1, seekable.Frames);
        Assert.Equal(new[] { .5f }, Samples(seekable));
        Assert.Equal(new[] { .5f }, Samples(streamed));
    }

    [Fact]
    public void RejectsMalformedFiles()
    {
        var valid = Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("data", new byte[100]));
        var riffx = (byte[])valid.Clone();
        riffx[3] = (byte)'X';
        var avi = (byte[])valid.Clone();
        Encoding.ASCII.GetBytes("AVI ").CopyTo(avi, 8);
        var extensibleWithoutSize = FmtExtensible(1, 1, 48000, 16);
        BinaryPrimitives.WriteUInt16LittleEndian(extensibleWithoutSize.AsSpan(16), 0);
        var hugeChunk = Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("LIST", new byte[8]));
        BinaryPrimitives.WriteUInt32LittleEndian(hugeChunk.AsSpan(40), 0xFFFFFFFF);

        byte[][] malformed =
        [
            [1, 2, 3],
            riffx,
            avi,
            Riff(("fmt ", Fmt(1, 1, 48000, 16))),
            Riff(("data", new byte[2]), ("fmt ", Fmt(1, 1, 48000, 16))),
            Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("fmt ", Fmt(1, 1, 48000, 16)), ("data", new byte[2])),
            Riff(("fmt ", new byte[14]), ("data", new byte[2])),
            Riff(("fmt ", Fmt(1, 2, 48000, 16, blockAlign: 2)), ("data", new byte[4])),
            Riff(("fmt ", Fmt(1, 0, 48000, 16)), ("data", new byte[4])),
            Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("data", Array.Empty<byte>())),
            Riff(("fmt ", extensibleWithoutSize), ("data", new byte[2])),
            valid[..^90],
            [.. Riff(("fmt ", Fmt(1, 1, 48000, 16))), 1, 2, 3],
            hugeChunk,
        ];

        Assert.All(malformed, bytes => Assert.Throws<InvalidDataException>(() => Read(bytes)));
        using var truncatedForwardOnly = new ForwardOnlyStream(valid[..^90]);
        Assert.Throws<InvalidDataException>(() => SoundboardWavReader.Read(truncatedForwardOnly));
    }

    [Fact]
    public void RejectsUnsupportedFormatsBeforeAllocatingPcm()
    {
        var rf64 = Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("data", new byte[2]));
        Encoding.ASCII.GetBytes("RF64").CopyTo(rf64, 0);
        var unknownSubFormat = FmtExtensible(1, 1, 48000, 16);
        unknownSubFormat[^1] ^= 0xFF;
        var tooLong = Riff(("fmt ", Fmt(1, 1, 8000, 16)), ("data", new byte[4]));
        BinaryPrimitives.WriteUInt32LittleEndian(tooLong.AsSpan(40), 0xFFFFFFF0);

        byte[][] unsupported =
        [
            rf64,
            Riff(("fmt ", Fmt(2, 1, 48000, 16)), ("data", new byte[2])),
            Riff(("fmt ", unknownSubFormat), ("data", new byte[2])),
            Riff(("fmt ", Fmt(1, 1, 48000, 12)), ("data", new byte[2])),
            Riff(("fmt ", Fmt(3, 1, 48000, 16)), ("data", new byte[2])),
            Riff(("fmt ", Fmt(1, 9, 48000, 16)), ("data", new byte[18])),
            Riff(("fmt ", Fmt(1, 1, 4000, 16)), ("data", new byte[2])),
            Riff(("fmt ", Fmt(1, 1, 384000, 16)), ("data", new byte[2])),
            tooLong,
        ];

        Assert.All(unsupported, bytes => Assert.Throws<NotSupportedException>(() => Read(bytes)));
    }

    [Fact]
    public void ReadFileSharesTheFileForReadingAndLeavesItUnchanged()
    {
        var wav = Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("data", Bytes<short>(8192, -8192)));
        string path = Path.Combine(Path.GetTempPath(), $"wavestudio-pad-{Guid.NewGuid():N}.wav");
        File.WriteAllBytes(path, wav);
        try
        {
            SoundboardClip clip;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                clip = SoundboardWavReader.ReadFile(path);

            Assert.Equal(new[] { .25f, -.25f }, Samples(clip));
            Assert.Equal(wav, File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Throws<ArgumentException>(() => SoundboardWavReader.ReadFile(" "));
        Assert.Throws<FileNotFoundException>(() => SoundboardWavReader.ReadFile(path));
    }

    [Fact]
    public void DecodedClipPlaysThroughTheEngineUnchanged()
    {
        var clip = Read(Riff(("fmt ", Fmt(1, 1, 48000, 16)), ("data", Bytes<short>(8192, -8192))));
        var engine = new SoundboardEngine(48000, 1);
        engine.SetPad(0, new SoundboardPad(clip));
        engine.Press(0);
        float[] block = new float[3];

        engine.Render(block);

        Assert.Equal(new[] { .25f, -.25f, 0f }, block);
        float[] tooSmall = new float[1];
        Assert.Throws<ArgumentException>(() => clip.CopySamples(tooSmall));
    }

    private static SoundboardClip Read(byte[] wav) => SoundboardWavReader.Read(new MemoryStream(wav));

    private static float[] Samples(SoundboardClip clip)
    {
        var samples = new float[clip.SampleCount];
        clip.CopySamples(samples);
        return samples;
    }

    private static byte[] Bytes<T>(params T[] values) where T : struct => MemoryMarshal.AsBytes(values.AsSpan()).ToArray();

    private static byte[] Riff(params (string Id, byte[] Body)[] chunks)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8);
            writer.Write(0u);
            writer.Write("WAVE"u8);
            foreach (var (id, body) in chunks)
            {
                writer.Write(Encoding.ASCII.GetBytes(id));
                writer.Write((uint)body.Length);
                writer.Write(body);
                if (body.Length % 2 == 1) writer.Write((byte)0);
            }
        }
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        return bytes;
    }

    private static byte[] Fmt(ushort tag, int channels, int rate, int bits, int? blockAlign = null)
    {
        int align = blockAlign ?? channels * bits / 8;
        var body = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(body, tag);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), (ushort)channels);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), (uint)rate);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8), (uint)(rate * align));
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(12), (ushort)align);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(14), (ushort)bits);
        return body;
    }

    // WAVE_FORMAT_EXTENSIBLE com o GUID KSDATAFORMAT_SUBTYPE_PCM (1) ou _IEEE_FLOAT (3).
    private static byte[] FmtExtensible(ushort subFormat, int channels, int rate, int bits)
    {
        var body = new byte[40];
        Fmt(0xFFFE, channels, rate, bits).CopyTo(body, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(16), 22);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(18), (ushort)bits);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(24), subFormat);
        byte[] tail = [0x00, 0x00, 0x00, 0x00, 0x10, 0x00, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];
        tail.CopyTo(body, 26);
        return body;
    }

    // Fluxo sem busca, como uma leitura de rede ou de arquivo compactado.
    private sealed class ForwardOnlyStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream inner = new(bytes);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
