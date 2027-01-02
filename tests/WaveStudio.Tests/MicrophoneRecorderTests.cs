using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Recording;
using Xunit;

namespace WaveStudio.Tests;

// Gravação do microfone em arquivo (F11-I1). A captura é simulada: nenhum teste abre o microfone real.
public sealed class MicrophoneRecorderTests
{
    [Fact]
    public void StopDeliversTheCapturedBytesAndOnlyThenReplacesTheOldFile()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        File.WriteAllText(path, "antigo");
        var (recorder, backend, guard) = Create("mic");
        Assert.Empty(backend.Calls);

        recorder.Start(path);
        Assert.Equal(RecordingState.Recording, recorder.State);
        Assert.False(recorder.Snapshot.CanStart);
        byte[] first = [1, 2, 3, 4], second = [5, 6, 7, 8];
        backend.Capture.Receive!(first);
        recorder.Tick();
        backend.Capture.Receive!(second);
        Assert.Equal("antigo", File.ReadAllText(path)); // O destino não muda enquanto grava.
        recorder.Stop();
        recorder.Tick();

        var wav = File.ReadAllBytes(path);
        Assert.Equal(44 + 8, wav.Length);
        Assert.Equal(44, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)));
        Assert.Equal(3, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20))); // Ponto flutuante.
        Assert.Equal(48000, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)));
        Assert.Equal(8, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, wav[44..]);
        Assert.Equal(RecordingState.Idle, recorder.State);
        Assert.Equal(path, recorder.Snapshot.SavedPath);
        Assert.Equal(1, backend.Capture.Disposals);
        Assert.Equal(new[] { path }, Directory.GetFiles(directory.Path));
        AssertReleased(guard);
    }

    [Fact]
    public void PausedAudioAndAudioAfterStopAreNotRecorded()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, _) = Create("mic");
        backend.Capture.FinishOnStop = false;

        recorder.Start(path);
        backend.Capture.Emit(400);
        recorder.Pause();
        Assert.Equal(RecordingState.Paused, recorder.State);
        backend.Capture.Emit(800);
        recorder.Resume();
        backend.Capture.Emit(40);
        recorder.Stop();
        backend.Capture.Emit(1600);
        recorder.Tick();

        // O arquivo já está pronto; o dispositivo só é liberado quando a captura confirma o fim.
        Assert.Equal(44 + 440, new FileInfo(path).Length);
        Assert.Equal(RecordingState.Stopping, recorder.State);
        Assert.Equal(0, backend.Capture.Disposals);
        backend.Capture.Completed = true;
        recorder.Tick();
        Assert.Equal(RecordingState.Idle, recorder.State);
        Assert.Equal(1, backend.Capture.Disposals);
    }

    [Theory]
    [InlineData("other")]
    [InlineData(null)]
    public void ChangingTheMicrophoneEndsAndSaves(string? next)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, _) = Create("mic");
        recorder.Start(path);
        backend.Capture.Emit(400);
        recorder.Select("mic"); // O mesmo microfone não interrompe.
        Assert.Equal(RecordingState.Recording, recorder.State);

        recorder.Select(next);
        recorder.Tick();

        Assert.Equal(444, new FileInfo(path).Length);
        Assert.Equal(StudioStrings.Get("Recording.DeviceChanged") + " " + StudioStrings.Format("Recording.Saved", path),
            recorder.Snapshot.Message);
        Assert.Equal(next is not null, recorder.Snapshot.CanStart);
        Assert.Single(backend.Calls);
    }

    [Fact]
    public void CaptureFailureSavesWhatArrivedAndReportsTheError()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, guard) = Create("mic");
        recorder.Start(path);
        backend.Capture.Emit(400);
        backend.Capture.Error = new InvalidOperationException("desconectado");
        backend.Capture.Completed = true;

        recorder.Tick();

        Assert.Equal(444, new FileInfo(path).Length);
        Assert.Equal(RecordingState.Error, recorder.State);
        Assert.Contains("desconectado", recorder.Snapshot.Message);
        Assert.Equal(1, backend.Capture.Disposals);
        AssertReleased(guard);
    }

    [Fact]
    public void LimitStopsAtTheLastWholeSample()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, _) = Create("mic", maximumBytes: 402);
        recorder.Start(path);
        backend.Capture.Emit(1000);

        recorder.Tick();

        Assert.Equal(444, new FileInfo(path).Length);
        Assert.Equal(RecordingState.Idle, recorder.State);
        Assert.StartsWith(StudioStrings.Get("Recording.LimitReached"), recorder.Snapshot.Message);
    }

    [Fact]
    public void RecordingWithoutAudioKeepsTheExistingFile()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        File.WriteAllText(path, "antigo");
        var (recorder, _, _) = Create("mic");
        recorder.Start(path);

        recorder.Stop();
        recorder.Tick();

        Assert.Equal("antigo", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(directory.Path));
        Assert.Null(recorder.Snapshot.SavedPath);
        Assert.Equal(StudioStrings.Get("Recording.NoAudio"), recorder.Snapshot.Message);
    }

    [Fact]
    public void FailureToDeliverKeepsTheRecordedAudioInTheTemporaryFile()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "pasta.wav");
        Directory.CreateDirectory(path); // Uma pasta no destino faz a entrega falhar.
        var (recorder, backend, _) = Create("mic");
        recorder.Start(path);
        backend.Capture.Emit(400);

        recorder.Stop();
        recorder.Tick();

        string temporary = Assert.Single(Directory.GetFiles(directory.Path));
        Assert.Equal(444, new FileInfo(temporary).Length);
        Assert.Contains(temporary, recorder.Snapshot.Message);
        Assert.Equal(RecordingState.Error, recorder.State);
        Assert.Null(recorder.Snapshot.SavedPath);
    }

    [Fact]
    public void WriteFailureDeliversWhatWasAlreadyWritten()
    {
        var sink = new FailingSink();
        var backend = new MicrophoneTestTests.FakeBackend();
        var recorder = new MicrophoneRecorder(backend, new TransportActivityGuard(), (_, _) => sink);
        recorder.Select("mic");
        recorder.Start("voz.wav");
        backend.Capture.Emit(400);
        recorder.Tick();
        backend.Capture.Emit(400);
        sink.Fail = true;

        recorder.Tick();

        Assert.Equal((400, 1, 0), (sink.Length, sink.Commits, sink.Discards));
        Assert.Equal(RecordingState.Error, recorder.State);
        Assert.StartsWith(StudioStrings.Get("Recording.WriteFailed"), recorder.Snapshot.Message);
    }

    [Fact]
    public void BusyAudioOrAFailedStartLeaveNoFileAndNoLease()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, guard) = Create("mic");
        using (guard.TryAcquire(AudioActivity.ShortDiagnostic))
        {
            recorder.Start(path);
            Assert.Empty(backend.Calls);
            Assert.Equal(StudioStrings.Get("MicrophoneTestEngine.OutraOperacaoDeAudioEsta"), recorder.Snapshot.Message);
        }

        backend.Capture.StartError = new InvalidOperationException("sem permissão");
        recorder.Start(path);
        recorder.Tick();

        Assert.Empty(Directory.GetFiles(directory.Path));
        Assert.Equal(RecordingState.Error, recorder.State);
        Assert.Equal(StudioStrings.Format("Recording.StartFailed", "sem permissão"), recorder.Snapshot.Message);
        Assert.Equal(1, backend.Capture.Disposals);
        AssertReleased(guard);
    }

    [Fact]
    public void VoiceEffectsAreAppliedContinuouslyToFloatAudio()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, _) = Create("mic");
        var settings = new MicrophoneVoiceChainSettings(bypass: false, effect: VoiceEffectPreset.Robot);
        var input = Enumerable.Range(0, 2_000).Select(i => .4f * MathF.Sin(i * .05f)).ToArray();
        var expected = (float[])input.Clone();
        new MicrophoneVoiceChain(48000, 1, settings).Process(expected);

        recorder.Start(path, settings);
        Assert.Equal(StudioStrings.Format("Recording.RecordingWithVoice", "voz.wav"), recorder.Snapshot.Message);
        backend.Capture.Receive!(MemoryMarshal.AsBytes(input.AsSpan(0, 700)).ToArray());
        recorder.Tick(); // O estado dos efeitos continua de um bloco para o outro.
        backend.Capture.Receive!(MemoryMarshal.AsBytes(input.AsSpan(700)).ToArray());
        recorder.Stop();
        recorder.Tick();

        var written = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(path).AsSpan(44)).ToArray();
        Assert.Equal(expected, written);
        Assert.NotEqual(input, written);
    }

    [Fact]
    public void VoiceEffectsKeepThePcm16StereoFormatAndIgnoreNoiseReduction()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var (recorder, backend, _) = Create("mic");
        backend.Capture.Format = new WaveFormat(44100, 16, 2);
        var settings = new MicrophoneVoiceChainSettings(bypass: false, effect: VoiceEffectPreset.Robot,
            noiseSuppression: new MicrophoneNoiseSuppressionSettings(true));
        var input = Enumerable.Range(0, 1_000).Select(i => (short)(8_000 * Math.Sin(i * .03))).ToArray();
        var samples = input.Select(value => value / 32768f).ToArray();
        new MicrophoneVoiceChain(44100, 2, settings.WithoutNoiseSuppression()).Process(samples);
        var expected = samples.Select(value => (short)Math.Clamp((int)MathF.Round(Math.Clamp(value, -1f, 1f) * 32768),
            short.MinValue, short.MaxValue)).ToArray();

        recorder.Start(path, settings);
        backend.Capture.Receive!(MemoryMarshal.AsBytes(input.AsSpan()).ToArray());
        recorder.Stop();
        recorder.Tick();

        var wav = File.ReadAllBytes(path);
        Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)));
        Assert.Equal(expected, MemoryMarshal.Cast<byte, short>(wav.AsSpan(44)).ToArray());
    }

    [Theory]
    [InlineData(48000, true)]
    [InlineData(16000, false)]
    public void RequestedEffectsThatCannotBeAppliedRecordNothing(int sampleRate, bool bypass)
    {
        using var directory = new TemporarySettingsDirectory();
        var (recorder, backend, guard) = Create("mic");
        backend.Capture.Format = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);

        recorder.Start(Path.Combine(directory.Path, "voz.wav"),
            new MicrophoneVoiceChainSettings(bypass: bypass, effect: VoiceEffectPreset.Robot));
        recorder.Tick();

        Assert.Empty(Directory.GetFiles(directory.Path));
        Assert.Equal(0, backend.Capture.Starts);
        Assert.Equal(1, backend.Capture.Disposals);
        Assert.Equal(StudioStrings.Format("Recording.StartFailed",
            StudioStrings.Get(bypass ? "Recording.VoiceInactive" : "Recording.VoiceUnsupportedRate")),
            recorder.Snapshot.Message);
        AssertReleased(guard);
    }

    [Fact]
    public void FullBufferRejectsLaterAudioInsteadOfLeavingGaps()
    {
        var buffer = new RecordingBuffer(8);
        var read = new byte[8];
        buffer.Append([1, 2, 3, 4, 5, 6]);
        Assert.Equal(4, buffer.Read(read.AsSpan(0, 4)));
        buffer.Append([7, 8, 9, 10]); // Dá a volta no fim da fila.
        Assert.Equal(6, buffer.Read(read));
        Assert.Equal(new byte[] { 5, 6, 7, 8, 9, 10 }, read[..6]);
        Assert.False(buffer.Overflowed);

        buffer.Append(new byte[6]);
        buffer.Append(new byte[4]);
        buffer.Append(new byte[1]);

        Assert.True(buffer.Overflowed);
        Assert.Equal(6, buffer.Read(read));
        Assert.Equal(0, buffer.Read(read));
    }

    [Fact]
    public async Task DisposingTheSessionWhileRecordingSavesTheFile()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        var backend = new MicrophoneTestTests.FakeBackend();
        var session = new MicrophoneRecordingSession(backend, new TransportActivityGuard());
        await session.SelectAsync("mic");
        await session.StartAsync(path);
        backend.Capture.Emit(400);

        await session.DisposeAsync();

        Assert.Equal(444, new FileInfo(path).Length);
        Assert.Equal(RecordingState.Disposed, session.Latest.State);
        Assert.Equal(path, session.Latest.SavedPath);
        Assert.Equal(1, backend.Capture.Disposals);
        await session.StartAsync(path); // Depois do encerramento, nada é aberto.
        Assert.Single(backend.Calls);
    }

    private static (MicrophoneRecorder, MicrophoneTestTests.FakeBackend, TransportActivityGuard) Create(string captureId,
        long maximumBytes = MicrophoneRecorder.MaximumBytes)
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        var guard = new TransportActivityGuard();
        var recorder = new MicrophoneRecorder(backend, guard, maximumBytes: maximumBytes);
        recorder.Select(captureId);
        return (recorder, backend, guard);
    }

    private static void AssertReleased(TransportActivityGuard guard)
    {
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    private sealed class FailingSink : IRecordingSink
    {
        public bool Fail;
        public int Length, Commits, Discards;
        public void Append(ReadOnlySpan<byte> data)
        {
            if (Fail) throw new IOException("disco cheio");
            Length += data.Length;
        }
        public void Commit() => Commits++;
        public void Discard() => Discards++;
        public string Abandon() => "temporario";
    }
}
