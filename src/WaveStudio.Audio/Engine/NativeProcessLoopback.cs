using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace WaveStudio.Audio.Engine;

internal sealed class NativeProcessLoopbackTarget : WaitHandle, IProcessLoopbackTargetLease
{
    private const uint Synchronize = 0x00100000;
    private const uint QueryLimitedInformation = 0x1000;

    private NativeProcessLoopbackTarget(SafeWaitHandle handle, ProcessLoopbackTarget identity)
    {
        SafeWaitHandle = handle;
        Identity = identity;
    }

    public ProcessLoopbackTarget Identity { get; }
    public WaitHandle Exited => this;

    public static NativeProcessLoopbackTarget? Open(int processId)
    {
        var handle = OpenProcess(Synchronize | QueryLimitedInformation, false, checked((uint)processId));
        try
        {
            if (handle.IsInvalid || !GetProcessTimes(handle, out long creationTime, out _, out _, out _) || creationTime <= 0)
                return null;
            var process = new NativeProcessLoopbackTarget(handle, new(processId, DateTime.FromFileTimeUtc(creationTime).Ticks));
            handle = null;
            return process;
        }
        finally { handle?.Dispose(); }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeWaitHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeWaitHandle process, out long creationTime, out long exitTime, out long kernelTime, out long userTime);
}

internal sealed class NativeProcessLoopbackClient(AudioClient client) : IProcessLoopbackClient
{
    private EventWaitHandle? ready;

    public WaitHandle CaptureReady => ready ?? throw new InvalidOperationException("Evento de captura WASAPI indisponível.");

    public static NativeProcessLoopbackClient Activate(ProcessLoopbackTarget target)
    {
        // Este é o limite à API da NAudio. Em builds elegíveis o resultado da ativação decide a disponibilidade.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            throw new PlatformNotSupportedException();

        // A chamada não oferece cancelamento nativo. A MTA aguarda a conclusão para liberar eventual cliente atrasado.
        return new(AudioClient.ActivateProcessLoopbackAsync(checked((uint)target.ProcessId), ProcessLoopbackMode.IncludeTargetProcessTree)
            .GetAwaiter().GetResult());
    }

    public void Prepare()
    {
        // Formato PCM explícito do exemplo ApplicationLoopback da Microsoft. A NAudio 3.1 orienta
        // usar Loopback e EventCallback no dispositivo virtual, sem solicitar conversores do endpoint.
        var format = new WaveFormat(WasapiProcessLoopback.SampleRate, WasapiProcessLoopback.ContainerBits, WasapiProcessLoopback.Channels);
        client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback,
            0, 0, format, Guid.Empty);
        ready = new EventWaitHandle(false, EventResetMode.AutoReset);
        client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
        // GetBufferSize pode ser inválido antes do primeiro evento de captura (crbug.com/411452039).
    }

    public IWasapiCapturePackets OpenPackets() => new NativeProcessLoopbackPackets(client.AudioCaptureClient);
    public void Start() => client.Start();
    public void Stop() => client.Stop();

    public void Dispose()
    {
        client.Dispose();
        ready?.Dispose();
    }

    private sealed class NativeProcessLoopbackPackets(AudioCaptureClient packets) : IWasapiCapturePackets, IWasapiNativePacketService
    {

        public uint NextPacketSize() => checked((uint)packets.GetNextPacketSize());

        public WasapiCaptureBuffer GetBuffer()
        {
            nint data = packets.GetBuffer(out int frames, out var flags, out long position, out long qpc);
            // A NAudio trata os códigos positivos como sucesso. Buffer vazio é indicado por zero frames.
            return new(frames == 0 ? WasapiProcessLoopback.BufferEmpty : 0, data, unchecked((uint)frames), (uint)flags, unchecked((ulong)position), unchecked((ulong)qpc));
        }

        public int ReleaseBuffer(uint framesRead)
        {
            packets.ReleaseBuffer(unchecked((int)framesRead));
            return 0;
        }

        // AudioClient possui e libera o AudioCaptureClient.
        public void Dispose() { }
    }
}
