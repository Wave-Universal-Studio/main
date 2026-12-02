using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace WaveStudio.Audio.Engine;

internal sealed partial class NativeWasapiPreparationDevice
{
    // Consulta de controle, sem IAudioClient, buffers de áudio ou alteração de preferências.
    internal static List<ActiveEndpointSession> ReadActiveRenderSessions(string[] cableRenders, CancellationToken token,
        bool onlyCable = false) => ReadActiveEndpointSessions(0, cableRenders, token, onlyCable);

    internal static List<ActiveEndpointSession> ReadActiveCaptureSessions(string exactCapture, CancellationToken token) =>
        ReadActiveEndpointSessions(1, [exactCapture], token, onlySelected: false);

    private static List<ActiveEndpointSession> ReadActiveEndpointSessions(int direction, string[] requiredIds, CancellationToken token,
        bool onlySelected)
    {
        token.ThrowIfCancellationRequested();
        int result = CoInitializeEx(0, 0);
        if (result is not (0 or 1)) throw new WasapiCallException("CoInitializeEx", result);
        try
        {
            var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            var iid = typeof(IPreparationEnumerator).GUID;
            int hr = CoCreateInstance(in clsid, 0, 1, in iid, out nint pointer);
            using var enumerator = NativeReference<IPreparationEnumerator>.Adopt(hr, pointer, "CoCreateInstance");
            var sessions = new List<ActiveEndpointSession>();
            if (onlySelected)
            {
                foreach (string id in requiredIds)
                {
                    token.ThrowIfCancellationRequested();
                    hr = enumerator.Value.GetDevice(id, out pointer);
                    using var endpoint = NativeReference<IPreparationDevice>.Adopt(hr, pointer, "IMMDeviceEnumerator.GetDevice");
                    WasapiCallException.RequireSuccess(endpoint.Value.GetState(out uint state), "IMMDevice.GetState");
                    WasapiCallException.RequireSuccess(((IPreparationEndpoint)endpoint.Value).GetDataFlow(out int flow), "IMMEndpoint.GetDataFlow");
                    if (state != 1 || flow != direction || ReadEndpointId(endpoint.Value) != id)
                        throw new InvalidOperationException("Pino de reprodução do cabo indisponível.");
                    ReadSessions(endpoint.Value, id, sessions, token);
                }
                return sessions;
            }
            hr = enumerator.Value.EnumAudioEndpoints(direction, 1, out pointer); // DEVICE_STATE_ACTIVE.
            using var endpoints = NativeReference<IRenderEndpointCollection>.Adopt(hr, pointer, "IMMDeviceEnumerator.EnumAudioEndpoints");
            WasapiCallException.RequireSuccess(endpoints.Value.GetCount(out uint count), "IMMDeviceCollection.GetCount");

            var remaining = new HashSet<string>(requiredIds, StringComparer.Ordinal);
            for (uint index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                hr = endpoints.Value.Item(index, out pointer);
                using var endpoint = NativeReference<IPreparationDevice>.Adopt(hr, pointer, "IMMDeviceCollection.Item");
                string id = ReadEndpointId(endpoint.Value);
                remaining.Remove(id);
                ReadSessions(endpoint.Value, id, sessions, token);
            }
            if (remaining.Count != 0) throw new InvalidOperationException("Pino de áudio do cabo indisponível.");
            return sessions;
        }
        finally { CoUninitialize(); }
    }

    private static string ReadEndpointId(IPreparationDevice endpoint)
    {
        nint pointer = 0;
        try
        {
            WasapiCallException.RequireSuccess(endpoint.GetId(out pointer), "IMMDevice.GetId");
            return Marshal.PtrToStringUni(pointer) ?? throw new InvalidOperationException("Endpoint sem identificação.");
        }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }

    private static void ReadSessions(IPreparationDevice endpoint, string id, List<ActiveEndpointSession> result,
        CancellationToken token)
    {
        var iid = typeof(IRenderSessionManager).GUID;
        int hr = endpoint.Activate(in iid, 1, 0, out nint pointer);
        using var manager = NativeReference<IRenderSessionManager>.Adopt(hr, pointer, "IMMDevice.Activate/IAudioSessionManager2");
        hr = manager.Value.GetSessionEnumerator(out pointer);
        using var sessions = NativeReference<IRenderSessionEnumerator>.Adopt(hr, pointer, "IAudioSessionManager2.GetSessionEnumerator");
        WasapiCallException.RequireSuccess(sessions.Value.GetCount(out int count), "IAudioSessionEnumerator.GetCount");
        for (int index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            hr = sessions.Value.GetSession(index, out pointer);
            using var session = NativeReference<IRenderSessionControl>.Adopt(hr, pointer, "IAudioSessionEnumerator.GetSession");
            WasapiCallException.RequireSuccess(session.Value.GetState(out int state), "IAudioSessionControl.GetState");
            if (state is 0 or 2) continue; // AudioSessionStateInactive e AudioSessionStateExpired.
            if (state != 1) throw new InvalidOperationException("Estado de sessão de áudio desconhecido.");
            hr = session.Value.IsSystemSoundsSession();
            if (hr is not (0 or 1)) throw new WasapiCallException("IAudioSessionControl2.IsSystemSoundsSession", hr);
            bool systemSounds = hr == 0;
            uint? owner = null;
            if (!systemSounds)
            {
                hr = session.Value.GetProcessId(out uint pid);
                if (hr == 0 && pid != 0) owner = pid;
                // AUDCLNT_S_NO_SINGLE_PROCESS devolve apenas o primeiro PID, que não prova exclusividade.
                else if (hr != 0 && hr != 0x0889000D) throw new WasapiCallException("IAudioSessionControl2.GetProcessId", hr);
            }
            result.Add(new(id, owner, systemSounds));
        }
    }
}

// Interfaces IMMDeviceCollection, IAudioSessionManager2, IAudioSessionEnumerator e IAudioSessionControl2 do SDK.
[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal partial interface IRenderEndpointCollection
{
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int Item(uint index, out nint endpoint);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
internal partial interface IRenderSessionManager
{
    [PreserveSig] int GetAudioSessionControl(nint sessionGuid, uint flags, out nint session);
    [PreserveSig] int GetSimpleAudioVolume(nint sessionGuid, uint flags, out nint volume);
    [PreserveSig] int GetSessionEnumerator(out nint enumerator);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
internal partial interface IRenderSessionEnumerator
{
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int GetSession(int index, out nint session);
}

[GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper)]
[Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
internal partial interface IRenderSessionControl
{
    [PreserveSig] int GetState(out int state);
    [PreserveSig] int GetDisplayName(out nint name);
    [PreserveSig] int SetDisplayName(nint name, in Guid context);
    [PreserveSig] int GetIconPath(out nint path);
    [PreserveSig] int SetIconPath(nint path, in Guid context);
    [PreserveSig] int GetGroupingParam(out Guid grouping);
    [PreserveSig] int SetGroupingParam(in Guid grouping, in Guid context);
    [PreserveSig] int RegisterAudioSessionNotification(nint events);
    [PreserveSig] int UnregisterAudioSessionNotification(nint events);
    [PreserveSig] int GetSessionIdentifier(out nint id);
    [PreserveSig] int GetSessionInstanceIdentifier(out nint id);
    [PreserveSig] int GetProcessId(out uint pid);
    [PreserveSig] int IsSystemSoundsSession();
}
