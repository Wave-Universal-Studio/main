using System.Runtime.InteropServices;
using NAudio.Wave;

namespace WaveStudio.Audio.Engine;

internal readonly record struct ProcessLoopbackTarget(int ProcessId, long StartTimeUtcTicks);
internal readonly record struct ProcessLoopbackPacket(uint Frames, TransportPacketFlags Flags, ulong Position, ulong Qpc100ns);

// O span só vale durante a chamada síncrona na MTA. Use entrega não bloqueante e retorne false para parar.
internal delegate bool ProcessLoopbackPacketHandler(ProcessLoopbackPacket packet, ReadOnlySpan<byte> pcm16);

internal enum ProcessLoopbackStatus
{
    Ready,
    Stopped,
    TargetUnavailable,
    Unsupported,
    ActivationFailed,
    FormatRejected,
    PreparationFailed,
    StartFailed,
    PacketRejected,
    CaptureFailed,
    DeliveryFailed,
    Cancelled,
    Busy,
    CleanupFailed
}

internal readonly record struct ProcessLoopbackProbeResult(
    ProcessLoopbackStatus Status, int? HResult);

internal readonly record struct ProcessLoopbackCaptureResult(ProcessLoopbackStatus Status, int? HResult);

internal interface IProcessLoopbackTargetLease : IDisposable
{
    ProcessLoopbackTarget Identity { get; }
    WaitHandle Exited { get; }
}

internal interface IProcessLoopbackClient : IDisposable
{
    WaitHandle CaptureReady { get; }
    void Prepare();
    IWasapiCapturePackets OpenPackets();
    void Start();
    void Stop();
}

// A disponibilidade exige ativação e preparação bem-sucedidas para a seleção atual.
internal sealed class WasapiProcessLoopback
{
    internal const int SampleRate = 44100;
    internal const int ContainerBits = 16;
    internal const int Channels = 2;
    private const int MaximumBufferFrames = SampleRate;
    internal const int BufferEmpty = 0x08890001;
    private const int UnsupportedFormat = unchecked((int)0x88890008);

    private static readonly OperationGate NativeGate = new();
    private readonly OperationGate gate;
    private readonly Func<int, IProcessLoopbackTargetLease?> openTarget;
    private readonly Func<ProcessLoopbackTarget, IProcessLoopbackClient> activate;

    public WasapiProcessLoopback() : this(NativeProcessLoopbackTarget.Open, NativeProcessLoopbackClient.Activate, NativeGate) { }

    internal WasapiProcessLoopback(Func<int, IProcessLoopbackTargetLease?> openTarget,
        Func<ProcessLoopbackTarget, IProcessLoopbackClient> activate) : this(openTarget, activate, new()) { }

    private WasapiProcessLoopback(Func<int, IProcessLoopbackTargetLease?> openTarget,
        Func<ProcessLoopbackTarget, IProcessLoopbackClient> activate, OperationGate gate)
    {
        this.openTarget = openTarget;
        this.activate = activate;
        this.gate = gate;
    }

    public static WasapiPcm Format { get; } = WasapiPcm.From(new WaveFormat(SampleRate, ContainerBits, Channels));

    public static ProcessLoopbackTarget? TrySelectProcess(int processId)
    {
        if (!IsSelectable(processId))
            return null;
        using var target = NativeProcessLoopbackTarget.Open(processId);
        return target is not null && !target.Exited.WaitOne(0) ? target.Identity : null;
    }

    public Task<ProcessLoopbackProbeResult> ProbeAsync(ProcessLoopbackTarget target, CancellationToken cancellation = default)
        => RunAsync(target, null, cancellation);

    public async Task<ProcessLoopbackCaptureResult> CaptureAsync(ProcessLoopbackTarget target,
        ProcessLoopbackPacketHandler onPacket, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(onPacket);
        var result = await RunAsync(target, onPacket, cancellation).ConfigureAwait(false);
        return new(result.Status, result.HResult);
    }

    private Task<ProcessLoopbackProbeResult> RunAsync(ProcessLoopbackTarget target, ProcessLoopbackPacketHandler? onPacket,
        CancellationToken cancellation)
    {
        if (!IsSelectable(target.ProcessId) || target.StartTimeUtcTicks <= 0)
            return Task.FromResult(new ProcessLoopbackProbeResult(ProcessLoopbackStatus.TargetUnavailable, null));
        if (cancellation.IsCancellationRequested)
            return Task.FromResult(new ProcessLoopbackProbeResult(ProcessLoopbackStatus.Cancelled, null));
        if (Interlocked.CompareExchange(ref gate.Active, 1, 0) != 0)
            return Task.FromResult(new ProcessLoopbackProbeResult(ProcessLoopbackStatus.Busy, null));

        var lease = gate == NativeGate ? TransportActivityGuard.Shared.TryAcquire(AudioActivity.IsolatedTransport) : null;
        if (gate == NativeGate && lease is null)
        {
            Volatile.Write(ref gate.Active, 0);
            return Task.FromResult(new ProcessLoopbackProbeResult(ProcessLoopbackStatus.Busy, null));
        }

        var completion = new TaskCompletionSource<ProcessLoopbackProbeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var owner = new Thread(() =>
            {
                var result = Run(target, onPacket, cancellation);
                if (result.Status != ProcessLoopbackStatus.CleanupFailed)
                {
                    lease?.Dispose();
                    Volatile.Write(ref gate.Active, 0);
                }
                completion.SetResult(result);
                // Uma devolução ou parada incerta retém também a MTA e a exclusão do recurso.
                if (result.Status == ProcessLoopbackStatus.CleanupFailed && gate == NativeGate)
                    Thread.Sleep(Timeout.Infinite);
            }) { IsBackground = true, Name = "Wave Studio WASAPI Process Loopback" };
            owner.SetApartmentState(ApartmentState.MTA);
            owner.Start();
        }
        catch
        {
            lease?.Dispose();
            Volatile.Write(ref gate.Active, 0);
            throw;
        }
        return completion.Task;
    }

    private ProcessLoopbackProbeResult Run(ProcessLoopbackTarget target, ProcessLoopbackPacketHandler? onPacket,
        CancellationToken cancellation)
    {
        var scope = new WasapiResourceScope();
        IProcessLoopbackClient? client = null;
        bool startAttempted = false;
        ProcessLoopbackStatus stage = ProcessLoopbackStatus.TargetUnavailable;
        ProcessLoopbackProbeResult result;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var process = openTarget(target.ProcessId);
            if (process is null)
                throw new TargetUnavailableException();
            scope.Add(process);
            RequireCurrentTarget(process, target, cancellation);

            stage = ProcessLoopbackStatus.ActivationFailed;
            client = scope.Add(activate(target));
            RequireCurrentTarget(process, target, cancellation);

            stage = ProcessLoopbackStatus.PreparationFailed;
            client.Prepare();
            RequireCurrentTarget(process, target, cancellation);
            var packets = scope.Add(client.OpenPackets());
            RequireCurrentTarget(process, target, cancellation);
            if (onPacket is null)
                result = new(ProcessLoopbackStatus.Ready, null);
            else
            {
                byte[] staging = new byte[MaximumBufferFrames * Format.BlockAlign];
                WaitHandle[] waitHandles = [cancellation.WaitHandle, process.Exited, client.CaptureReady];
                RequireCurrentTarget(process, target, cancellation);
                stage = ProcessLoopbackStatus.StartFailed;
                startAttempted = true;
                client.Start();

                stage = ProcessLoopbackStatus.CaptureFailed;
                CapturePackets(packets, process, target, waitHandles, staging, onPacket, cancellation);
                result = new(ProcessLoopbackStatus.Stopped, null);
            }
        }
        catch (Exception error)
        {
            var status = ClassifyFailure(stage, error, cancellation);
            result = new(status, ReadHResult(error, stage == ProcessLoopbackStatus.ActivationFailed));
        }

        // Stop ainda é tentado após falha de ReleaseBuffer. Sem a devolução confirmada, mantém a posse.
        if (startAttempted)
        {
            try { client!.Stop(); }
            catch (Exception error)
            {
                int? releaseHResult = result.Status == ProcessLoopbackStatus.CleanupFailed ? result.HResult : null;
                result = new(ProcessLoopbackStatus.CleanupFailed, releaseHResult ?? ReadHResult(error));
            }
        }
        if (result.Status == ProcessLoopbackStatus.CleanupFailed)
        {
            WasapiResourceScope.Retain(scope);
            return result;
        }
        scope.Dispose();
        return scope.Released ? result : new(ProcessLoopbackStatus.CleanupFailed, null);
    }

    private static void CapturePackets(IWasapiCapturePackets packets, IProcessLoopbackTargetLease process,
        ProcessLoopbackTarget target, WaitHandle[] waitHandles, byte[] staging, ProcessLoopbackPacketHandler onPacket,
        CancellationToken cancellation)
    {
        while (true)
        {
            WaitHandle.WaitAny(waitHandles);
            while (true)
            {
                RequireCurrentTarget(process, target, cancellation);
                var packet = ReadPacket(packets, process, target, staging, cancellation);
                if (packet is not { } value)
                    break;
                RequireCurrentTarget(process, target, cancellation);

                bool keepCapturing;
                try { keepCapturing = onPacket(value, staging.AsSpan(0, checked((int)value.Frames) * Format.BlockAlign)); }
                catch (Exception error) { throw new CaptureDeliveryException(error); }
                if (!keepCapturing)
                    return;
            }
        }
    }

    private static unsafe ProcessLoopbackPacket? ReadPacket(IWasapiCapturePackets packets,
        IProcessLoopbackTargetLease process, ProcessLoopbackTarget target, byte[] staging, CancellationToken cancellation)
    {
        uint announced = packets.NextPacketSize();
        if (announced == 0)
            return null;
        uint limit = (uint)(staging.Length / Format.BlockAlign);
        if (announced > limit)
            throw new PacketRejectedException();

        RequireCurrentTarget(process, target, cancellation);
        var packet = packets.GetBuffer();
        if (packet.HResult == BufferEmpty)
            return null;
        WasapiCallException.RequireSuccess(packet.HResult, "IAudioCaptureClient.GetBuffer");
        var flags = (TransportPacketFlags)packet.Flags;
        try
        {
            RequireCurrentTarget(process, target, cancellation);
            if (packet.Frames != announced || packet.Frames > limit || packet.Qpc100ns == 0 ||
                packet.Position > ulong.MaxValue - packet.Frames || flags is not (TransportPacketFlags.None or TransportPacketFlags.Silent) ||
                flags == TransportPacketFlags.None && packet.Data == 0)
                throw new PacketRejectedException();

            var destination = staging.AsSpan(0, checked((int)packet.Frames) * Format.BlockAlign);
            if (flags == TransportPacketFlags.Silent)
                destination.Clear();
            else
                new ReadOnlySpan<byte>((void*)packet.Data, destination.Length).CopyTo(destination);
            return new(packet.Frames, flags, packet.Position, packet.Qpc100ns);
        }
        finally
        {
            try { WasapiCallException.RequireSuccess(packets.ReleaseBuffer(packet.Frames), "IAudioCaptureClient.ReleaseBuffer"); }
            catch (Exception error) { throw new PacketReleaseException(error); }
        }
    }

    private static bool IsSelectable(int processId) => processId > 0 && processId != Environment.ProcessId;

    private static void RequireCurrentTarget(IProcessLoopbackTargetLease process, ProcessLoopbackTarget expected, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (process.Identity != expected || process.Exited.WaitOne(0))
            throw new TargetUnavailableException();
    }

    private static int? ReadHResult(Exception error, bool activationFailed = false) => error switch
    {
        WasapiCallException call => call.Result,
        PacketReleaseException { InnerException: { } inner } => ReadHResult(inner),
        COMException com => com.HResult,
        _ when activationFailed && error is not (TargetUnavailableException or OperationCanceledException or
            PlatformNotSupportedException or EntryPointNotFoundException or DllNotFoundException) => error.HResult,
        _ => null
    };

    private static ProcessLoopbackStatus ClassifyFailure(ProcessLoopbackStatus stage, Exception error, CancellationToken cancellation)
        => error switch
        {
            PacketReleaseException => ProcessLoopbackStatus.CleanupFailed,
            TargetUnavailableException => ProcessLoopbackStatus.TargetUnavailable,
            PacketRejectedException => ProcessLoopbackStatus.PacketRejected,
            CaptureDeliveryException => ProcessLoopbackStatus.DeliveryFailed,
            OperationCanceledException when cancellation.IsCancellationRequested => ProcessLoopbackStatus.Cancelled,
            PlatformNotSupportedException or EntryPointNotFoundException or DllNotFoundException
                when stage == ProcessLoopbackStatus.ActivationFailed => ProcessLoopbackStatus.Unsupported,
            _ when stage == ProcessLoopbackStatus.ActivationFailed &&
                error.HResult is unchecked((int)0x80004001) or unchecked((int)0x80004002) or unchecked((int)0x80070032)
                => ProcessLoopbackStatus.Unsupported,
            COMException { HResult: UnsupportedFormat } when stage == ProcessLoopbackStatus.PreparationFailed
                => ProcessLoopbackStatus.FormatRejected,
            _ => stage
        };

    private sealed class OperationGate { public int Active; }
    private sealed class TargetUnavailableException : Exception;
    private sealed class PacketRejectedException : Exception;
    private sealed class PacketReleaseException(Exception cause) : Exception(null, cause);
    private sealed class CaptureDeliveryException(Exception cause) : Exception(null, cause);
}
