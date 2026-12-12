using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed class WasapiSilentTests
{
    internal const int Invalidated = unchecked((int)0x88890004);
    internal sealed class Calls
    {
        public readonly Role Input, Output;
        public readonly ConcurrentQueue<(bool Input, string Step, int Thread)> Log = new();
        public Calls(TransportRoute route) { Input = new(this, route.Capture, true); Output = new(this, route.Playback, false); }
        public IWasapiPreparationDevice Open(TransportEndpoint endpoint) => (endpoint.Direction == EndpointDirection.Capture ? Input : Output).Open(endpoint);
    }
    internal sealed class Role(Calls calls, WasapiEndpointInfo info, bool input)
    {
        public string? FailStep;
        public Action<string>? OnStep;
        public WaitHandle? CaptureReadyEvent;
        public Action<uint, uint>? OnRenderSubmitted;
        public Func<int, WasapiClockReading>? ReadClockOverride;
        public Func<uint>? PacketSizeOverride, RenderPaddingOverride;
        public Func<WasapiCaptureBuffer>? CaptureBufferOverride;
        public uint Capacity = 1056, CaptureFlags = 2;
        public uint? PacketFrames, AdvertisedFrames, Padding, PaddingAfterStart, StartupFlags;
        public int PacketLimit = int.MaxValue;
        public bool EmptyBeforeFirst, NominalPacketCadence;
        public ulong SecondPacketOffset;
        public readonly ConcurrentQueue<uint> CaptureReleases = new();
        private int packetCount;
        public ulong? PacketQpc;
        public readonly ConcurrentQueue<uint> RenderRequests = new();
        public int ClockResult, ReleaseResult, StopResult, StartResult;
        public bool NullData, EmptyPacket, Stagnant, RegressClock, ChangedFormat;
        public int Owner, Stops, DisposeCalls;
        public bool BufferHeld;
        public long StartTime, AcquiredFrames, ReleasedFrames;
        // Instante real (relógio da produção) da primeira aquisição de pacote; só classifica tentativas inconclusivas.
        public long FirstCaptureAcquiredAt;
        // Diagnóstico de tempo real, só para mensagens de falha: instante real e número de leituras do relógio, e o maior
        // intervalo entre iterações do laço depois do Start (a captura lê o padding uma vez por iteração), medido também
        // a partir do Start do fake até a primeira iteração. Não altera nenhum resultado devolvido à produção.
        public long LastClockReadAt, LastIterationAt, MaxIterationGap, MaxIterationGapEndedAt;
        public int ClockReads;
        public bool Started;
        private ulong packetPosition;
        private int clockSamples;
        private bool packetDue = true;
        private uint borrowedCaptureFrames;
        private GCHandle memory;
        public readonly byte[] Data = Enumerable.Repeat((byte)0x5a, 4096 * 8).ToArray();
        private void Step(string step)
        {
            if (Owner == 0) Owner = Environment.CurrentManagedThreadId;
            Assert.Equal(Owner, Environment.CurrentManagedThreadId); Assert.Equal(ApartmentState.MTA, Thread.CurrentThread.GetApartmentState());
            calls.Log.Enqueue((input, step, Owner)); OnStep?.Invoke(step);
            if (step == FailStep) throw new WasapiCallException(step, Invalidated);
        }
        public IWasapiPreparationDevice Open(TransportEndpoint endpoint)
        {
            Step("Open"); Assert.Equal(info.Endpoint, endpoint); memory = GCHandle.Alloc(Data, GCHandleType.Pinned); return new Device(this, info);
        }
        private sealed class Device(Role role, WasapiEndpointInfo info) : IWasapiPreparationDevice
        {
            public void ValidateIdentity(TransportEndpoint endpoint) { role.Step("Identity"); Assert.Equal(info.Endpoint, endpoint); }
            public IWasapiPreparationClient Activate() { role.Step("Activate"); return new Client(role, info); }
            public void Dispose() { role.Step("DisposeDevice"); role.memory.Free(); }
        }
        private sealed class Client(Role role, WasapiEndpointInfo info) : IWasapiStreamClient
        {
            public WaitHandle? CaptureReadyEvent => role.CaptureReadyEvent;
            public WasapiPcm ReadMixFormat() { role.Step("Mix"); return info.Mix!; }
            public void RequireExactSupport() => role.Step("Support");
            public (long, long) ReadPeriods() { role.Step("Periods"); return (100000, 30000); }
            public void Initialize() => role.Step("Initialize");
            public (uint, long) ReadBufferInfo() { role.Step("Capacity"); return (role.Capacity, 100000); }
            public uint ReadPadding()
            {
                role.Step("Padding");
                if (role.Started)
                {
                    long now = WasapiTime.Now100ns(), previous = role.LastIterationAt == 0 ? role.StartTime : role.LastIterationAt;
                    if (now - previous > role.MaxIterationGap) { role.MaxIterationGap = now - previous; role.MaxIterationGapEndedAt = now; }
                    role.LastIterationAt = now;
                }
                if (role.Started && role.RenderPaddingOverride is { } scripted) return scripted();
                return (role.Started ? role.PaddingAfterStart : null) ?? role.Padding ?? 0;
            }
            public IWasapiPreparationClock OpenClock() { role.Step("Clock"); return new Clock(role, info); }
            public IWasapiCapturePackets OpenCapture() { role.Step("CaptureService"); return new Capture(role); }
            public IWasapiRenderPackets OpenRender() { role.Step("RenderService"); return new Render(role); }
            public void RevalidateFormat(WasapiPcm expected)
            { role.Step("RevalidateFormat"); Assert.Equal(info.Mix, expected); if (role.ChangedFormat) throw new InvalidOperationException("Formato alterado"); }
            public int Start() { role.Step("Start"); role.Started = true; role.StartTime = WasapiTime.Now100ns(); return role.StartResult; }
            public int Stop() { role.Stops++; role.Step("Stop"); Assert.False(role.BufferHeld && role.ReleaseResult == 0); return role.StopResult; }
            public void Dispose() { role.DisposeCalls++; role.Step("DisposeClient"); Assert.False(role.BufferHeld); }
        }
        private sealed class Clock(Role role, WasapiEndpointInfo info) : IWasapiPreparationClock
        {
            public WasapiClockReading Read()
            {
                role.Step("ReadClock"); Assert.True(role.Started);
                role.ClockReads++; role.LastClockReadAt = WasapiTime.Now100ns();
                if (role.ReadClockOverride is { } scripted) return scripted(role.clockSamples++);
                ulong qpc = (ulong)WasapiTime.Now100ns();
                ulong frequency = (ulong)info.Mix!.AverageBytesPerSecond;
                ulong position = (ulong)((UInt128)(qpc - (ulong)role.StartTime) * frequency / 10000000);
                if (role.Stagnant) position = 0;
                if (role.RegressClock && ++role.clockSamples > 1) position = 1;
                return new(0, frequency, role.ClockResult, position, qpc);
            }
            public void Dispose() => role.Step("DisposeClock");
        }
        private sealed class Capture(Role role) : IWasapiCapturePackets
        {
            public uint NextPacketSize()
            {
                role.Step("Next");
                if (role.PacketSizeOverride is { } scripted) return scripted();
                if (role.NominalPacketCadence)
                    return role.packetCount < role.PacketLimit && WasapiTime.Now100ns() >= role.StartTime + (role.packetCount + 1L) * 100000
                        ? role.PacketFrames ?? 480
                        : 0;
                if (!role.packetDue) { role.packetDue = true; return 0; }
                if (role.packetCount >= role.PacketLimit) return 0;
                role.packetDue = false;
                return role.AdvertisedFrames ?? role.PacketFrames ?? 48;
            }
            public WasapiCaptureBuffer GetBuffer()
            {
                role.Step("GetCapture"); Assert.False(role.BufferHeld);
                if (role.EmptyPacket || role.EmptyBeforeFirst)
                {
                    role.EmptyBeforeFirst = false;
                    return new(0x08890001, 0, 0, 0, 0, 0);
                }
                role.BufferHeld = true;
                if (role.FirstCaptureAcquiredAt == 0) role.FirstCaptureAcquiredAt = WasapiTime.Now100ns();
                if (role.CaptureBufferOverride is { } scripted)
                {
                    var buffer = scripted();
                    role.borrowedCaptureFrames = buffer.Frames;
                    role.AcquiredFrames += buffer.Frames;
                    return buffer with { Data = role.memory.AddrOfPinnedObject() };
                }
                uint frames = role.borrowedCaptureFrames = role.PacketFrames ?? 48;
                role.AcquiredFrames += frames;
                var packet = new WasapiCaptureBuffer(0, role.NullData ? 0 : role.memory.AddrOfPinnedObject(), frames,
                    role.packetCount++ == 0 ? role.StartupFlags ?? role.CaptureFlags : role.CaptureFlags,
                    role.packetPosition + (role.packetCount == 2 ? role.SecondPacketOffset : 0),
                    role.PacketQpc ?? (role.NominalPacketCadence ? (ulong)role.StartTime + (ulong)role.packetCount * 100000 : (ulong)WasapiTime.Now100ns()));
                role.packetPosition += frames;
                return packet;
            }
            public int ReleaseBuffer(uint framesRead)
            {
                role.Step("ReleaseCapture"); Assert.True(role.BufferHeld); Assert.True(framesRead == 0 || framesRead == role.borrowedCaptureFrames);
                role.CaptureReleases.Enqueue(framesRead);
                if (role.ReleaseResult == 0) role.BufferHeld = false; role.ReleasedFrames += framesRead; return role.ReleaseResult;
            }
            public void Dispose() { role.Step("DisposeCapture"); Assert.False(role.BufferHeld); }
        }
        private sealed class Render(Role role) : IWasapiRenderPackets
        {
            public nint GetBuffer(uint frames)
            {
                role.Step("GetRender"); Assert.False(role.BufferHeld); Assert.InRange(frames, 1u, role.Capacity);
                role.RenderRequests.Enqueue(frames);
                role.BufferHeld = true; role.AcquiredFrames += frames; return role.NullData ? 0 : role.memory.AddrOfPinnedObject();
            }
            public int ReleaseBuffer(uint framesWritten, uint flags)
            {
                role.Step("ReleaseRender"); Assert.True(role.BufferHeld);
                Assert.InRange(framesWritten, 1u, role.Capacity);
                if (role.OnRenderSubmitted is { } submitted) submitted(framesWritten, flags);
                else
                {
                    Assert.Equal(2u, flags);
                    Assert.Equal(-1, role.Data.AsSpan().IndexOfAnyExcept((byte)0x5a)); // As provas existentes não gravam amostras na saída WASAPI.
                }
                if (role.ReleaseResult == 0) role.BufferHeld = false; role.ReleasedFrames += framesWritten; return role.ReleaseResult;
            }
            public void Dispose() { role.Step("DisposeRender"); Assert.False(role.BufferHeld); }
        }
    }
    private static TimeSpan Duration => TimeSpan.FromMilliseconds(350);
    [Fact]
    public async Task NativeCaptureUsesItsPacketReadySignalAndStopsWithoutAnotherSignal()
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        using var captureReady = new AutoResetEvent(false);
        using var unrelatedRenderSignal = new AutoResetEvent(true);
        calls.Input.CaptureReadyEvent = captureReady;
        calls.Output.CaptureReadyEvent = unrelatedRenderSignal;
        calls.Input.PacketLimit = 1;
        calls.Input.OnStep = step =>
        {
            if (step == "ReleaseCapture") captureReady.Set();
        };
        calls.Output.PaddingAfterStart = calls.Output.Capacity;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);

        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

        Assert.Null(result.Failure);
        Assert.Equal(1, result.Capture.PacketsAccepted);
        Assert.False(captureReady.WaitOne(0));
        Assert.True(unrelatedRenderSignal.WaitOne(0));
        Assert.True(result.Capture.StopConfirmed && result.Capture.Released);
    }

    [Fact]
    public async Task SilentTransportPrimesBeforeRenderThenStartsCaptureOnStableOwnersAndReleasesInOrder()
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route); var guard = new TransportActivityGuard();
        const uint frames = 480;
        calls.Input.PacketLimit = 1;
        calls.Input.PacketFrames = frames;
        int capturePublished = 0;
        bool renderScheduled = false;
        int captureClockReads = 0, renderClockReads = 0;
        var captureClockReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renderObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // O próximo Next ocorre após liberar o pacote inteiro e publicar seus frames na FIFO.
        calls.Input.OnStep = step =>
        {
            if (step == "Next" && !calls.Input.CaptureReleases.IsEmpty)
                Volatile.Write(ref capturePublished, 1);
            if (step == "ReadClock")
                captureClockReads++;
            else if (step == "Padding" && captureClockReads >= 3)
                captureClockReady.TrySetResult();
        };
        calls.Output.OnStep = step =>
        {
            if (step == "ReadClock")
                renderClockReads++;
            else if (step == "Padding" && renderClockReads >= 3 && renderScheduled)
                renderObserved.TrySetResult();
        };
        calls.Output.RenderPaddingOverride = () =>
        {
            if (renderScheduled || Volatile.Read(ref capturePublished) == 0) return calls.Output.Capacity;
            renderScheduled = true;
            return calls.Output.Capacity - frames;
        };
        // A próxima consulta de padding confirma que o ciclo anterior terminou, inclusive a
        // leitura do relógio e, no render, o consumo da FIFO. São necessárias três leituras por owner.
        await using var session = new WasapiSilentSession(route, guard, calls.Open, waitForObservation: token =>
            Task.WhenAll(captureClockReady.Task, renderObserved.Task).WaitAsync(token));
        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);
        Assert.True(result.Completed); Assert.False(result.ResourcesRetained); Assert.Null(result.Failure);
        Assert.True(result.MovementProven,
            $"A captura confirmou {result.Capture.MovementSamples} leituras de movimento e o render confirmou {result.Playback.MovementSamples}.");
        Assert.True(result.TransportObserved,
            $"Duração concluída = {result.DurationReached}, frames aceitos = {result.Capture.FramesAccepted}, frames lidos da FIFO = {result.ReadFrames}.");
        Assert.True(result.AlwaysSilent); Assert.False(result.DriftControlEnabled); Assert.Equal(4096, result.FifoCapacityFrames);
        Assert.Equal(1056, result.Playback.PrimedFrames);
        Assert.Equal(frames, result.Capture.FramesAccepted);
        Assert.Equal(frames, result.ProducedFrames);
        Assert.Equal(frames, result.ReadFrames);
        Assert.Equal(result.Playback.PrimedFrames + frames, result.Playback.FramesReleased);
        Assert.Equal(result.Capture.PacketsAcquired, result.Capture.PacketsReleased);
        Assert.Equal(result.Capture.PacketsReleased, result.Capture.PacketsAccepted);
        Assert.Equal(0, result.Capture.StartupDiscardedPackets);
        Assert.Equal(result.Playback.PacketsAcquired, result.Playback.PacketsReleased);
        Assert.NotEqual(calls.Input.Owner, calls.Output.Owner);
        var log = calls.Log.ToArray(); int prime = Array.FindIndex(log, c => !c.Input && c.Step == "ReleaseRender");
        int startRender = Array.FindIndex(log, c => !c.Input && c.Step == "Start"); int startCapture = Array.FindIndex(log, c => c.Input && c.Step == "Start");
        Assert.True(prime < startRender && startRender < startCapture);
        foreach (bool input in new[] { false, true })
        {
            var steps = log.Where(c => c.Input == input).Select(c => c.Step).ToArray();
            Assert.True(Array.IndexOf(steps, "ReadClock") > Array.IndexOf(steps, "Start"));
            Assert.Equal(new[] { input ? "DisposeCapture" : "DisposeRender", "DisposeClock", "DisposeClient", "DisposeDevice" }, steps.TakeLast(4));
        }
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic); Assert.NotNull(lease);
    }
    [Theory]
    [InlineData("Open")] [InlineData("Identity")] [InlineData("Activate")] [InlineData("Mix")] [InlineData("Support")]
    [InlineData("Periods")] [InlineData("Initialize")] [InlineData("Capacity")] [InlineData("Clock")]
    [InlineData("CaptureService")] [InlineData("RevalidateFormat")] [InlineData("Start")] [InlineData("Next")] [InlineData("GetCapture")]
    public async Task PartialCaptureFailureStopsBothAndReleasesOnTheirOwners(string step)
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route); calls.Input.FailStep = step;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);
        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);
        Assert.True(result.Completed); Assert.False(result.ResourcesRetained); Assert.NotNull(result.Failure); Assert.Equal(Invalidated, result.HResult);
        Assert.False(result.MovementProven); if (result.Playback.StartAttempted) Assert.True(result.Playback.StopConfirmed);
        Assert.False(calls.Input.BufferHeld); Assert.False(calls.Output.BufferHeld);
    }
    [Theory]
    [InlineData(4u)] [InlineData(8u)] [InlineData(5u)] [InlineData(7u)] [InlineData(9u)]
    public async Task BadCaptureFlagsArePreservedAndPacketIsReleasedWithoutPayload(uint flags)
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route); calls.Input.CaptureFlags = flags; calls.Input.NullData = true;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);
        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);
        Assert.NotNull(result.Failure); Assert.Equal(flags, result.Capture.PacketFlags); Assert.True(result.Completed);
        Assert.Equal(1, result.Capture.PacketsAcquired); Assert.Equal(1, result.Capture.PacketsReleased); Assert.Equal(0, result.Capture.FramesReleased);
        var rejection = Assert.IsType<WasapiCapturePacketRejection>(result.Capture.PacketRejection);
        Assert.Equal(WasapiCapturePacketRejectionReason.InvalidFlags, rejection.Reason);
        Assert.Equal(flags, rejection.Flags);
    }
    [Theory]
    [InlineData(1u, false)]
    [InlineData(3u, true)]
    public async Task DiscardsOnlyFirstMarkedPacketAndObservesSubsequentTransport(uint flags, bool afterEmpty)
    {
        // Pré-condição de tempo real: o pacote de descontinuidade de inicialização precisa ser drenado dentro da janela
        // real de produção (500 ms). Só a assinatura comprovada por StartupPacketRejectedAfterRealWindow torna a
        // tentativa inconclusiva e permite repetir com objetos novos; a última tentativa e qualquer outro resultado
        // seguem as asserções completas. A falha intermitente do CI 48987826429 (TransportObserved falso, sem mais
        // dados) ainda não tem causa comprovada: a mensagem de evidência abaixo serve para identificá-la se voltar.
        // Janela, prazos, critérios e produção não mudam.
        for (int attempt = 1; ; attempt++)
        {
            var route = WasapiContractTests.Route();
            var calls = new Calls(route);
            calls.Input.StartupFlags = flags;
            calls.Input.NullData = flags == 3;
            calls.Input.EmptyBeforeFirst = afterEmpty;
            calls.Input.PacketFrames = 480;
            await using var session = new WasapiSilentSession(route, new(), calls.Open);

            var result = await session.RunAsync(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

            string evidence = StartupEvidence(attempt, result, calls);
            if (attempt < StartupDiscardAttempts && StartupPacketRejectedAfterRealWindow(result, calls.Input))
            {
                TestContext.Current.TestOutputHelper?.WriteLine("Tentativa inconclusiva (pacote de inicialização drenado fora da janela real): " + evidence);
                continue;
            }
            Assert.True(result.TransportObserved, evidence);
            Assert.Equal(1, result.Capture.StartupDiscardedPackets);
            Assert.Equal(480, result.Capture.StartupDiscardedFrames);
            Assert.Equal(flags, result.Capture.StartupDiscardFlags);
            Assert.Equal(flags | 2, result.Capture.PacketFlags);
            Assert.True(result.Capture.StartupDiscardQpc100ns > 0);
            Assert.Equal(result.Capture.PacketsAccepted + 1, result.Capture.PacketsReleased);
            Assert.Equal(result.Capture.FramesAccepted + 480, result.Capture.FramesReleased);
            Assert.Equal(result.Capture.PacketsReleased, calls.Input.CaptureReleases.Count);
            Assert.All(calls.Input.CaptureReleases, frames => Assert.Equal(480u, frames));
            Assert.InRange(result.ProducedFrames + result.DroppedFrames, 1, result.Capture.FramesAccepted);
            return;
        }
    }

    [Theory]
    [InlineData(1u, 1u)]
    [InlineData(3u, 3u)]
    [InlineData(0u, 1u)]
    [InlineData(2u, 3u)]
    public async Task ASecondDiscontinuityFailsEvenInsideStartupWindow(uint first, uint second)
    {
        // Pré-condição de tempo real quando o primeiro pacote tem descontinuidade: ele precisa ser drenado dentro da
        // janela real de produção (500 ms) para ser descartado com ReleaseBuffer(480). No CI 48986283851 (Release, caso
        // 3/3, 564 ms) o resultado foi CaptureReleases [0]: o próprio pacote de inicialização foi rejeitado, o que só
        // ocorre fora da janela, e a sessão falhou fechada como a produção deve. Só essa assinatura, comprovada por
        // StartupPacketRejectedAfterRealWindow, torna a tentativa inconclusiva; a última tentativa e qualquer outro
        // resultado seguem as asserções completas. Janela, prazos, critérios e produção não mudam.
        for (int attempt = 1; ; attempt++)
        {
            var route = WasapiContractTests.Route();
            var calls = new Calls(route);
            calls.Input.StartupFlags = first;
            calls.Input.CaptureFlags = second;
            calls.Input.PacketFrames = 480;
            await using var session = new WasapiSilentSession(route, new(), calls.Open);

            var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

            if (attempt < StartupDiscardAttempts && StartupPacketRejectedAfterRealWindow(result, calls.Input))
            {
                TestContext.Current.TestOutputHelper?.WriteLine("Tentativa inconclusiva (pacote de inicialização drenado fora da janela real): " +
                    StartupEvidence(attempt, result, calls));
                continue;
            }
            Assert.Equal("Capture", result.Failure);
            Assert.True(result.Completed);
            Assert.False(result.TransportObserved);
            Assert.Equal(first | second, result.Capture.PacketFlags);
            var rejection = Assert.IsType<WasapiCapturePacketRejection>(result.Capture.PacketRejection);
            Assert.Equal(WasapiCapturePacketRejectionReason.UnexpectedDiscontinuity, rejection.Reason);
            Assert.Equal(second, rejection.Flags);
            if ((first & 1) != 0)
                Assert.Null(rejection.PreviousAccepted);
            else
            {
                var preceding = Assert.IsType<WasapiCapturePacketBoundary>(rejection.PreviousAccepted);
                Assert.Equal(0u, preceding.Position);
                Assert.Equal(480u, preceding.Frames);
                Assert.Equal(480u, rejection.Position);
                Assert.True(preceding.Qpc100ns < rejection.Qpc100ns);
                Assert.InRange(preceding.CheckedAt100ns, (long)preceding.Qpc100ns, rejection.CheckedAt100ns);
            }
            Assert.Equal(new uint[] { 480, 0 }, calls.Input.CaptureReleases.ToArray());
            Assert.Equal((first & 1) != 0 ? 1 : 0, result.Capture.StartupDiscardedPackets);
            Assert.Equal((first & 1) != 0 ? 0 : 1, result.Capture.PacketsAccepted);
            Assert.Equal((first & 1) != 0, result.ProducedFrames == 0);
            return;
        }
    }

    [Theory]
    [InlineData("late")]
    [InlineData("mismatched-size")]
    [InlineData("oversized")]
    [InlineData("zero-size")]
    [InlineData("bad-pointer")]
    [InlineData("missing-time")]
    [InlineData("stale-time")]
    [InlineData("future-time")]
    public async Task InvalidInitialDiscontinuityReleasesZeroAndStops(string fault)
    {
        // Pré-condição de tempo real para as falhas checadas depois da janela do descarte de inicialização em
        // WasapiSilentSession.DrainCapture (ponteiro nulo e carimbos ausente, antigo ou futuro): o pacote precisa ser
        // drenado dentro da janela real de produção (500 ms); fora dela a sessão rejeita antes, por
        // UnexpectedDiscontinuity, e falha fechada como a produção deve. Foi o que ocorreu com "missing-time" na main
        // 7c9d5d0. Só essa assinatura, comprovada por StartupPacketRejectedAfterRealWindow (com o carimbo injetado pelo
        // caso), torna a tentativa inconclusiva e permite repetir com objetos novos; a última tentativa e qualquer outro
        // resultado seguem as asserções completas. "late" exige justamente a rejeição tardia e nunca repete; tamanho e
        // capacidade são checados antes da janela. Janela, prazos, critérios e produção não mudam.
        bool checkedAfterStartupWindow = fault is "bad-pointer" or "missing-time" or "stale-time" or "future-time";
        for (int attempt = 1; ; attempt++)
        {
            var route = WasapiContractTests.Route();
            var calls = new Calls(route);
            calls.Input.StartupFlags = 1;
            if (fault == "late") calls.Input.OnStep = step => { if (step == "GetCapture") Thread.Sleep(550); };
            if (fault == "mismatched-size") calls.Input.AdvertisedFrames = 49;
            if (fault == "oversized") calls.Input.PacketFrames = 2000;
            if (fault == "zero-size") { calls.Input.AdvertisedFrames = 48; calls.Input.PacketFrames = 0; }
            if (fault == "bad-pointer") calls.Input.NullData = true;
            if (fault == "missing-time") calls.Input.PacketQpc = 0;
            if (fault == "stale-time") calls.Input.PacketQpc = 1;
            if (fault == "future-time") calls.Input.PacketQpc = ulong.MaxValue;
            await using var session = new WasapiSilentSession(route, new(), calls.Open);

            var result = await session.RunAsync(TimeSpan.FromMilliseconds(900), TestContext.Current.CancellationToken);

            if (checkedAfterStartupWindow && attempt < StartupDiscardAttempts &&
                StartupPacketRejectedAfterRealWindow(result, calls.Input, calls.Input.PacketQpc))
            {
                TestContext.Current.TestOutputHelper?.WriteLine("Tentativa inconclusiva (pacote de inicialização drenado fora da janela real): " +
                    StartupEvidence(attempt, result, calls));
                continue;
            }
            Assert.Equal("Capture", result.Failure);
            Assert.True(result.Completed);
            Assert.Equal(1u, result.Capture.PacketFlags);
            Assert.Equal(0u, Assert.Single(calls.Input.CaptureReleases));
            Assert.Equal(0, result.Capture.StartupDiscardedPackets);
            Assert.Equal(0, result.Capture.PacketsAccepted);
            Assert.Equal(0, result.ProducedFrames);
            var rejection = Assert.IsType<WasapiCapturePacketRejection>(result.Capture.PacketRejection);
            var expected = fault switch
            {
                "late" => WasapiCapturePacketRejectionReason.UnexpectedDiscontinuity,
                "mismatched-size" or "zero-size" => WasapiCapturePacketRejectionReason.SizeMismatch,
                "oversized" => WasapiCapturePacketRejectionReason.CapacityExceeded,
                "bad-pointer" => WasapiCapturePacketRejectionReason.MissingData,
                "missing-time" => WasapiCapturePacketRejectionReason.MissingTimestamp,
                "stale-time" => WasapiCapturePacketRejectionReason.StaleTimestamp,
                _ => WasapiCapturePacketRejectionReason.FutureTimestamp
            };
            Assert.Equal(expected, rejection.Reason);
            Assert.Equal(calls.Input.AdvertisedFrames ?? calls.Input.PacketFrames ?? 48u, rejection.AnnouncedFrames);
            Assert.Equal(calls.Input.PacketFrames ?? 48u, rejection.AcquiredFrames);
            Assert.Equal(1u, rejection.Flags);
            Assert.Equal(calls.Input.PacketQpc ?? result.Capture.PacketQpc100ns, rejection.Qpc100ns);
            Assert.True(rejection.CheckedAt100ns > 0);
            return;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscardWithoutAcceptedPacketsCannotProveTransport(bool uncertainClock)
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        calls.Input.StartupFlags = 1;
        calls.Input.PacketFrames = 480;
        calls.Input.PacketLimit = 1;
        calls.Input.ClockResult = uncertainClock ? 1 : 0;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);

        var result = await session.RunAsync(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.True(result.Completed);
        Assert.Equal(480u, Assert.Single(calls.Input.CaptureReleases));
        Assert.Equal(1, result.Capture.StartupDiscardedPackets);
        Assert.Equal(0, result.Capture.PacketsAccepted);
        Assert.Equal(0, result.ProducedFrames);
        Assert.Equal(0, result.ReadFrames);
        Assert.False(result.TransportObserved);
        Assert.Equal(!uncertainClock, result.DurationReached);
        if (uncertainClock) Assert.Equal(1, result.Capture.LastClock!.Value.PositionHResult);
        else Assert.True(result.MovementProven);
    }

    [Theory]
    [InlineData("GetCapture", 0u)]
    [InlineData("ReleaseCapture", 480u)]
    public async Task CancellationPreservesFullOrZeroReleaseForInitialDiscontinuity(string step, uint expectedRelease)
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        calls.Input.StartupFlags = 1;
        calls.Input.PacketFrames = 480;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        calls.Input.OnStep = current => { if (current == step) cancel.Cancel(); };
        await using var session = new WasapiSilentSession(route, new(), calls.Open);

        var result = await session.RunAsync(Duration, cancel.Token);

        Assert.True(result.Completed);
        Assert.False(result.TransportObserved);
        Assert.Equal(expectedRelease, Assert.Single(calls.Input.CaptureReleases));
        Assert.Equal(expectedRelease, result.Capture.StartupDiscardedFrames);
        Assert.Equal(0, result.Capture.PacketsAccepted);
        Assert.Equal(0, result.ProducedFrames);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task SilentNullCaptureAndEmptyPacketRespectDifferentReleaseContracts(bool empty)
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route); calls.Input.NullData = true; calls.Input.EmptyPacket = empty;
        // A janela de 350 ms não garante que o owner de captura rode em runner sobrecarregado
        // (main d57a166, run 47440597146: zero pacotes adquiridos). A sessão espera a evidência do
        // contrato exercitado — liberação do pacote nulo ou consulta que devolve BUFFER_EMPTY —, com o
        // limite de 3 s do próprio gancho; sem ela, a sessão falha e o teste também.
        var exercised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        calls.Input.OnStep = step => { if (step == (empty ? "GetCapture" : "ReleaseCapture")) exercised.TrySetResult(); };
        await using var session = new WasapiSilentSession(route, new(), calls.Open,
            waitForObservation: token => exercised.Task.WaitAsync(token));
        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);
        Assert.Null(result.Failure); Assert.True(result.Completed);
        Assert.Equal(empty ? 0 : result.Capture.PacketsAcquired, result.Capture.PacketsReleased);
        Assert.Equal(empty ? 0 : result.Capture.FramesAcquired, result.Capture.FramesReleased);
        Assert.Equal(empty, result.Capture.PacketsAcquired == 0);
        if (empty) Assert.False(result.TransportObserved);
    }
    [Fact]
    public async Task CapturePayloadStaysInMemoryAndRenderUsesOnlyAvailableSpace()
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        calls.Input.CaptureFlags = 0;
        calls.Output.PaddingAfterStart = 480;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);

        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

        Assert.Null(result.Failure);
        Assert.True(result.Completed);
        Assert.True(result.ProducedFrames > 0);
        var requests = calls.Output.RenderRequests.ToArray();
        Assert.Equal(1056u, requests[0]);
        Assert.NotEmpty(requests.Skip(1));
        Assert.All(requests.Skip(1), frames => Assert.Equal(576u, frames));
    }

    [Theory]
    [InlineData("packet")] [InlineData("nullCapture")] [InlineData("nullRender")] [InlineData("padding")] [InlineData("capacity")] [InlineData("format")] [InlineData("timestamp")]
    public async Task InvalidBuffersFormatAndPaddingFailSafely(string fault)
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route);
        if (fault == "packet") calls.Input.PacketFrames = 2000;
        if (fault == "nullCapture") { calls.Input.CaptureFlags = 0; calls.Input.NullData = true; }
        if (fault == "nullRender") calls.Output.NullData = true;
        if (fault == "padding") calls.Output.Padding = 2000;
        if (fault == "capacity") calls.Output.Capacity = 5000;
        if (fault == "format") calls.Input.ChangedFormat = true;
        if (fault == "timestamp") calls.Input.PacketQpc = 1;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);
        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);
        Assert.True(result.Completed); Assert.NotNull(result.Failure); Assert.False(calls.Input.BufferHeld); Assert.False(calls.Output.BufferHeld);
    }
    [Theory]
    [InlineData("uncertain")] [InlineData("failed")] [InlineData("stagnant")] [InlineData("regress")]
    public async Task InvalidMovingClockDoesNotBecomeAccurateTransport(string fault)
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route);
        calls.Input.ClockResult = fault == "uncertain" ? 1 : fault == "failed" ? Invalidated : 0;
        calls.Input.Stagnant = fault == "stagnant"; calls.Input.RegressClock = fault == "regress";
        await using var session = new WasapiSilentSession(route, new(), calls.Open);
        var result = await session.RunAsync(TimeSpan.FromMilliseconds(700), TestContext.Current.CancellationToken);
        Assert.NotNull(result.Failure); Assert.False(result.MovementProven); Assert.True(result.Completed);
    }
    [Theory]
    [InlineData("PositionRegressed")]
    [InlineData("AdvanceOutsideTolerance")]
    public async Task TerminalReportDistinguishesClockRejectionsThatShareInvalidPosition(string reason)
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        calls.Input.ReadClockOverride = index =>
        {
            // A leitura simulada deve respeitar o relógio monotônico real do teste.
            // Sem aguardar o instante previsto, um runner rápido rejeita o QPC futuro
            // como InvalidTime antes de verificar a falha de posição pretendida.
            long instantePrevisto = calls.Input.StartTime + (long)index * 1_000_000;
            Assert.True(
                SpinWait.SpinUntil(() => WasapiTime.Now100ns() >= instantePrevisto, TimeSpan.FromSeconds(1)),
                "O relógio do teste não alcançou a leitura simulada no prazo.");
            return new(0, 192000, 0, index switch
            {
                0 => 19200,
                1 => 38400,
                _ => reason == "PositionRegressed" ? 1u : 60000u
            }, (ulong)instantePrevisto);
        };
        await using var session = new WasapiSilentSession(route, new(), calls.Open);

        var result = await session.RunAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.True(result.Completed);
        Assert.False(result.TransportObserved);
        Assert.Equal(NativeClockResult.InvalidPosition, result.Capture.ClockStatus);
        string json = JsonSerializer.Serialize(result);
        using var document = JsonDocument.Parse(json);
        var capture = document.RootElement.GetProperty("Capture");
        Assert.True(capture.TryGetProperty("ClockHistory", out var history), "A rejeição precisa de histórico numérico no relatório terminal.");
        Assert.Equal(reason, history.GetProperty("Rejection").GetProperty("Validation").GetProperty("Reason").GetString());
        Assert.Equal(38400UL, history.GetProperty("LastAccepted").GetProperty("Reading").GetProperty("Position").GetUInt64());
        Assert.True(document.RootElement.GetProperty("Playback").GetProperty("ClockHistory").GetProperty("Readings").GetArrayLength() > 0);
        Assert.DoesNotContain(route.Capture.Endpoint.Id, json);
        Assert.DoesNotContain(route.Playback.Endpoint.Id, json);
    }

    [Fact]
    public async Task CancellationAfterRenderAcquireStillReleasesSilentAndStopsBeforeCaptureStart()
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        calls.Output.OnStep = step => { if (step == "GetRender") cancellation.Cancel(); };
        await using var session = new WasapiSilentSession(route, new(), calls.Open);
        var result = await session.RunAsync(Duration, cancellation.Token);
        Assert.True(result.Completed); Assert.Equal(1, result.Playback.PacketsReleased); Assert.False(result.Capture.StartAttempted);
    }
    [Fact]
    public async Task CaptureStartFailureStopsBothRolesAndAcceptsAlreadyStopped()
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        calls.Input.StartResult = Invalidated;
        calls.Input.StopResult = 1;
        await using var session = new WasapiSilentSession(route, new(), calls.Open);

        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

        Assert.True(result.Playback.Started);
        Assert.True(result.Capture.StartAttempted);
        Assert.False(result.Capture.Started);
        Assert.Equal(Invalidated, result.Capture.StartHResult);
        Assert.Equal(1, result.Capture.StopHResult);
        Assert.True(result.Capture.StopConfirmed);
        Assert.True(result.Playback.StopConfirmed);
        Assert.True(result.Completed);
        Assert.False(result.TransportObserved);
    }

    [Fact]
    public async Task FailedStopRetainsLeaseUntilExplicitRetryOnSameOwner()
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        var guard = new TransportActivityGuard();
        calls.Output.StopResult = Invalidated;
        var session = new WasapiSilentSession(route, guard, calls.Open, TimeSpan.FromSeconds(1));
        try
        {
            var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

            Assert.False(result.Completed);
            Assert.True(result.ResourcesRetained);
            Assert.True(result.Capture.Released);
            Assert.False(result.Playback.StopConfirmed);
            Assert.Equal(Invalidated, result.Playback.StopHResult);
            Assert.Equal(0, calls.Output.DisposeCalls);
            Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic));
        }
        finally
        {
            calls.Output.StopResult = 0;
            await session.DisposeAsync();
        }
        Assert.Equal(2, calls.Output.Stops);
        Assert.Equal(1, calls.Output.DisposeCalls);
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task FailedReleaseRetainsLeaseAndNeverRetriesPacketOrDisposesItsParents(bool startupDiscard, bool windowed, bool checkpoints)
    {
        // Com startupDiscard, a pré-condição é de tempo real: o pacote de descontinuidade precisa ser drenado dentro da
        // janela real de produção (500 ms) para seguir o caminho de descarte com ReleaseBuffer(48). Sob carga do runner
        // (check 47431142522) ele chegou fora da janela, foi rejeitado com ReleaseBuffer(0) e a sessão falhou fechada,
        // como a produção deve. Só a assinatura comprovada abaixo torna a tentativa inconclusiva e permite repetir com
        // objetos novos; a última tentativa e qualquer outro resultado seguem as asserções completas. A sessão
        // inconclusiva retém recursos de propósito e fica abandonada como na tentativa final (guard próprio, sem
        // efeito sobre as demais). Janela, prazos, critérios e produção não mudam.
        TransportRoute route;
        Calls calls;
        TransportActivityGuard guard;
        WasapiSilentSession session;
        WasapiSilentSnapshot result;
        for (int attempt = 1; ; attempt++)
        {
            route = WasapiContractTests.Route();
            calls = new Calls(route);
            guard = new TransportActivityGuard();
            if (startupDiscard) calls.Input.StartupFlags = 1;
            calls.Input.ReleaseResult = Invalidated;
            session = new WasapiSilentSession(route, guard, calls.Open, TimeSpan.FromSeconds(1), simulateCaptureTiming: windowed, observeCheckpoints: checkpoints);

            result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

            if (startupDiscard && attempt < StartupDiscardAttempts && StartupPacketAcquiredAfterRealWindow(result, calls.Input))
            {
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"Tentativa {attempt}/{StartupDiscardAttempts} inconclusiva (pacote de inicialização adquirido " +
                    $"{((long)result.Capture.PacketQpc100ns - calls.Input.StartTime) / 10_000} ms após o Start do fake).");
                continue;
            }
            break;
        }

        Assert.True(result.ResourcesRetained);
        Assert.False(result.Completed);
        if (checkpoints) Assert.Equal(WasapiCheckpointStatus.Inactive, session.ReadCheckpoint(route.Capture.Endpoint.Generation).Status);
        Assert.True(result.Capture.BufferInFlight);
        Assert.Null(result.Capture.CaptureTiming);
        Assert.True(result.Capture.StopConfirmed);
        Assert.Equal(Invalidated, result.Capture.ReleaseHResult);
        Assert.Equal(48u, Assert.Single(calls.Input.CaptureReleases));
        Assert.Equal(0, result.Capture.StartupDiscardedPackets);
        Assert.Equal(0, result.Capture.PacketsAccepted);
        Assert.NotNull(result.Capture.CleanupError);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.DisposeAsync().AsTask());
        Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic));
        Assert.Equal(0, calls.Input.DisposeCalls);
        Assert.Single(calls.Log, step => step.Input && step.Step == "ReleaseCapture");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task CancelWhileNativeCaptureIsInFlightRetainsLeaseUntilOwnerReturns(bool windowed, bool checkpoints)
    {
        // Com checkpoints, a leitura OwnerBusy tem pré-condição de tempo real: o diário da captura precisa ter menos de
        // MaxAcknowledgmentAge100ns (500 ms) quando o teste o lê com o proprietário bloqueado em GetCapture. Sob carga
        // do runner (run 47542899897, Debug) a leitura veio OwnerStale, que é a resposta correta da produção para um
        // proprietário parado além do prazo. A thread da captura está bloqueada desde a entrada em GetCapture e o ledger
        // é criado antes do Start, então nenhum reconhecimento da captura é posterior a essa entrada: o intervalo entre
        // ela e o instante anterior à leitura é um limite inferior da idade do diário e nunca a superestima. Só quando
        // esse limite já passa do prazo a leitura OwnerStale é forçada e a tentativa é inconclusiva; todas as demais
        // asserções rodam em toda tentativa, e a última tentativa e qualquer outro status exigem OwnerBusy.
        // Prazo, critérios e produção não mudam.
        for (int attempt = 1; ; attempt++)
        {
            var route = WasapiContractTests.Route();
            var calls = new Calls(route);
            var guard = new TransportActivityGuard();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var enteredAt = new long[1];
            bool busyInconclusive = false;
            using var release = new ManualResetEventSlim();
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            calls.Input.OnStep = step =>
            {
                if (step != "GetCapture") return;
                Volatile.Write(ref enteredAt[0], WasapiTime.Now100ns());
                entered.TrySetResult();
                Assert.True(release.Wait(TimeSpan.FromSeconds(8)));
            };
            var session = new WasapiSilentSession(route, guard, calls.Open, TimeSpan.FromSeconds(1), simulateCaptureTiming: windowed, observeCheckpoints: checkpoints);
            try
            {
                var running = session.RunAsync(TimeSpan.FromSeconds(3), cancel.Token);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                if (checkpoints)
                {
                    long readAt = WasapiTime.Now100ns();
                    var status = session.ReadCheckpoint(route.Capture.Endpoint.Generation).Status;
                    long ageLowerBound = readAt - Volatile.Read(ref enteredAt[0]);
                    busyInconclusive = attempt < InFlightCheckpointAttempts && status == WasapiCheckpointStatus.OwnerStale &&
                        ageLowerBound > WasapiCheckpointLedger.MaxAcknowledgmentAge100ns;
                    if (busyInconclusive)
                        TestContext.Current.TestOutputHelper?.WriteLine(
                            $"Tentativa {attempt}/{InFlightCheckpointAttempts} inconclusiva (leitura {ageLowerBound / 10_000} ms " +
                            "após a entrada em GetCapture; OwnerStale forçado pelo prazo do diário).");
                    else
                        Assert.True(status == WasapiCheckpointStatus.OwnerBusy,
                            $"Esperado OwnerBusy, obtido {status}; leitura {ageLowerBound / 10_000} ms após a entrada em GetCapture " +
                            $"(prazo do diário {WasapiCheckpointLedger.MaxAcknowledgmentAge100ns / 10_000} ms), tentativa {attempt}/{InFlightCheckpointAttempts}.");
                }
                cancel.Cancel();
                var result = await running;
                if (checkpoints)
                    Assert.Equal(WasapiCheckpointStatus.Inactive, session.ReadCheckpoint(route.Capture.Endpoint.Generation).Status);

                Assert.True(result.ResourcesRetained);
                Assert.False(result.DurationReached);
                Assert.Null(result.Capture.ClockHistory);
                Assert.Null(result.Playback.ClockHistory);
                Assert.Null(guard.TryAcquire(AudioActivity.NativePreparation));
            }
            finally
            {
                release.Set();
                await session.DisposeAsync();
            }
            Assert.Equal(1, calls.Input.DisposeCalls);
            Assert.Single(calls.Log, step => step.Input && step.Step == "ReleaseCapture");
            Assert.Equal(0, calls.Input.ReleasedFrames);
            using var lease = guard.TryAcquire(AudioActivity.NativePreparation);
            Assert.NotNull(lease);
            if (!busyInconclusive) return;
        }
    }

    private const int InFlightCheckpointAttempts = 3;

    [Fact]
    public async Task CurrentGenerationInvalidatesBeforeCaptureStart()
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        await using var session = new WasapiSilentSession(route, new(), calls.Open);
        calls.Output.OnStep = step =>
        {
            if (step == "Start") session.Invalidate(route.Capture.Endpoint.Generation);
        };

        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

        Assert.Equal("SelectionInvalidated", result.Failure);
        Assert.True(result.Completed);
        Assert.False(result.Capture.StartAttempted);
        Assert.True(result.Playback.StopConfirmed);
        Assert.False(result.TransportObserved);
    }

    [Theory]
    [InlineData(250, false)]
    [InlineData(2600, true)]
    public async Task WindowedSessionRequiresSustainedCorroboratedCapture(int milliseconds, bool expected)
    {
        // A pré-condição deste caso é de tempo real: o pacote de descontinuidade de inicialização, que o fake produz
        // 10 ms depois do Start, precisa ser drenado dentro da janela real de produção (500 ms). Sob carga do runner,
        // a thread de captura já ficou parada ~0,8 s antes do primeiro dreno (CI 47516050254) e a sessão falhou
        // fechada, como a produção deve. Só essa assinatura exata, comprovada abaixo, torna a tentativa inconclusiva
        // e permite repetir o cenário com objetos novos; a última tentativa e qualquer outro resultado seguem as
        // asserções completas. Janela, prazos, critérios e produção não mudam.
        // A mesma pré-condição vale para o relógio: o frescor é medido a partir do Start (500 ms), mas dreno e leitura
        // do relógio só rodam com o ticket de entrega válido. No CI 47531498436 o primeiro dreno válido veio tarde (32
        // pacotes de uma vez, o teto do laço, observação de só 86 ms e nenhuma leitura do relógio) e a primeira checagem
        // já passou dos 500 ms: a sessão falhou fechada com ClockProgressExpired, como a produção deve. Só essa
        // assinatura, comprovada abaixo, também é inconclusiva.
        for (int attempt = 1; ; attempt++)
        {
            var route = WasapiContractTests.Route();
            var calls = new Calls(route);
            calls.Input.PacketFrames = 480;
            calls.Input.NominalPacketCadence = true;
            calls.Input.StartupFlags = 3;
            await using var session = new WasapiSilentSession(route, new(), calls.Open, simulateCaptureTiming: true);

            var result = await session.RunAsync(TimeSpan.FromMilliseconds(milliseconds), TestContext.Current.CancellationToken);

            // Mensagem de diagnóstico: mostra o motivo do encerramento quando a sessão termina antes da janela pedida.
            string evidence = $"tentativa={attempt}/{WindowedAttempts}; Failure={result.Failure}; HResult={result.HResult}; " +
                $"observação={result.Observation100ns / 10_000} ms; " +
                $"Capture.Error={result.Capture.Error}; CaptureTiming.Failure={result.Capture.CaptureTiming?.Failure}; " +
                $"PacketRejection={result.Capture.PacketRejection}; aceitos={result.Capture.PacketsAccepted}; " +
                $"contínuos={result.Capture.CaptureTiming?.ContinuousPackets}; descartados={result.Capture.StartupDiscardedPackets}; " +
                $"Playback.Error={result.Playback.Error}; " +
                // Tempo real da thread de captura (instantes relativos ao Start do fake): distingue uma parada da thread
                // (maior intervalo acima do frescor de 500 ms) de uma falha com iterações regulares.
                $"leituras do relógio={calls.Input.ClockReads}; última leitura do relógio={SinceStart(calls.Input, calls.Input.LastClockReadAt)}; " +
                $"maior intervalo entre iterações={calls.Input.MaxIterationGap / 10_000} ms, terminado em " +
                $"{SinceStart(calls.Input, calls.Input.MaxIterationGapEndedAt)}; última iteração={SinceStart(calls.Input, calls.Input.LastIterationAt)}";
            if (attempt < WindowedAttempts && StartupPacketDrainedAfterRealWindow(result, calls.Input))
            {
                TestContext.Current.TestOutputHelper?.WriteLine("Tentativa inconclusiva (primeiro dreno fora da janela real): " + evidence);
                continue;
            }
            if (attempt < WindowedAttempts && FirstClockCheckExpiredAfterLateFirstDrain(result, calls))
            {
                TestContext.Current.TestOutputHelper?.WriteLine("Tentativa inconclusiva (primeiro dreno válido atrasado, relógio nunca lido): " +
                    evidence + $"; primeira aquisição {(calls.Input.FirstCaptureAcquiredAt - calls.Input.StartTime) / 10_000} ms após o Start do fake");
                continue;
            }
            Assert.True(result.Completed, evidence);
            Assert.True(result.DurationReached, evidence);
            Assert.Null(result.Failure);
            Assert.Equal(expected, result.TransportObserved);
            Assert.Equal(expected, result.Capture.CaptureTiming!.Confirmed);
            Assert.Equal(result.Capture.PacketsAccepted, result.Capture.CaptureTiming.ContinuousPackets);
            Assert.Equal(1, result.Capture.StartupDiscardedPackets);
            Assert.Null(result.Playback.CaptureTiming);
            return;
        }
    }

    // Verdadeiro somente quando a sessão falhou fechada por ClockProgressExpired sem nunca ter lido o relógio de captura,
    // com todos os pacotes aceitos, contínuos e liberados, e a primeira aquisição ocorreu mais de 100 ms depois do Start
    // do fake. O fake disponibiliza o pacote de inicialização 10 ms após o Start, e toda iteração com ticket válido drena
    // antes de checar o relógio; logo, nenhuma iteração com ticket válido rodou entre ~10 ms e a primeira aquisição, seja
    // porque a thread de captura ficou parada, seja porque a continuação assíncrona que habilita o ticket depois do
    // Started atrasou. Ambos são escassez de CPU do runner, não lógica da produção. A ausência de qualquer leitura prova
    // que a checagem que falhou foi a primeira devida depois desse atraso. Uma regressão sistemática que atrase o
    // primeiro dreno ou suprima a leitura casa em todas as tentativas e falha na última.
    private static bool FirstClockCheckExpiredAfterLateFirstDrain(WasapiSilentSnapshot result, Calls calls) =>
        calls.Input.Started &&
        result.Failure == "Capture" && !result.TransportObserved &&
        result.Capture.Error == nameof(InvalidOperationException) &&
        result.Capture.CaptureTiming is { Failure: "ClockProgressExpired", ClockAccumulated: null } timing &&
        result.Capture.PacketRejection is null &&
        result.Capture.StartupDiscardedPackets == 1 && result.Capture.PacketsAccepted == timing.ContinuousPackets &&
        result.Capture.PacketsAcquired == result.Capture.PacketsAccepted + 1 &&
        result.Capture.PacketsReleased == result.Capture.PacketsAcquired &&
        !calls.Log.Any(step => step.Input && step.Step == "ReadClock") &&
        calls.Input.FirstCaptureAcquiredAt - calls.Input.StartTime > FirstClockReading100ns;

    // Instante real relativo ao Start do fake, só para mensagens de diagnóstico; zero significa que o evento não ocorreu.
    private static string SinceStart(Role role, long at) => at == 0 ? "nenhuma" : $"{(at - role.StartTime) / 10_000} ms";

    // Cópia de nextClock = startTime + 1_000_000 (100 ms) de WasapiSilentSession; só classifica a tentativa.
    private const long FirstClockReading100ns = 1_000_000;

    // Cópia da janela privada StartupDiscardWindow100ns de WasapiSilentSession (500 ms), usada só para classificar
    // a tentativa; a produção continua aplicando o próprio valor.
    internal const long StartupDiscardWindow100ns = 5_000_000;
    private const int WindowedAttempts = 3;
    private const int StartupDiscardAttempts = 3;

    // Verdadeiro somente quando o único pacote adquirido era o de descontinuidade de inicialização, foi devolvido com
    // ReleaseBuffer(0) (rejeitado antes do consumo) e o fake o carimbou mais de 500 ms depois do próprio Start. Com os
    // recursos retidos o snapshot não é unido e PacketRejection fica nulo, então o atraso usa PacketQpc100ns: o fake
    // carimba o pacote em GetBuffer, antes do instante medido pela produção, e o Start do fake ocorre depois de
    // startRequested100ns; a diferença é um limite inferior e nunca superestima o atraso visto pela produção.
    private static bool StartupPacketAcquiredAfterRealWindow(WasapiSilentSnapshot result, Role input) =>
        input.Started && result.ResourcesRetained && !result.Completed &&
        result.Capture.PacketsAcquired == 1 && result.Capture.PacketsReleased == 0 &&
        result.Capture.PacketsAccepted == 0 && result.Capture.StartupDiscardedPackets == 0 &&
        result.Capture.ReleaseHResult == Invalidated &&
        input.CaptureReleases.Count == 1 && input.CaptureReleases.TryPeek(out uint released) && released == 0 &&
        (result.Capture.PacketFlags & (uint)TransportPacketFlags.Discontinuity) != 0 && result.Capture.PacketPosition == 0 &&
        result.Capture.PacketQpc100ns >= (ulong)input.StartTime &&
        (long)result.Capture.PacketQpc100ns - input.StartTime > StartupDiscardWindow100ns;

    // Verdadeiro somente quando a sessão falhou fechada no primeiro pacote, um pacote de descontinuidade produzido pelo
    // fake 10 ms após o Start, porque o dreno ocorreu depois da janela real. O Start do fake acontece logo após
    // startRequested100ns na mesma thread, então medir a partir dele nunca superestima o atraso visto pela produção.
    private static bool StartupPacketDrainedAfterRealWindow(WasapiSilentSnapshot result, Role input) =>
        input.Started &&
        result.Failure == "Capture" && !result.TransportObserved &&
        result.Capture.Error == nameof(InvalidOperationException) &&
        result.Capture.PacketsAcquired == 1 && result.Capture.PacketsAccepted == 0 && result.Capture.StartupDiscardedPackets == 0 &&
        result.Capture.PacketRejection is { Reason: WasapiCapturePacketRejectionReason.UnexpectedDiscontinuity, PreviousAccepted: null } rejection &&
        (rejection.Flags & (uint)TransportPacketFlags.Discontinuity) != 0 && rejection.Position == 0 &&
        rejection.Qpc100ns == (ulong)input.StartTime + 100000 &&
        rejection.CheckedAt100ns - input.StartTime > StartupDiscardWindow100ns;

    // Verdadeiro somente quando a sessão falhou fechada no próprio pacote de inicialização (o primeiro e único adquirido,
    // posição 0, com descontinuidade), rejeitado por UnexpectedDiscontinuity com ReleaseBuffer(0), e a produção o checou
    // mais de 500 ms depois do Start do fake. Como é o primeiro pacote adquirido, a única razão possível para essa
    // rejeição é a janela real; o Start do fake ocorre depois de startRequested100ns na mesma thread, então medir a
    // partir dele nunca superestima o atraso visto pela produção. Fake sem cadência nominal: ele carimba o pacote com o
    // relógio real em GetBuffer, logo o carimbo não pode ser anterior ao Start. Uma regressão sistemática que rejeite o
    // pacote de inicialização dentro da janela não casa (atraso ≤ 500 ms); uma que atrase o dreno casa em todas as
    // tentativas e falha na última. Quando o caso injeta o carimbo (injectedQpc), exige-se exatamente esse carimbo em
    // vez de um carimbo posterior ao Start; o atraso continua medido por CheckedAt100ns, nunca pelo carimbo.
    internal static bool StartupPacketRejectedAfterRealWindow(WasapiSilentSnapshot result, Role input, ulong? injectedQpc = null) =>
        input.Started &&
        result.Completed && !result.ResourcesRetained &&
        result.Failure == "Capture" && !result.TransportObserved &&
        result.Capture.Error == nameof(InvalidOperationException) &&
        result.Capture.PacketsAcquired == 1 && result.Capture.PacketsReleased == 1 &&
        result.Capture.PacketsAccepted == 0 && result.Capture.StartupDiscardedPackets == 0 &&
        result.Capture.PacketRejection is { Reason: WasapiCapturePacketRejectionReason.UnexpectedDiscontinuity, PreviousAccepted: null } rejection &&
        (rejection.Flags & (uint)TransportPacketFlags.Discontinuity) != 0 && rejection.Position == 0 &&
        (injectedQpc is { } qpc ? rejection.Qpc100ns == qpc : rejection.Qpc100ns >= (ulong)input.StartTime) &&
        rejection.CheckedAt100ns - input.StartTime > StartupDiscardWindow100ns &&
        input.CaptureReleases.Count == 1 && input.CaptureReleases.TryPeek(out uint released) && released == 0;

    // Evidência de tempo real só para mensagens (instantes relativos ao Start do fake); não altera nenhum critério.
    private static string StartupEvidence(int attempt, WasapiSilentSnapshot result, Calls calls) =>
        $"tentativa={attempt}/{StartupDiscardAttempts}; Failure={result.Failure}; HResult={result.HResult}; " +
        $"Completed={result.Completed}; DurationReached={result.DurationReached}; observação={result.Observation100ns / 10_000} ms; " +
        $"Capture.Error={result.Capture.Error}; Playback.Error={result.Playback.Error}; PacketRejection={result.Capture.PacketRejection}; " +
        $"adquiridos={result.Capture.PacketsAcquired}; aceitos={result.Capture.PacketsAccepted}; liberados={result.Capture.PacketsReleased}; " +
        $"descartados={result.Capture.StartupDiscardedPackets}; movimento captura/reprodução={result.Capture.MovementSamples}/{result.Playback.MovementSamples}; " +
        $"produzidos={result.ProducedFrames}; lidos={result.ReadFrames}; " +
        $"releases={string.Join(",", calls.Input.CaptureReleases)}; leituras do relógio={calls.Input.ClockReads}; " +
        $"primeira aquisição={SinceStart(calls.Input, calls.Input.FirstCaptureAcquiredAt)}; " +
        $"maior intervalo entre iterações={calls.Input.MaxIterationGap / 10_000} ms, terminado em " +
        $"{SinceStart(calls.Input, calls.Input.MaxIterationGapEndedAt)}";

    [Fact]
    public async Task WindowedSessionRejectsGapWithZeroReleaseAndKeepsTheGuardUntilCleanup()
    {
        var route = WasapiContractTests.Route();
        var calls = new Calls(route);
        var guard = new TransportActivityGuard();
        calls.Input.PacketFrames = 480;
        calls.Input.NominalPacketCadence = true;
        calls.Input.SecondPacketOffset = 1;
        calls.Input.OnStep = step =>
        {
            if (step == "ReleaseCapture") Assert.Null(guard.TryAcquire(AudioActivity.ShortDiagnostic));
        };
        await using var session = new WasapiSilentSession(route, guard, calls.Open, simulateCaptureTiming: true);

        var result = await session.RunAsync(Duration, TestContext.Current.CancellationToken);

        Assert.True(result.Completed);
        Assert.False(result.TransportObserved);
        Assert.Equal("Capture", result.Failure);
        Assert.Equal("PacketPositionNotContiguous", result.Capture.CaptureTiming!.Failure);
        Assert.Equal(new uint[] { 480, 0 }, calls.Input.CaptureReleases.ToArray());
        Assert.Equal(1, result.Capture.PacketsAccepted);
        using var lease = guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task OldGenerationCannotInvalidateAndConcurrentDisposeIsSafe()
    {
        var route = WasapiContractTests.Route(); var calls = new Calls(route);
        var session = new WasapiSilentSession(route, new(), calls.Open);
        var running = session.RunAsync(Duration, TestContext.Current.CancellationToken);
        session.Invalidate(route.Capture.Endpoint.Generation - 1);
        var result = await running; Assert.Null(result.Failure);
        await Task.WhenAll(session.DisposeAsync().AsTask(), session.DisposeAsync().AsTask());
        Assert.Equal(1, calls.Input.DisposeCalls); Assert.Equal(1, calls.Output.DisposeCalls);
    }
}
