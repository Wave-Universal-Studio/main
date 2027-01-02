using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// MP3 sintético gerado para os testes (ffmpeg/libmp3lame, sem material de terceiros): 0,25 s, 44,1 kHz,
// estéreo, 64 kbps, tom de 440 Hz com amplitude 0,5 só no canal esquerdo, com um cabeçalho ID3v2.
internal static class SoundboardMp3Fixture
{
    private const string Data =
        "SUQzAwAAAAAANFRJVDIAAAAHAAAAdGVzdGUAVFNTRQAAAA8AAABMYXZmNjAuMTYuMTAxAAAAAAAAAAAAAAD/+1AAAAAAAAAAAAAA" +
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAABJbmZvAAAADwAAAAsAAAnKACoqKioqKioqKj8/Pz8/Pz8/P1VVVVVVVVVVVWpqampqampq" +
        "an9/f39/f39/f5WVlZWVlZWVlaqqqqqqqqqqqr+/v7+/v7+/v9XV1dXV1dXV1erq6urq6urq6v///////////wAAAABMYXZjNjAu" +
        "MzEAAAAAAAAAAAAAAAAkBC8AAAAAAAAJylfs9DMAAAAAAAAAAAAAAAAAAAAA//tQBAAAATIEW+0MIAwAAA0goAABCpitdbmWgBAA" +
        "ADSDAAAAAABKbjlFsgDu5wIAAAZB8HwfPggCAIawf5R3J//fynn+U8/0e/oABA++AwGA4HA4HA4AArJPetr4knzkxz1aPPNY01mh" +
        "dfrYTUFd8FZE+Ey/EuJEeo4f8dwwwlxIj1/8cJkPYexiXf/y6ZF4vIl0u/ywNCUJA1/xKEgaAAAACHAAAABlLKTAABRwABCBhuDv" +
        "Jq0YZiwF5g4BoBAYwDAIBAUzrvu7ZkDgDWwAAP/7UgQYi/FcCM93dAAKAAANIOAAAQUAISyNe0JoAAA0gAAABMmZNxKMKURk0tJD" +
        "TSXEbMKYFY4LEzJ0yhgybswYF+LdIGCVAAIAADDijFFTKrjabzCXGENGzGA0TxejCIBdNEYs6a5xxagJ1trMus9GBIgxMRM2ODd4" +
        "0xLh2jgr64N/gdwxNQnzhGQzxGMzPzMngxYWYPLKcDHKAAAFAAAAmBFGIPmfoGDMJaZoM3ZmUCSmC6CEYhorGoZ18DnPLaitrgcA" +
        "aeBgBlSpvIRhWiBm//tSBEUL8UoJSsNeyJwAAA0gAAABBUQhJQ37YmgAADSAAAAEnRC2aZYgphXAnHDYmXPmQNGRfmBBvxbpAwTV" +
        "AAAFAABAAAWYc8ZymYMYmRmOT2GYOJYYKwI5hIj6bQHboQ15rMWs9FwEUU3AQDzswXAhjLvS0MtoIYwXwIT5AwGApQJpISX4U4GO" +
        "AQABgA5gyBilJo8hg2C0mbLcOZpgsJgvgrAAtAcaQpvwA5pvbVnoQOzKg2NSoc5xJjC4Q6c0v5w3NKLDrzC5gVg6S9zT7BP/+1IE" +
        "cYvxQQlLo17AmAAADSAAAAEFACEsjXtCaAAANIAAAARBLIz3PTI5bAwEa3GKekEqTEFNRTMuMTAwqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqMhygMijfMs1kNKKzMKpIRDR8P/o0XUgcMJeCZzNLOM+C83mijlUnNkFUFFZLl1pDbFvu" +
        "AxoGcpGmyCaHbdBmNAD1x1HPT4dJsPhGNGhe53pGhrw5Bpq15pBcBlkdhhKDZcBc7sP/L7HbP//7UgSfi/E+CUujXsCYAAANIAAA" +
        "AQRoITSMewJoAAA0gAAABP/s//////01TEFNRTMuMTAwVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVUxwIsxxMIyQTszxmQwjAddM7j5BTOehzkwe0IkMgL8zmFjaxtODvA1eQggip9PLPWKSJCzRAkjdVTT1CtjHhyEU8Mr" +
        "7dO+hIYzHjg0A9ln02rg01UfQ051kzBRUwoCQEgCpg1t/IxPmV/6//tSBNCL8TUIyyteyJwAAA0gAAABBfglGA5/gmgAADSAAAAE" +
        "/9f//////cpMQU1FMy4xMDCqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqjG8ijGwxTIl" +
        "PjOCbzCDR3gzf7nOM2dHVDByAjExSyDPQHNtmI4Y4TWQ9CCUpF5p23UBkdNFyDN3E0PW6LMegHwjxb+vQ8D4fiMelDHT2acDaKDj" +
        "Ud+zSbYjLJGDCUJQYACt7WH/l84aV/r/+1IE4g/xmAlEg7/gmAAADSAAAAEHzCsMDv+iQAAANIAAAAS/1f/////99TGwizGkxjH5" +
        "QzNGdjB5h5EzRPqHMy0HbzBoQjwwc1QyDG4CycRZxrUbBhJUk8s9YIkAASS221oAAsmWXV+YEDRiQuHrrmeLTJkcUhwnMBhEwaBz" +
        "AoFMGiMwQGjDAQCARSwQhLQfWO66wBgMalA5Cb5ugbBLcVvAR2PpUJWJ7mxxsMXQhlHstmW3UvboXLSvjTDHUeNQNg7MACEteyeO" +
        "MMYg1yKXY//7UgTiD/GKCUUDv+CaAAANIAAAAQgEKQoO/6JAAAA0gAAABBZlcP5Sh/IpNs4cScrxun7+eGGHN16e3qnp+gHXh78B" +
        "GDv/wBVMQU1FMy4xMDBVVVVVVVVVVVVVVVVVVVVVAAAbDYjEgkEYYBAIAAM6FTfdZ0oV/ngrBjY84MR/zKWE0A6RZYl/iXJzhMCh" +
        "//OxE5MSWKDK3f/zFbQllEJQlKYZpI7//5iiBYMgAVmTXq4drb///0kEwVAl8rRYZcy/X////+/8Wh2NQ1H4Y/mQ//tSBOIP8YkJ" +
        "RQO/4JoAAA0gAAABCAgpCg7/okAAADSAAAAECKkn/5YJEXJMQU1FMy4xMDCqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqr/+1IE/4DxhQlFA7/gmgAADSAAAAETFLtB" +
        "tcwAOAAANIKAAASqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqv/7UgTkgAO1KtLubyAEAAANIMAAAAAAAaQcAAAgAAA0g4AABKqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq" +
        "qqqqqqqqqqqqqqqqqqqqqqqq";

    public static byte[] Bytes() => Convert.FromBase64String(Data);

    public static string Write(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, Bytes());
        return path;
    }
}

// Leitor de MP3 dos pads (F8-I13). Usa o decodificador do Windows sobre o MP3 sintético acima e sobre
// bytes inválidos em pasta temporária. Nenhum dispositivo é aberto.
public sealed class SoundboardMp3ReaderTests
{
    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public void DecodesTheSyntheticToneWithoutTouchingTheFile()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-mp3-");
        try
        {
            string path = SoundboardMp3Fixture.Write(folder.FullName, "Tom.MP3");

            var clip = SoundboardFileReader.ReadFile(path);

            Assert.Equal(44_100, clip.SampleRate);
            Assert.Equal(2, clip.Channels);
            // 11.025 quadros de som, mais ou menos o silêncio das pontas que o decodificador mantiver.
            Assert.InRange(clip.Frames, 9_000, 14_000);
            var samples = new float[clip.SampleCount];
            clip.CopySamples(samples);
            Assert.InRange(Rms(samples, 0), .25, .40);
            Assert.InRange(Rms(samples, 1), 0, .02);
            Assert.Equal(SoundboardMp3Fixture.Bytes(), File.ReadAllBytes(path));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [Trait("Category", "WindowsIntegration")]
    [InlineData("")]
    [InlineData("isto não é um arquivo de som")]
    public void RejectsContentThatIsNotMp3(string content)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        Assert.Throws<InvalidDataException>(() => SoundboardMp3Reader.Read(stream));
    }

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public void StopsDecodingAtTheLimit()
    {
        using var stream = new MemoryStream(SoundboardMp3Fixture.Bytes());
        Assert.Throws<NotSupportedException>(() => SoundboardMp3Reader.Read(stream, maximumSamples: 1_000));
    }

    [Fact]
    public void MissingFileKeepsTheFileSystemError()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-mp3-");
        try
        {
            Assert.Throws<FileNotFoundException>(() => SoundboardFileReader.ReadFile(Path.Combine(folder.FullName, "nao.mp3")));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public void BankLoadConvertsTheMp3AndKeepsABrokenOneOnItsPad()
    {
        var folder = Directory.CreateTempSubdirectory("wavestudio-mp3-");
        try
        {
            string good = SoundboardMp3Fixture.Write(folder.FullName, "Tom.mp3");
            string broken = Path.Combine(folder.FullName, "Quebrado.mp3");
            File.WriteAllText(broken, "x");
            var bank = new SoundboardPreferences([
                new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, good),
                new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, broken)]);
            var engine = new SoundboardEngine(48_000, 2, padCount: 2);

            var load = SoundboardBankLoad.Prepare(bank, engine);
            load.ApplyTo(engine);

            Assert.Equal(new[] { SoundboardPadLoadStatus.Loaded, SoundboardPadLoadStatus.Invalid }, load.Statuses);
            Assert.Equal(48_000, engine.GetPad(0)!.Clip.SampleRate);
            Assert.InRange(engine.GetPad(0)!.Clip.Duration.TotalSeconds, .20, .32);
            Assert.Null(engine.GetPad(1));
        }
        finally { folder.Delete(true); }
    }

    private static double Rms(float[] interleaved, int channel)
    {
        double sum = 0;
        for (int index = channel; index < interleaved.Length; index += 2) sum += interleaved[index] * (double)interleaved[index];
        return Math.Sqrt(sum / (interleaved.Length / 2));
    }
}
