using System.ComponentModel;
using NAudio.CoreAudioApi;

namespace WaveStudio.Audio.Engine;

internal readonly record struct SingleCablePin(string Id, EndpointDirection Direction, bool NamedCandidate, PnpAudioAdapter Adapter);
internal enum BrowserRenderStatus { Confirmed, BrowserAbsent, BrowserOutsideSelectedPin, ConcurrentCableProducer, Unavailable }
internal readonly record struct ActiveEndpointSession(string EndpointId, uint? Pid, bool SystemSounds = false);

// As duas entradas de reprodução descritas no manual podem alimentar o mesmo driver.
internal sealed record NativeCableIsolation(string[] RenderIds, string[] EndpointIds)
{
    public static NativeCableIsolation Verify(SingleCableTopology topology)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var active = enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active);
        var pins = new List<SingleCablePin>();
        for (int i = 0; i < active.Count; i++)
        {
            using var device = active[i];
            var label = device.Properties[PropertyKeys.PKEY_DeviceInterface_FriendlyName].Value as string;
            var direction = device.DataFlow == DataFlow.Render ? EndpointDirection.Playback : EndpointDirection.Capture;
            pins.Add(new(device.ID, direction, StringComparer.OrdinalIgnoreCase.Equals(label, NativeExternalRoute.SingleCableAdapter),
                NativeSingleCableIdentity.Read(enumerator, device)));
        }
        var isolation = IdentifyPins(topology.Cable.Render.AdapterId, topology.Cable.Render.Endpoint.Id,
            topology.Cable.Capture.Endpoint.Id, pins);
        foreach (DataFlow direction in new[] { DataFlow.Render, DataFlow.Capture })
        foreach (Role role in new[] { Role.Console, Role.Multimedia, Role.Communications })
        {
            if (!enumerator.TryGetDefaultAudioEndpoint(direction, role, out var endpoint))
                throw new InvalidOperationException("Padrão do Windows indisponível para verificação.");
            using (endpoint)
                if (isolation.EndpointIds.Contains(endpoint.ID, StringComparer.OrdinalIgnoreCase)) throw new InvalidOperationException("Um pino do cabo é padrão no Windows.");
        }
        return isolation;
    }

    internal static NativeCableIsolation IdentifyPins(string instance, string selectedRender, string selectedCapture,
        IEnumerable<SingleCablePin> pins)
    {
        var ids = StringComparer.OrdinalIgnoreCase;
        var render = new HashSet<string>(ids);
        var all = new HashSet<string>(ids);
        bool captureFound = false;
        foreach (var pin in pins)
        {
            bool sameInstance = ids.Equals(pin.Adapter.InstanceId, instance);
            if (!sameInstance && !pin.NamedCandidate && !pin.Adapter.HasCableMarker)
                continue;

            pin.Adapter.RequireRole(expectsCable: true);
            if (!sameInstance || !all.Add(pin.Id))
                throw new InvalidOperationException("Instâncias ou pinos do cabo ambíguos.");

            if (pin.Direction == EndpointDirection.Playback)
                render.Add(pin.Id);
            else if (pin.Direction == EndpointDirection.Capture && ids.Equals(pin.Id, selectedCapture))
                captureFound = true;
            else
                throw new InvalidOperationException("Pino de captura do cabo divergente da seleção.");
        }

        if (!render.Contains(selectedRender) || !captureFound)
            throw new InvalidOperationException("Pinos ativos do adaptador não confirmados.");
        return new(render.Order(ids).ToArray(), all.Order(ids).ToArray());
    }

    public bool HasNoForeignProducer(int? allowedPid = null, string? ownRenderId = null, CancellationToken token = default)
    {
        var sessions = NativeWasapiPreparationDevice.ReadActiveRenderSessions(RenderIds, token, onlyCable: true);
        return OnlyExpectedProducer(sessions, (uint?)allowedPid, ownRenderId);
    }

    internal static bool OnlyExpectedProducer(IEnumerable<ActiveEndpointSession> sessions, uint? allowedPid, string? ownRenderId) =>
        sessions.All(session => allowedPid.HasValue && session.Pid == allowedPid && !session.SystemSounds &&
            StringComparer.Ordinal.Equals(session.EndpointId, ownRenderId));

    public BrowserRenderStatus ObserveBrowserRender(string selectedRender, uint rootPid, long startedUtcTicks, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var belongsToBrowser = NativeBrowserProcessTree.Read(rootPid, startedUtcTicks);
            if (belongsToBrowser(rootPid) != true) return BrowserRenderStatus.Unavailable;
            var sessions = NativeWasapiPreparationDevice.ReadActiveRenderSessions(RenderIds, token);
            return EvaluateBrowserRender(selectedRender, belongsToBrowser, sessions);
        }
        catch (Exception error) when (AudioError.IsDeviceAccessError(error) || error is Win32Exception or WasapiCallException)
        {
            return BrowserRenderStatus.Unavailable;
        }
    }

    internal BrowserRenderStatus EvaluateBrowserRender(string selectedRender, Func<uint, bool?> belongsToBrowser,
        IEnumerable<ActiveEndpointSession> sessions)
    {
        if (!RenderIds.Contains(selectedRender, StringComparer.Ordinal)) return BrowserRenderStatus.Unavailable;
        bool found = false;
        foreach (var session in sessions)
        {
            bool onSelected = StringComparer.Ordinal.Equals(session.EndpointId, selectedRender);
            bool onCable = RenderIds.Contains(session.EndpointId, StringComparer.Ordinal);
            bool? own = session.SystemSounds ? false : session.Pid is uint pid ? belongsToBrowser(pid) : null;
            if (own == true && !onSelected) return BrowserRenderStatus.BrowserOutsideSelectedPin;
            if (own != true && onCable) return BrowserRenderStatus.ConcurrentCableProducer;
            if (own is null) return BrowserRenderStatus.Unavailable;
            found |= own.Value;
        }
        return found ? BrowserRenderStatus.Confirmed : BrowserRenderStatus.BrowserAbsent;
    }

    internal bool HasIsolatedMicrophoneRoute(string selectedRender, string selectedCapture, string microphone, uint obsPid,
        int? runnerPid, CancellationToken token)
    {
        var render = NativeWasapiPreparationDevice.ReadActiveRenderSessions(RenderIds, token);
        return OnlyExpectedMicrophoneRender(render, obsPid, runnerPid, selectedRender) &&
            OnlyExpectedObsCapture(NativeWasapiPreparationDevice.ReadActiveCaptureSessions(selectedCapture, token),
                obsPid, selectedCapture, microphone, (uint?)runnerPid);
    }

    internal static bool IsQuietCaptureUnoccupied(IEnumerable<ActiveEndpointSession> sessions, uint obsPid,
        string selectedCapture, string microphone) =>
        sessions.All(session => !StringComparer.Ordinal.Equals(session.EndpointId, selectedCapture) &&
            !StringComparer.Ordinal.Equals(session.EndpointId, microphone) &&
            (session.SystemSounds || session.Pid is uint pid && pid != obsPid));

    internal bool OnlyExpectedMicrophoneRender(IEnumerable<ActiveEndpointSession> sessions, uint obsPid, int? runnerPid,
        string selectedRender) =>
        sessions.All(session => RenderIds.Contains(session.EndpointId, StringComparer.Ordinal)
            ? session.Pid is uint pid && pid == (uint?)runnerPid && !session.SystemSounds &&
                StringComparer.Ordinal.Equals(session.EndpointId, selectedRender)
            : session.SystemSounds || session.Pid is uint owner && owner != obsPid && owner != (uint?)runnerPid);

    internal static bool OnlyExpectedObsCapture(IEnumerable<ActiveEndpointSession> sessions, uint obsPid, string selectedCapture,
        string microphone, uint? runnerPid)
    {
        bool found = false;
        foreach (var session in sessions)
        {
            bool selected = StringComparer.Ordinal.Equals(session.EndpointId, selectedCapture);
            bool onMicrophone = StringComparer.Ordinal.Equals(session.EndpointId, microphone);
            if (selected)
            {
                if (found || session.Pid != obsPid || session.SystemSounds) return false;
                found = true;
            }
            else if (!session.SystemSounds && (session.Pid is null || session.Pid == obsPid))
                return false;
            else if (onMicrophone && (session.SystemSounds || session.Pid != runnerPid))
                return false;
            else if (!onMicrophone && session.Pid is uint producer && producer == runnerPid)
                return false;
        }
        return found;
    }
}
