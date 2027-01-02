using System.Buffers.Binary;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Recording;
using Xunit;

namespace WaveStudio.Tests;

// Reprodução de uma gravação (F11-I3). A saída é simulada; nada toca em dispositivo.
public sealed class RecordingPlayerTests
{
    [Fact]
    public void FileLargerThanTheQueueIsStreamedWholeToTheChosenOutput()
    {
        using var directory = new TemporarySettingsDirectory();
        var data = new byte[100_000]; // A fila guarda 2 s: 32.000 bytes neste formato.
        new Random(7).NextBytes(data);
        string path = Write(directory, new WaveFormat(8000, 16, 1), data);
        var backend = new MicrophoneTestTests.FakeBackend();
        var guard = new TransportActivityGuard();
        var player = new RecordingPlayer(backend, guard);
        player.Select("saida");
        Assert.Empty(backend.Calls);

        player.Play(path);

        Assert.Equal(("playback", "saida"), (backend.Calls.Single().Operation, backend.Calls.Single().Id));
        Assert.Equal((8000, 16, 1), (backend.Source!.WaveFormat.SampleRate, backend.Source.WaveFormat.BitsPerSample,
            backend.Source.WaveFormat.Channels));
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Equal(RecordingPlaybackState.Playing, player.State);
        Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic));
        var received = new MemoryStream();
        var block = new byte[3001]; // Ímpar: só saem quadros inteiros.
        for (int step = 0; step < 200 && received.Length < data.Length; step++)
        {
            int size = backend.Source.Read(block);
            received.Write(block, 0, size);
            player.Tick();
        }
        Assert.Equal(data, received.ToArray());
        Assert.Equal(0, backend.Source.Read(block));
        Assert.Equal(TimeSpan.FromSeconds(6.25), player.Snapshot.Duration);
        Assert.Equal(player.Snapshot.Duration, player.Snapshot.Position);

        backend.Playback.Completed = true;
        player.Tick();

        Assert.Equal(RecordingPlaybackState.Idle, player.State);
        Assert.Equal(StudioStrings.Get("Recording.PlayFinished"), player.Snapshot.Message);
        Assert.Equal(1, backend.Playback.Disposals);
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
        File.Delete(path); // O arquivo foi fechado.
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StopOrOutputChangeSilencesAtOnceAndNeverOpensAnotherOutput(bool changeOutput)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Write(directory, new WaveFormat(48000, 16, 2), Enumerable.Repeat((byte)1, 4000).ToArray());
        var backend = new MicrophoneTestTests.FakeBackend();
        backend.Playback.FinishOnStop = false;
        var guard = new TransportActivityGuard();
        var player = new RecordingPlayer(backend, guard);
        player.Select("saida");
        player.Play(path);

        if (changeOutput) player.Select("outra");
        else player.Stop();

        Assert.Equal(0, backend.Source!.Read(new byte[400]));
        Assert.Equal(RecordingPlaybackState.Stopping, player.State);
        Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic)); // Só depois da liberação confirmada.
        player.Play(path); // Ainda ocupado: nada novo é aberto.
        Assert.Single(backend.Calls);

        backend.Playback.Completed = true;
        player.Tick();

        Assert.Equal(RecordingPlaybackState.Idle, player.State);
        Assert.Equal(StudioStrings.Get(changeOutput ? "Recording.PlayOutputChanged" : "Recording.PlayStopped"),
            player.Snapshot.Message);
        Assert.Single(backend.Calls);
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    [Fact]
    public void OutputThatEndsEarlyIsReportedAsInterrupted()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Write(directory, new WaveFormat(48000, 16, 1), new byte[4000]);
        var backend = new MicrophoneTestTests.FakeBackend();
        var player = new RecordingPlayer(backend, new TransportActivityGuard());
        player.Select("saida");
        player.Play(path);
        backend.Source!.Read(new byte[400]);

        backend.Playback.Completed = true;
        player.Tick();

        Assert.Equal(RecordingPlaybackState.Error, player.State);
        Assert.Equal(StudioStrings.Get("Recording.PlayInterrupted"), player.Snapshot.Message);
        Assert.True(player.Snapshot.CanPlay);
    }

    [Fact]
    public void FloatSamplesOutsideTheRangeAreProtected()
    {
        using var directory = new TemporarySettingsDirectory();
        var data = new byte[16];
        float[] values = [2f, float.NaN, -3f, .25f];
        for (int i = 0; i < values.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(i * 4), values[i]);
        string path = Write(directory, WaveFormat.CreateIeeeFloatWaveFormat(48000, 1), data);
        var backend = new MicrophoneTestTests.FakeBackend();
        var player = new RecordingPlayer(backend, new TransportActivityGuard());
        player.Select("saida");
        player.Play(path);
        var block = new byte[64];

        Assert.Equal(16, backend.Source!.Read(block));

        Assert.Equal(new[] { 1f, 0f, -1f, .25f }, Enumerable.Range(0, 4)
            .Select(i => BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(i * 4))).ToArray());
        player.Stop();
        player.Tick();
    }

    [Theory]
    [InlineData("missing", "Recording.FileMissing")]
    [InlineData("text", "Recording.PlayUnsupported")]
    [InlineData("truncated", "Recording.PlayUnsupported")]
    [InlineData("empty", "Recording.PlayUnsupported")]
    [InlineData("eight-bit", "Recording.PlayUnsupported")]
    public void UnusableFileOpensNoOutputAndReleasesEverything(string kind, string key)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "x.wav");
        if (kind == "text") File.WriteAllText(path, "isto não é um som");
        else if (kind == "truncated")
        {
            path = Write(directory, new WaveFormat(48000, 16, 1), new byte[400]);
            using var stream = new FileStream(path, FileMode.Open);
            stream.SetLength(100);
        }
        else if (kind == "empty") path = Write(directory, new WaveFormat(48000, 16, 1), []);
        else if (kind == "eight-bit") path = Write(directory, new WaveFormat(48000, 8, 1), new byte[400]);
        var backend = new MicrophoneTestTests.FakeBackend();
        var guard = new TransportActivityGuard();
        var player = new RecordingPlayer(backend, guard);
        player.Select("saida");

        player.Play(path);

        Assert.Empty(backend.Calls);
        Assert.Equal(RecordingPlaybackState.Error, player.State);
        Assert.Equal(StudioStrings.Format("Recording.PlayFailed", StudioStrings.Get(key)), player.Snapshot.Message);
        Assert.False(player.Busy);
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    [Fact]
    public void WithoutOutputOrWithAudioBusyNothingIsOpened()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Write(directory, new WaveFormat(48000, 16, 1), new byte[400]);
        var backend = new MicrophoneTestTests.FakeBackend();
        var guard = new TransportActivityGuard();
        var player = new RecordingPlayer(backend, guard);
        player.Play(path);
        Assert.False(player.Snapshot.CanPlay);

        player.Select("saida");
        using var other = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        player.Play(path);

        Assert.Empty(backend.Calls);
        Assert.Equal(StudioStrings.Get("MicrophoneTestEngine.OutraOperacaoDeAudioEsta"), player.Snapshot.Message);
    }

    private static string Write(TemporarySettingsDirectory directory, WaveFormat format, byte[] data)
    {
        string path = Path.Combine(directory.Path, Guid.NewGuid().ToString("N") + ".wav");
        var wav = new byte[WavHeader.Bytes + data.Length];
        WavHeader.Write(wav, format, data.Length);
        data.CopyTo(wav, WavHeader.Bytes);
        File.WriteAllBytes(path, wav);
        return path;
    }
}
