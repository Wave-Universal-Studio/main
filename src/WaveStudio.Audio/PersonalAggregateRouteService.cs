using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio;

internal enum PersonalMonitorResult { InvalidRoute, Stopped, AuthorizationLost, TransportFailed, CleanupUncertain }

internal sealed class PersonalAggregateRouteService(ExternalRouteReadinessService readiness)
{
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(350);

    internal Task<PersonalMonitorResult> RunAsync(NativeBusRouteRequest request, PersonalMonitorControls controls,
        bool aggregateConfirmed, CancellationToken stop) => aggregateConfirmed
        ? Task.Run(() => RunCoreAsync(request, controls, stop)) : Task.FromResult(PersonalMonitorResult.InvalidRoute);

    private async Task<PersonalMonitorResult> RunCoreAsync(NativeBusRouteRequest request, PersonalMonitorControls controls,
        CancellationToken stop)
    {
        try
        {
            if (request.Destination != MixBus.Personal || !stop.CanBeCanceled) return PersonalMonitorResult.InvalidRoute;
            stop.ThrowIfCancellationRequested();
            using var preflightStop = CancellationTokenSource.CreateLinkedTokenSource(stop);
            preflightStop.CancelAfter(TimeSpan.FromSeconds(5));
            WasapiEndpointInfo? input = null, output = null;
            var choices = new RouteSelections(RouteMode.Single, request.CableRender, request.CableCapture, Headset: request.Headset);
            var report = await readiness.QueryAsync(choices, request.Generation, preflightStop.Token, info =>
            {
                if (Ids.Equals(info.Endpoint.Id, request.CableCapture)) input = info;
                if (Ids.Equals(info.Endpoint.Id, request.Headset)) output = info;
            }).ConfigureAwait(false);
            if (report.Browser != RouteCheck.Confirmed || input is null || output is null ||
                !PersonalAggregateIdentity.TryCreate(request, report.Inventory, out var identity))
                return PersonalMonitorResult.InvalidRoute;

            var route = new TransportRoute(input, output);
            route.Validate();
            long started = controls.BeginObservation();
            var current = await readiness.QueryInventoryAsync(preflightStop.Token, identityOnly: true).ConfigureAwait(false);
            if (!identity.Matches(current) || !controls.Confirm(started))
                return PersonalMonitorResult.AuthorizationLost;

            controls.Bind(output.Mix!);
            var consent = WasapiAudibleConsent.Confirm(route, headsetConfirmed: true, lowLevelConfirmed: true, stop);
            var session = new WasapiSessionCore(route, nominal: new(new(output.Mix!), consent, personal: controls));
            var observationStop = CancellationTokenSource.CreateLinkedTokenSource(stop);
            Task watch = WatchAsync(identity, controls, session, observationStop.Token);
            try
            {
                var result = await session.RunPersonalAsync(stop).ConfigureAwait(false);
                if (result.ResourcesRetained) return PersonalMonitorResult.CleanupUncertain;
                await session.DisposeAsync().ConfigureAwait(false);
                if (stop.IsCancellationRequested) return PersonalMonitorResult.Stopped;
                return !controls.IsAuthorized || result.Failure == "Personal/AuthorizationLost"
                    ? PersonalMonitorResult.AuthorizationLost : PersonalMonitorResult.TransportFailed;
            }
            finally
            {
                controls.Revoke();
                observationStop.Cancel();
                // Uma consulta de inventário atrasada continua apenas com seus recursos de leitura.
                _ = FinishWatchAsync(watch, observationStop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return PersonalMonitorResult.Stopped; }
        catch (Exception) { return PersonalMonitorResult.TransportFailed; }
        finally { controls.Revoke(); }
    }

    private async Task WatchAsync(PersonalAggregateIdentity identity, PersonalMonitorControls controls,
        WasapiSessionCore session, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(PollInterval, stop).ConfigureAwait(false);
                long started = controls.BeginObservation();
                var inventory = await readiness.QueryInventoryAsync(stop, identityOnly: true).ConfigureAwait(false);
                if (!identity.Matches(inventory) || !controls.Confirm(started)) break;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
        catch (Exception) { }
        if (stop.IsCancellationRequested) return;
        controls.Revoke();
        session.RequestStop();
    }

    private static async Task FinishWatchAsync(Task watch, CancellationTokenSource source)
    {
        using (source) await watch.ConfigureAwait(false);
    }
}

// O consentimento cobre a mistura do cabo dedicado, incluindo todos os pinos da mesma instância.
internal sealed class PersonalAggregateIdentity
{
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;
    private readonly string adapterId;
    private readonly RoutePort headset;
    private readonly RoutePort[] cable;
    private readonly string[] defaults;

    private PersonalAggregateIdentity(string adapterId, RoutePort headset, RoutePort[] cable, string[] defaults) =>
        (this.adapterId, this.headset, this.cable, this.defaults) = (adapterId, headset, cable, defaults);

    internal static bool TryCreate(NativeBusRouteRequest request, RouteInventory inventory,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PersonalAggregateIdentity? identity)
    {
        identity = null;
        if (!inventory.Complete || inventory.WindowsDefaults.Count != 6 || inventory.WindowsDefaults.Any(string.IsNullOrWhiteSpace))
            return false;
        var render = Find(inventory, request.CableRender);
        var capture = Find(inventory, request.CableCapture);
        var headset = Find(inventory, request.Headset);
        if (render is not { Kind: RouteEndpointKind.Single, Device.Direction: EndpointDirection.Playback, Adapter: { IsHealthy: true } } ||
            capture is not { Kind: RouteEndpointKind.Single, Device.Direction: EndpointDirection.Capture, Adapter: { IsHealthy: true } } ||
            headset is not { Kind: RouteEndpointKind.Physical, Device.Direction: EndpointDirection.Playback, Adapter: { IsHealthy: true } } ||
            !Ids.Equals(render.Adapter.Value.InstanceId, capture.Adapter.Value.InstanceId) ||
            Ids.Equals(render.Adapter.Value.InstanceId, headset.Adapter.Value.InstanceId)) return false;
        string adapterId = render.Adapter.Value.InstanceId;
        var selected = new PersonalAggregateIdentity(adapterId, headset, CablePorts(inventory, adapterId),
            inventory.WindowsDefaults.Select(id => id!).ToArray());
        if (!selected.Matches(inventory)) return false;
        identity = selected;
        return true;
    }

    internal bool Matches(RouteInventory inventory)
    {
        if (!inventory.Complete || !defaults.SequenceEqual(inventory.WindowsDefaults, Ids) ||
            !NativeBusRouteReadinessService.SamePort(headset, Find(inventory, headset.Device.Id), compareMixFormat: false))
            return false;
        var active = CablePorts(inventory, adapterId);
        if (active.Length != cable.Length || cable.Length < 2) return false;
        for (int i = 0; i < cable.Length; i++)
        {
            var before = cable[i];
            if (before.Kind != RouteEndpointKind.Single || defaults.Contains(before.Device.Id, Ids) ||
                !Ids.Equals(before.Device.Id, active[i].Device.Id) ||
                !NativeBusRouteReadinessService.SamePort(before, active[i], compareMixFormat: false)) return false;
        }
        return true;
    }

    private static RoutePort[] CablePorts(RouteInventory inventory, string adapterId) =>
        inventory.Endpoints.Where(port => port.Device.State == EndpointState.Active &&
            Ids.Equals(port.Adapter?.InstanceId, adapterId)).OrderBy(port => port.Device.Id, Ids).ToArray();

    private static RoutePort? Find(RouteInventory inventory, string id) =>
        inventory.Endpoints.Where(port => port.Device.State == EndpointState.Active &&
            Ids.Equals(port.Device.Id, id)).Take(2).ToArray() is [var port] ? port : null;
}
