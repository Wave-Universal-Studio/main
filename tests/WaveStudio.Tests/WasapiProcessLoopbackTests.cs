using System.Runtime.InteropServices;
using Xunit;
using WaveStudio.Audio.Engine;

namespace WaveStudio.Tests;

public sealed class WasapiProcessLoopbackTests
{
    private static readonly ProcessLoopbackTarget Target = new(42000, 123);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProbeReallyActivatesAndPreparesWithoutStart()
    {
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        var loopback = new WasapiProcessLoopback(_ => process, target =>
        {
            Assert.Equal(Target, target);
            Assert.Equal(ApartmentState.MTA, Thread.CurrentThread.GetApartmentState());
            return client;
        });

        var result = await loopback.ProbeAsync(Target, Token);

        Assert.Equal(ProcessLoopbackStatus.Ready, result.Status);
        Assert.Equal(44100, WasapiProcessLoopback.Format.SampleRate);
        Assert.Equal(16, WasapiProcessLoopback.Format.ContainerBits);
        Assert.Equal(2, WasapiProcessLoopback.Format.Channels);
        Assert.Equal(["prepare", "open", "dispose-packets", "dispose"], client.Calls);
        Assert.True(process.Disposed);
    }

    [Theory]
    [InlineData(unchecked((int)0x80004001), true)]
    [InlineData(unchecked((int)0x80004002), true)]
    [InlineData(unchecked((int)0x80070032), true)]
    [InlineData(unchecked((int)0x80070057), false)]
    [InlineData(unchecked((int)0x88890010), false)]
    public async Task GetActualActivationFailure(int resultCode, bool unsupported)
    {
        var process = new FakeProcess(Target);
        var loopback = new WasapiProcessLoopback(_ => process, _ => throw Marshal.GetExceptionForHR(resultCode, new nint(-1))!);
        var result = await loopback.ProbeAsync(Target, Token);

        Assert.Equal(unsupported ? ProcessLoopbackStatus.Unsupported : ProcessLoopbackStatus.ActivationFailed, result.Status);
        Assert.Equal(resultCode, result.HResult);
        Assert.True(process.Disposed);
    }

    [Fact]
    public async Task RejectSelfAndReusedPidBeforeActivation()
    {
        var loopback = new WasapiProcessLoopback(_ => new FakeProcess(Target with { StartTimeUtcTicks = 124 }),
            _ => throw new InvalidOperationException("Não deveria ativar."));

        Assert.Equal(ProcessLoopbackStatus.TargetUnavailable, (await loopback.ProbeAsync(Target, Token)).Status);
        Assert.Equal(ProcessLoopbackStatus.TargetUnavailable,
            (await loopback.ProbeAsync(new(Environment.ProcessId, 123), Token)).Status);
        Assert.Null(WasapiProcessLoopback.TrySelectProcess(Environment.ProcessId));
    }

    [Fact]
    public async Task ExitDuringActivationDisposesWithoutStart()
    {
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        var loopback = new WasapiProcessLoopback(_ => process, _ =>
        {
            process.Exit.Set();
            return client;
        });

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), Token);

        Assert.Equal(ProcessLoopbackStatus.TargetUnavailable, result.Status);
        Assert.Equal(["dispose"], client.Calls);
        Assert.True(process.Disposed);
    }

    [Fact]
    public async Task CancellationDuringActivationReleasesLateClientWithoutStart()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        var loopback = new WasapiProcessLoopback(_ => process, _ =>
        {
            cancellation.Cancel();
            return client;
        });

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), cancellation.Token);

        Assert.Equal(ProcessLoopbackStatus.Cancelled, result.Status);
        Assert.Equal(["dispose"], client.Calls);
        Assert.True(process.Disposed);
    }

    [Fact]
    public async Task CancellationAfterPacketAnnouncementDoesNotAcquireBuffer()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        client.Packets.OnNext = cancellation.Cancel;
        client.Ready.Set();
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), cancellation.Token);

        Assert.Equal(ProcessLoopbackStatus.Cancelled, result.Status);
        Assert.Equal(["prepare", "open", "start", "next", "stop", "dispose-packets", "dispose"], client.Calls);
    }

    [Fact]
    public async Task RejectsUnsupportedFormatWithoutStartOrFallback()
    {
        const int unsupportedFormat = unchecked((int)0x88890008);
        var process = new FakeProcess(Target);
        using var client = new FakeClient { OnPrepare = () => throw new COMException("Formato rejeitado.", unsupportedFormat) };
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.ProbeAsync(Target, Token);

        Assert.Equal(ProcessLoopbackStatus.FormatRejected, result.Status);
        Assert.Equal(unsupportedFormat, result.HResult);
        Assert.Equal(["prepare", "dispose"], client.Calls);
    }

    [Fact]
    public void ReadsOsProcessIdentityAndWaitHandleWithoutAudio()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        using var lease = NativeProcessLoopbackTarget.Open(Environment.ProcessId);

        Assert.NotNull(lease);
        Assert.Equal(new ProcessLoopbackTarget(current.Id, current.StartTime.ToUniversalTime().Ticks), lease.Identity);
        Assert.False(lease.Exited.WaitOne(0));
    }

    [Fact]
    public async Task ReleaseBeforePublishingAndZeroSilentPacket()
    {
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        client.Packets.Buffer = new(0, 0, 2, (uint)TransportPacketFlags.Silent, 23, 56);
        client.Ready.Set();
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.CaptureAsync(Target, (packet, bytes) =>
        {
            Assert.Equal("release", client.Calls[^1]);
            Assert.Equal(2U, packet.Frames);
            Assert.Equal(23UL, packet.Position);
            Assert.Equal(56UL, packet.Qpc100ns);
            Assert.Equal(TransportPacketFlags.Silent, packet.Flags);
            Assert.Equal(new byte[8], bytes.ToArray());
            return false;
        }, Token);

        Assert.Equal(ProcessLoopbackStatus.Stopped, result.Status);
        Assert.Equal(["prepare", "open", "start", "next", "get", "release", "stop", "dispose-packets", "dispose"], client.Calls);
    }

    [Fact]
    public async Task CopiesWholeFramesBeforeReturningNativeBuffer()
    {
        byte[] source = [1, 2, 3, 4, 5, 6, 7, 8];
        nint pointer = Marshal.AllocHGlobal(source.Length);
        try
        {
            Marshal.Copy(source, 0, pointer, source.Length);
            var process = new FakeProcess(Target);
            using var client = new FakeClient();
            client.Packets.Buffer = new(0, pointer, 2, 0, 23, 56);
            client.Packets.OnRelease = () => Marshal.Copy(new byte[8], 0, pointer, 8);
            client.Ready.Set();
            var loopback = new WasapiProcessLoopback(_ => process, _ => client);

            var result = await loopback.CaptureAsync(Target, (_, bytes) =>
            {
                Assert.Equal(source, bytes.ToArray());
                return false;
            }, Token);

            Assert.Equal(ProcessLoopbackStatus.Stopped, result.Status);
        }
        finally { Marshal.FreeHGlobal(pointer); }
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(2, 1)]
    [InlineData(2, 4)]
    [InlineData(2, 8)]
    public async Task RejectMalformedPacketButAlwaysReleaseAcquiredFrames(int frames, int flags)
    {
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        client.Packets.Buffer = new(0, 0, (uint)frames, (uint)flags, 1, 2);
        client.Ready.Set();
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), Token);

        Assert.Equal(ProcessLoopbackStatus.PacketRejected, result.Status);
        Assert.Equal((uint)frames, client.Packets.ReleasedFrames);
        Assert.Contains("stop", client.Calls);
    }

    [Fact]
    public async Task RejectsOversizedAnnouncementWithoutTakingNativeBuffer()
    {
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        client.Packets.AnnouncedFrames = WasapiProcessLoopback.SampleRate + 1;
        client.Ready.Set();
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), Token);

        Assert.Equal(ProcessLoopbackStatus.PacketRejected, result.Status);
        Assert.Equal(["prepare", "open", "start", "next", "stop", "dispose-packets", "dispose"], client.Calls);
    }

    [Fact]
    public async Task ExitDuringBufferReleaseSuppressesDelivery()
    {
        var process = new FakeProcess(Target);
        using var client = new FakeClient();
        client.Packets.Buffer = new(0, 0, 2, (uint)TransportPacketFlags.Silent, 1, 2);
        client.Packets.OnRelease = () => process.Exit.Set();
        client.Ready.Set();
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), Token);

        Assert.Equal(ProcessLoopbackStatus.TargetUnavailable, result.Status);
        Assert.Contains("stop", client.Calls);
    }

    [Fact]
    public async Task CancellationWakesOwnerWithNoAudioAndStops()
    {
        using var started = new ManualResetEventSlim();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var process = new FakeProcess(Target);
        using var client = new FakeClient { OnStart = started.Set };
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var capture = loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), cancellation.Token);
        Assert.True(started.Wait(TimeSpan.FromSeconds(5), Token));
        cancellation.Cancel();
        var result = await capture.WaitAsync(TimeSpan.FromSeconds(5), Token);

        Assert.Equal(ProcessLoopbackStatus.Cancelled, result.Status);
        Assert.Contains("stop", client.Calls);
    }

    [Fact]
    public async Task ReleaseFailureRetainsOwnerAndSuppressesDelivery()
    {
        var process = new FakeProcess(Target);
        var client = new FakeClient();
        client.Packets.Buffer = new(0, 0, 2, (uint)TransportPacketFlags.Silent, 1, 2);
        client.Packets.ReleaseResult = unchecked((int)0x88890007);
        client.Ready.Set();
        var loopback = new WasapiProcessLoopback(_ => process, _ => client);

        var result = await loopback.CaptureAsync(Target, (_, _) => throw new InvalidOperationException(), Token);

        Assert.Equal(ProcessLoopbackStatus.CleanupFailed, result.Status);
        Assert.Equal(client.Packets.ReleaseResult, result.HResult);
        Assert.Equal(["prepare", "open", "start", "next", "get", "release", "stop"], client.Calls);
        Assert.Equal(ProcessLoopbackStatus.Busy, (await loopback.ProbeAsync(Target, Token)).Status);
    }

    private sealed class FakeProcess(ProcessLoopbackTarget identity) : IProcessLoopbackTargetLease
    {
        public ManualResetEvent Exit { get; } = new(false);
        public WaitHandle Exited => Exit;
        public ProcessLoopbackTarget Identity { get; } = identity;
        public bool Disposed { get; private set; }
        public void Dispose() { Disposed = true; Exit.Dispose(); }
    }

    private sealed class FakeClient : IProcessLoopbackClient
    {
        private readonly int ownerThread = Environment.CurrentManagedThreadId;
        private int? firstUseThread;
        private bool disposed;
        public FakeClient() => Packets = new(WriteCall);
        public List<string> Calls { get; } = [];
        public FakePackets Packets { get; }
        public AutoResetEvent Ready { get; } = new(false);
        public WaitHandle CaptureReady => Ready;
        public Action? OnStart { get; init; }
        public Action? OnPrepare { get; init; }
        public void Prepare() { WriteCall("prepare"); OnPrepare?.Invoke(); }
        public IWasapiCapturePackets OpenPackets() { WriteCall("open"); return Packets; }
        public void Start() { WriteCall("start"); OnStart?.Invoke(); }
        public void Stop() => WriteCall("stop");
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (firstUseThread is null && Environment.CurrentManagedThreadId == ownerThread)
            {
                Ready.Dispose();
                return;
            }
            WriteCall("dispose");
            Ready.Dispose();
        }

        private void WriteCall(string call)
        {
            firstUseThread ??= Environment.CurrentManagedThreadId;
            Assert.Equal(firstUseThread, Environment.CurrentManagedThreadId);
            Assert.Equal(ApartmentState.MTA, Thread.CurrentThread.GetApartmentState());
            Calls.Add(call);
        }
    }

    private sealed class FakePackets(Action<string> record) : IWasapiCapturePackets
    {
        public WasapiCaptureBuffer Buffer { get; set; }
        public Action? OnRelease { get; set; }
        public uint ReleasedFrames { get; private set; }
        public int ReleaseResult { get; set; }
        public Action? OnNext { get; set; }
        public uint AnnouncedFrames { get; set; } = 2;
        public uint NextPacketSize() { record("next"); OnNext?.Invoke(); return AnnouncedFrames; }
        public WasapiCaptureBuffer GetBuffer() { record("get"); return Buffer; }
        public int ReleaseBuffer(uint framesRead) { record("release"); ReleasedFrames = framesRead; OnRelease?.Invoke(); return ReleaseResult; }
        public void Dispose() => record("dispose-packets");
    }
}
