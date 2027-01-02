using System.Buffers.Binary;
using System.Text;
using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Carga do banco de pads salvo no motor do soundboard (F8-I5). Só WAV sintéticos montados
// byte a byte em uma pasta temporária, ou um leitor substituto que lança a exceção desejada.
// Nenhum dispositivo é aberto, nada é renderizado para saída física e nenhum áudio real é lido.
public sealed class SoundboardBankLoadTests
{
    [Fact]
    public void LoadsFilesReadOnlyAndAppliesEveryPadAtOnce()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-bank-");
        try
        {
            string first = WriteFile(folder, "Aplausos.wav", Wav(48_000, 2, 16384, -16384, 8192, 0));
            string second = WriteFile(folder, "Risos.wav", Wav(48_000, 1, -8192, 16384));
            byte[] original = File.ReadAllBytes(first);
            var bank = new SoundboardPreferences([
                Pad(first, SoundboardPlaybackMode.Loop, -6, 3),
                Pad(null),
                Pad(second, SoundboardPlaybackMode.Toggle, 0, null),
            ]);
            var engine = new SoundboardEngine(48_000, 2, padCount: 4);
            var stale = new SoundboardPad(new SoundboardClip([.5f, .5f], 48_000, 2));
            engine.SetPad(1, stale);
            engine.SetPad(3, stale);

            var load = SoundboardBankLoad.Prepare(bank, engine);

            Assert.Equal(new[] { SoundboardPadLoadStatus.Loaded, SoundboardPadLoadStatus.Empty, SoundboardPadLoadStatus.Loaded },
                load.Statuses);
            Assert.Equal(2, load.LoadedCount);
            // O preparo não altera o motor; só ApplyTo troca os pads.
            Assert.Null(engine.GetPad(0));
            Assert.Same(stale, engine.GetPad(3));

            load.ApplyTo(engine);
            var loop = engine.GetPad(0)!;
            Assert.Equal(SoundboardPlaybackMode.Loop, loop.Mode);
            Assert.Equal(-6, loop.VolumeDb);
            Assert.Equal(3, loop.ExclusiveGroup);
            Assert.Equal(new[] { .5f, -.5f, .25f, 0f }, Samples(loop.Clip));
            var toggle = engine.GetPad(2)!;
            Assert.Equal(SoundboardPlaybackMode.Toggle, toggle.Mode);
            Assert.Null(toggle.ExclusiveGroup);
            Assert.Equal(1, toggle.Clip.Channels);
            Assert.Equal(new[] { -.25f, .5f }, Samples(toggle.Clip));
            // Pad sem arquivo e pad além do banco não guardam o som de antes.
            Assert.Null(engine.GetPad(1));
            Assert.Null(engine.GetPad(3));
            Assert.Equal(SoundboardPadState.Empty, engine.GetState(3));
            // O arquivo de som continua idêntico.
            Assert.Equal(original, File.ReadAllBytes(first));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void CutTrimsAndFadesInMemoryAndRejectsATrimLongerThanTheSound()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-bank-");
        try
        {
            // 480 quadros a 48 kHz = 10 ms, todos em 0,5.
            string path = WriteFile(folder, "Longo.wav", Wav(48_000, 1, Enumerable.Repeat((short)16384, 480).ToArray()));
            byte[] original = File.ReadAllBytes(path);
            SoundboardPadPreferences Cut(int trimStart, int trimEnd, int fadeIn, int fadeOut) =>
                new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, path, new(trimStart, trimEnd, fadeIn, fadeOut));
            var bank = new SoundboardPreferences([Cut(2, 3, 1, 1), Cut(5, 5, 0, 0), Cut(0, 0, 60_000, 60_000)]);

            var load = SoundboardBankLoad.Prepare(bank, new SoundboardEngine(48_000, 2, padCount: 3));

            Assert.Equal(new[] { SoundboardPadLoadStatus.Loaded, SoundboardPadLoadStatus.TrimTooLong,
                SoundboardPadLoadStatus.Loaded }, load.Statuses);
            float[] edited = Samples(load.GetPreparedPad(0)!.Clip);
            Assert.Equal(240, edited.Length); // 10 ms - 2 ms - 3 ms.
            Assert.Equal(0f, edited[0]);
            Assert.Equal(.25f, edited[24]); // Metade da rampa de entrada de 48 quadros.
            Assert.Equal(.5f, edited[120]);
            Assert.Equal(0f, edited[^1]);
            Assert.Null(load.GetPreparedPad(1));
            // Rampa maior que o trecho: a de entrada ocupa o som todo e a de saída fica de fora.
            float[] longFade = Samples(load.GetPreparedPad(2)!.Clip);
            Assert.Equal(480, longFade.Length);
            Assert.Equal(.25f, longFade[240]);
            Assert.True(longFade[^1] > .49f);
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void NormalizeMeasuresTheCutSoundAndNeverChangesTheFile()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-bank-");
        try
        {
            // 10 ms em 0,5 seguidos de 10 ms em 0,125.
            string path = WriteFile(folder, "Baixo.wav", Wav(48_000, 1,
                [.. Enumerable.Repeat((short)16384, 480), .. Enumerable.Repeat((short)4096, 480)]));
            byte[] original = File.ReadAllBytes(path);
            SoundboardPadPreferences Normalized(SoundboardPadCut? cut) =>
                new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, path, cut, normalize: true);
            var bank = new SoundboardPreferences([Normalized(null), Normalized(new(10, 0, 0, 0))]);

            var load = SoundboardBankLoad.Prepare(bank, new SoundboardEngine(48_000, 2, padCount: 2));

            float target = MathF.Pow(10, -1 / 20f);
            float[] whole = Samples(load.GetPreparedPad(0)!.Clip);
            Assert.Equal(target, whole[0], 4);
            Assert.Equal(target / 4, whole[^1], 4);
            // Com o começo cortado, o pico é o do trecho que sobra, não o do arquivo.
            float[] tail = Samples(load.GetPreparedPad(1)!.Clip);
            Assert.Equal(480, tail.Length);
            Assert.All(tail, sample => Assert.Equal(target, sample, 4));
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void PitchAndSpeedApplyAfterTheCutAndNeverChangeTheFile()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-bank-");
        try
        {
            string path = WriteFile(folder, "Nivel.wav", Wav(48_000, 1, [.. Enumerable.Repeat((short)16384, 4800)]));
            byte[] original = File.ReadAllBytes(path);
            SoundboardPadPreferences Pad(int pitch, int? speed) => new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null,
                path, new(10, 0, 0, 0), pitch: pitch, speedPercent: speed);
            var bank = new SoundboardPreferences([Pad(0, 200), Pad(3, null), Pad(-3, 50)]);

            var load = SoundboardBankLoad.Prepare(bank, new SoundboardEngine(48_000, 2, padCount: 3));

            // 100 ms menos 10 ms de corte; a velocidade divide ou multiplica o que sobra.
            Assert.Equal(2160, load.GetPreparedPad(0)!.Clip.Frames);
            Assert.Equal(4320, load.GetPreparedPad(1)!.Clip.Frames);
            Assert.Equal(8640, load.GetPreparedPad(2)!.Clip.Frames);
            Assert.Equal(original, File.ReadAllBytes(path));

            // Som e motor em 96 kHz: o tom não é processado nessa taxa e o pad fica sem som, sem ignorar o ajuste.
            string high = WriteFile(folder, "Alta.wav", Wav(96_000, 1, [.. Enumerable.Repeat((short)16384, 960)]));
            var refused = SoundboardBankLoad.Prepare(new SoundboardPreferences([
                new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, high, pitch: 2)]),
                new SoundboardEngine(96_000, 2, padCount: 1));
            Assert.Equal(SoundboardPadLoadStatus.Unsupported, refused.Statuses[0]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void FailedFilesLeaveOnlyTheirPadEmpty()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-bank-");
        try
        {
            string missingFile = Path.Combine(folder.FullName, "Sumiu.wav");
            string missingFolder = Path.Combine(folder.FullName, "Pasta removida", "Som.wav");
            string notWav = WriteFile(folder, "Texto.wav", Encoding.ASCII.GetBytes("isto não é um WAV"));
            string truncated = WriteFile(folder, "Cortado.wav", Wav(48_000, 1, 1, 2, 3)[..^2]);
            string encoded = WriteFile(folder, "Comprimido.wav", Encode(48_000, 1, [0, 0], formatTag: 2));
            string oddRate = WriteFile(folder, "Taxa.wav", Wav(22_050, 1, 100, 200));
            string surround = WriteFile(folder, "Surround.wav", Wav(48_000, 6, 1, 2, 3, 4, 5, 6));
            string good = WriteFile(folder, "Bom.wav", Wav(48_000, 2, 16384, 16384));
            var bank = new SoundboardPreferences([
                Pad(missingFile), Pad(missingFolder), Pad(notWav), Pad(truncated),
                Pad(encoded), Pad(oddRate), Pad(surround), Pad(good),
            ]);
            var engine = new SoundboardEngine(48_000, 2, padCount: 8);

            var load = SoundboardBankLoad.Prepare(bank, engine);
            load.ApplyTo(engine);

            Assert.Equal(new[]
            {
                SoundboardPadLoadStatus.Missing, SoundboardPadLoadStatus.Missing,
                SoundboardPadLoadStatus.Invalid, SoundboardPadLoadStatus.Invalid,
                SoundboardPadLoadStatus.Unsupported, SoundboardPadLoadStatus.Unsupported,
                SoundboardPadLoadStatus.Unsupported, SoundboardPadLoadStatus.Loaded,
            }, load.Statuses);
            for (int index = 0; index < 7; index++)
                Assert.Equal(SoundboardPadState.Empty, engine.GetState(index));
            Assert.Equal(SoundboardPadState.Idle, engine.GetState(7));
            Assert.Equal(new[] { .5f, .5f }, Samples(engine.GetPad(7)!.Clip));
            // Nenhum arquivo foi criado para os caminhos ausentes.
            Assert.False(File.Exists(missingFile));
            Assert.False(Directory.Exists(Path.GetDirectoryName(missingFolder)));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ConvertsMeasuredRatesToTheEngineRate()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-bank-");
        try
        {
            var tone = new short[441];
            for (int i = 0; i < tone.Length; i++) tone[i] = (short)(8000 * Math.Sin(2 * Math.PI * 1000 * i / 44_100.0));
            string path = WriteFile(folder, "Tom 44k.wav", Wav(44_100, 1, tone));
            var engine = new SoundboardEngine(48_000, 2);

            var load = SoundboardBankLoad.Prepare(new SoundboardPreferences([Pad(path)]), engine);
            load.ApplyTo(engine);

            Assert.Equal(new[] { SoundboardPadLoadStatus.Loaded }, load.Statuses);
            var clip = engine.GetPad(0)!.Clip;
            Assert.Equal(48_000, clip.SampleRate);
            Assert.Equal(1, clip.Channels);
            // ceil(441 × 48000 / 44100) = 480 quadros.
            Assert.Equal(480, clip.Frames);
            Assert.True(engine.CanPlay(clip));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void ClassifiesReadFailuresAndPropagatesUnexpectedErrors()
    {
        (string Path, Exception Error)[] failures =
        [
            (@"C:\Sons\Arquivo.wav", new FileNotFoundException()),
            (@"C:\Sons\Pasta\Som.wav", new DirectoryNotFoundException()),
            (@"E:\Removivel\Som.wav", new DriveNotFoundException()),
            (@"C:\Sons\Bloqueado.wav", new UnauthorizedAccessException()),
            (@"C:\Sons\EmUso.wav", new IOException("compartilhamento")),
            (@"C:\Sons\Longo.wav", new PathTooLongException()),
            (@"C:\Sons\Ruim.wav", new InvalidDataException()),
            (@"C:\Sons\Mp3.wav", new NotSupportedException()),
        ];
        var bank = new SoundboardPreferences(failures.Select(failure => Pad(failure.Path)).ToArray());
        var engine = new SoundboardEngine(48_000, 2, padCount: 8);

        var load = SoundboardBankLoad.Prepare(bank, engine,
            path => throw failures.Single(failure => failure.Path == path).Error);

        Assert.Equal(new[]
        {
            SoundboardPadLoadStatus.Missing, SoundboardPadLoadStatus.Missing, SoundboardPadLoadStatus.Missing,
            SoundboardPadLoadStatus.Unreadable, SoundboardPadLoadStatus.Unreadable, SoundboardPadLoadStatus.Unreadable,
            SoundboardPadLoadStatus.Invalid, SoundboardPadLoadStatus.Unsupported,
        }, load.Statuses);
        Assert.Equal(0, load.LoadedCount);

        // Falha fora das categorias de arquivo é erro de programação: propaga e o motor não muda.
        var kept = new SoundboardPad(new SoundboardClip([.1f, .1f], 48_000, 2));
        engine.SetPad(0, kept);
        Assert.Throws<InvalidOperationException>(() =>
            SoundboardBankLoad.Prepare(bank, engine, _ => throw new InvalidOperationException()));
        Assert.Same(kept, engine.GetPad(0));
    }

    [Fact]
    public void PadsBeyondTheEngineAreNotReadAndApplyChecksTheEngine()
    {
        var read = new List<string>();
        var bank = new SoundboardPreferences([Pad(@"C:\Sons\A.wav"), Pad(@"C:\Sons\B.wav"), Pad(@"C:\Sons\C.wav")]);
        var engine = new SoundboardEngine(48_000, 1, padCount: 2);

        var load = SoundboardBankLoad.Prepare(bank, engine, path =>
        {
            read.Add(path);
            return new SoundboardClip([.25f, -.25f], 48_000, 1);
        });

        Assert.Equal(new[] { SoundboardPadLoadStatus.Loaded, SoundboardPadLoadStatus.Loaded, SoundboardPadLoadStatus.NoSlot },
            load.Statuses);
        Assert.Equal(new[] { @"C:\Sons\A.wav", @"C:\Sons\B.wav" }, read);
        Assert.NotNull(load.GetPreparedPad(1));

        // A carga só vale para o próprio motor do preparo, mesmo que outro tenha o mesmo formato.
        var other = new SoundboardEngine(48_000, 1, padCount: 2);
        Assert.Throws<ArgumentException>(() => load.ApplyTo(other));
        Assert.Null(other.GetPad(0));
        Assert.Throws<ArgumentNullException>(() => load.ApplyTo(null!));
        Assert.Throws<ArgumentNullException>(() => SoundboardBankLoad.Prepare(null!, engine));
        Assert.Throws<ArgumentNullException>(() => SoundboardBankLoad.Prepare(bank, null!));
        Assert.Throws<ArgumentNullException>(() => SoundboardBankLoad.Prepare(bank, engine, null!));

        // Status é cópia defensiva.
        load.Statuses[0] = SoundboardPadLoadStatus.Empty;
        Assert.Equal(SoundboardPadLoadStatus.Loaded, load.Statuses[0]);

        // Banco vazio esvazia o motor.
        load.ApplyTo(engine);
        Assert.NotNull(engine.GetPad(0));
        var empty = SoundboardBankLoad.Prepare(new SoundboardPreferences(), engine);
        Assert.Empty(empty.Statuses);
        empty.ApplyTo(engine);
        Assert.Null(engine.GetPad(0));
        Assert.Null(engine.GetPad(1));
    }

    [Fact]
    public void ApplyingReplacesPlayingPadsWithTheEngineRamp()
    {
        var engine = new SoundboardEngine(48_000, 1, padCount: 1);
        engine.SetPad(0, new SoundboardPad(new SoundboardClip(Enumerable.Repeat(.5f, 4_800).ToArray(), 48_000, 1),
            SoundboardPlaybackMode.Loop));
        Assert.Equal(SoundboardCommandResult.Started, engine.Press(0));
        var block = new float[64];
        engine.Render(block);
        Assert.Equal(1, engine.ActiveVoices);

        SoundboardBankLoad.Prepare(new SoundboardPreferences([Pad(null)]), engine).ApplyTo(engine);

        Assert.Equal(SoundboardPadState.Empty, engine.GetState(0));
        // A voz anterior termina com a rampa de 5 ms em vez de cortar o som.
        var tail = new float[engine.RampFrames * 2];
        engine.Render(tail);
        Assert.Equal(0, engine.ActiveVoices);
        Assert.Equal(.5f, tail[0]);
        Assert.InRange(tail[engine.RampFrames - 1], 0.0001f, .01f);
        Assert.Equal(0f, tail[^1]);
    }

    private static SoundboardPadPreferences Pad(string? path, SoundboardPlaybackMode mode = SoundboardPlaybackMode.OneShot,
        double volumeDb = 0, int? group = null) =>
        new("Pad", "#00AAFF", mode, volumeDb, group, path);

    private static string WriteFile(DirectoryInfo folder, string name, byte[] bytes)
    {
        string path = Path.GetFullPath(Path.Combine(folder.FullName, name));
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static float[] Samples(SoundboardClip clip)
    {
        var samples = new float[clip.SampleCount];
        clip.CopySamples(samples);
        return samples;
    }

    // WAV PCM 16 bits mínimo (fmt + data). formatTag diferente de 1 simula codificação comprimida.
    private static byte[] Wav(int rate, int channels, params short[] samples) => Encode(rate, channels, samples, formatTag: 1);

    private static byte[] Encode(int rate, int channels, short[] samples, ushort formatTag)
    {
        int blockAlign = channels * 2;
        var bytes = new byte[44 + samples.Length * 2];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), formatTag);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), (ushort)channels);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), (uint)rate);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), (uint)(rate * blockAlign));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), (ushort)blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), 16);
        "data"u8.CopyTo(bytes.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), (uint)(samples.Length * 2));
        for (int i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(44 + i * 2), samples[i]);
        return bytes;
    }
}
