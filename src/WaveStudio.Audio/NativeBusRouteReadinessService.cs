using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio;

internal enum NativeBusReadinessStatus
{
    InvalidRoute, Compatible, Prepared, Stale, Canceled, Deadline, InterlockDenied,
    ClockUnavailable, PreparationFailed, CleanupUncertain, DeadlinePending, CancellationPending
}

internal sealed record NativeBusRouteRequest(long Generation, string CableRender, string CableCapture, string Headset,
    MixBus Destination = MixBus.Personal);

internal sealed record NativeBusReadiness(long Generation, NativeBusReadinessStatus Status,
    RouteCheck? Compatibility = null, string? FailedStage = null, int? HResult = null,
    Task<NativeBusReadiness>? Completion = null);

// Avalia o cabo simples em direção ao Personal. Seu PCM continua agregado e a operação nunca inicia streams.
internal sealed class NativeBusRouteReadinessService(
    ExternalRouteReadinessService compatibility,
    Func<TransportEndpoint, CancellationToken, Task<WasapiEndpointInfo>> probe,
    TransportActivityGuard guard,
    Func<TransportEndpoint, IWasapiPreparationDevice> open)
{
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;

    internal NativeBusRouteReadinessService() : this(new(), WasapiEndpointProbe.QueryAsync, TransportActivityGuard.Shared,
        NativeWasapiPreparationDevice.OpenNonPersistent) { }

    // O chamador fornece uma geração do motor e uma verificação de seleção segura para a MTA.
    // A consulta de capacidade pode ativar um cliente para ler formato. A permissão cobre inicializar
    // e obter os serviços WASAPI em repouso. Enquanto Completion estiver pendente, a liberação é incerta.
    internal async Task<NativeBusReadiness> CheckAsync(NativeBusRouteRequest request, Func<long, bool> isCurrent,
        TimeSpan maximumDuration, CancellationToken cancellation, bool allowPreparation = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(isCurrent);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumDuration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumDuration, TimeSpan.FromMilliseconds(uint.MaxValue - 1));
        if (cancellation.IsCancellationRequested)
            return new(request.Generation, NativeBusReadinessStatus.Canceled);

        var deadline = new OwnedBusDeliveryDeadline(maximumDuration);
        var operation = Task.Run(() => CheckCoreAsync(request, isCurrent, deadline, cancellation, allowPreparation));
        try
        {
            var remaining = deadline.Remaining;
            return await operation.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, cancellation).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            deadline.MarkExpired();
            return await ObservePendingAsync(NativeBusReadinessStatus.DeadlinePending).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return await ObservePendingAsync(NativeBusReadinessStatus.CancellationPending).ConfigureAwait(false);
        }

        async Task<NativeBusReadiness> ObservePendingAsync(NativeBusReadinessStatus status) =>
            operation.IsCompleted ? await operation.ConfigureAwait(false) : new(request.Generation, status, Completion: operation);
    }

    private async Task<NativeBusReadiness> CheckCoreAsync(NativeBusRouteRequest request, Func<long, bool> isCurrent,
        OwnedBusDeliveryDeadline deadline, CancellationToken cancellation, bool allowPreparation)
    {
        try
        {
            if (request.Generation <= 0 || request.Destination != MixBus.Personal ||
                !ValidId(request.CableRender) || !ValidId(request.CableCapture) || !ValidId(request.Headset) ||
                Ids.Equals(request.CableRender, request.CableCapture) || Ids.Equals(request.CableRender, request.Headset) ||
                Ids.Equals(request.CableCapture, request.Headset))
                return Result(NativeBusReadinessStatus.InvalidRoute);

            CheckBoundary();
            var selections = new RouteSelections(RouteMode.Single, request.CableRender, request.CableCapture, Headset: request.Headset);
            var report = await compatibility.QueryAsync(selections, request.Generation, cancellation).ConfigureAwait(false);
            CheckBoundary();
            if (report.Browser != RouteCheck.Confirmed)
                return Result(NativeBusReadinessStatus.InvalidRoute, report.Browser);
            if (!allowPreparation)
                return Result(NativeBusReadinessStatus.Compatible, RouteCheck.Confirmed);

            // Reconsulta os formatos completos no limite com o coordenador, usando os IDs canônicos já validados.
            var selected = new[] { request.CableRender, request.CableCapture, request.Headset }
                .Select(id => FindUniquePort(report.Inventory, id)!).ToArray();
            var defaults = report.Inventory.WindowsDefaults.ToArray();
            var capture = await ProbeAsync(selected[1]).ConfigureAwait(false);
            var render = await ProbeAsync(selected[2]).ConfigureAwait(false);
            new TransportRoute(capture, render).Validate();
            var input = capture.Mix!.FloatFormat;
            var output = render.Mix!.FloatFormat;
            var channels = input.Channels == output.Channels ? ChannelPolicy.Preserve :
                input.Channels == 1 ? ChannelPolicy.DuplicateMono : ChannelPolicy.AverageStereo;
            var source = new MixSource(capture.Endpoint, input, MixSourceKind.Auxiliary, MixOrigin.Aggregated, channels, Personal: new(0f));

            var prepared = await OwnedWasapiBusSession.PrepareAsync(request.Generation, output, [new(source, capture.Mix)],
                [new(render.Endpoint, MixBus.Personal, render.Mix)], guard, cancellation, open, CheckBoundary).ConfigureAwait(false);
            if (prepared.ResourcesRetained)
                return Result(NativeBusReadinessStatus.CleanupUncertain, RouteCheck.Confirmed, prepared.Failure);
            CheckBoundary();
            if (prepared.Canceled)
                return Result(NativeBusReadinessStatus.Canceled, RouteCheck.Confirmed);
            if (prepared.Failure is { } failure)
                return Failure(failure, RouteCheck.Confirmed);

            WasapiPcm? finalCaptureFormat = null, finalRenderFormat = null;
            var fresh = await compatibility.QueryAsync(selections, request.Generation, cancellation, info =>
            {
                if (info.Endpoint == capture.Endpoint) finalCaptureFormat = info.Mix;
                if (info.Endpoint == render.Endpoint) finalRenderFormat = info.Mix;
            }).ConfigureAwait(false);
            CheckBoundary();
            if (fresh.Browser != RouteCheck.Confirmed)
                return Result(NativeBusReadinessStatus.Stale, fresh.Browser);
            if (finalCaptureFormat != capture.Mix || finalRenderFormat != render.Mix ||
                !MatchesInventory(fresh.Inventory, compareMixFormat: true))
                return Result(NativeBusReadinessStatus.Stale, RouteCheck.Changed);

            // A última leitura não sonda formatos e só representa a topologia observada naquele instante.
            var finalInventory = await compatibility.QueryInventoryAsync(cancellation, identityOnly: true).ConfigureAwait(false);
            CheckBoundary();
            if (!MatchesInventory(finalInventory, compareMixFormat: false))
                return Result(NativeBusReadinessStatus.Stale, RouteCheck.Changed);
            using var verified = guard.TryAcquireOwnedBusVerification(request.Generation);
            CheckBoundary();
            return Result(verified is null ? NativeBusReadinessStatus.InterlockDenied : NativeBusReadinessStatus.Prepared,
                RouteCheck.Confirmed);

            bool MatchesInventory(RouteInventory inventory, bool compareMixFormat) =>
                inventory.Complete && defaults.SequenceEqual(inventory.WindowsDefaults, Ids) &&
                selected.All(port => SamePort(port, FindUniquePort(inventory, port.Device.Id), compareMixFormat));

            async Task<WasapiEndpointInfo> ProbeAsync(RoutePort port)
            {
                CheckBoundary();
                var endpoint = new TransportEndpoint(port.Device.Id, port.Device.Direction, request.Generation);
                var info = await probe(endpoint, cancellation).ConfigureAwait(false);
                CheckBoundary();
                if (info.Endpoint != endpoint || info.State != EndpointState.Active)
                    throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Stale);
                if (info is not { Evidence: FormatEvidence.ExactCapability, StreamInitialized: false, Error: null,
                    Mix: not null, DefaultPeriod100ns: > 0, MinimumExclusivePeriod100ns: > 0 })
                    throw new NotSupportedException("Capacidade exata da rota WASAPI não confirmada.");
                return info;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return Result(NativeBusReadinessStatus.Canceled);
        }
        catch (Exception error) when (error is OwnedBusPreparationException or NotSupportedException ||
            AudioError.IsDeviceAccessError(error))
        {
            if (cancellation.IsCancellationRequested) return Result(NativeBusReadinessStatus.Canceled);
            return deadline.HasExpired() ? Result(NativeBusReadinessStatus.Deadline) : Failure(error);
        }

        void CheckBoundary()
        {
            CheckCancellationAndDeadline();
            bool current = isCurrent(request.Generation);
            CheckCancellationAndDeadline();
            if (!current) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Stale);
        }

        void CheckCancellationAndDeadline()
        {
            cancellation.ThrowIfCancellationRequested();
            if (deadline.HasExpired()) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Deadline);
        }

        NativeBusReadiness Result(NativeBusReadinessStatus status, RouteCheck? check = null, Exception? error = null) =>
            new(request.Generation, status, check, (error as WasapiCallException)?.Stage,
                (error as WasapiCallException)?.Result ?? (error as System.Runtime.InteropServices.COMException)?.HResult);

        NativeBusReadiness Failure(Exception error, RouteCheck? check = null) => Result(error switch
        {
            OwnedBusPreparationException { Reason: OwnedBusPreparationFailure.Stale } => NativeBusReadinessStatus.Stale,
            OwnedBusPreparationException { Reason: OwnedBusPreparationFailure.Deadline } => NativeBusReadinessStatus.Deadline,
            OwnedBusPreparationException { Reason: OwnedBusPreparationFailure.InterlockDenied } => NativeBusReadinessStatus.InterlockDenied,
            OwnedBusPreparationException { Reason: OwnedBusPreparationFailure.ClockUnavailable } => NativeBusReadinessStatus.ClockUnavailable,
            WasapiCallException { Stage: "IAudioClient.GetService(IAudioClock)" } => NativeBusReadinessStatus.ClockUnavailable,
            _ => NativeBusReadinessStatus.PreparationFailed
        }, check, error);
    }

    private static RoutePort? FindUniquePort(RouteInventory inventory, string id) =>
        inventory.Endpoints.Where(port => Ids.Equals(port.Device.Id, id)).Take(2).ToArray() is [var port] ? port : null;

    internal static bool SamePort(RoutePort before, RoutePort? after, bool compareMixFormat) =>
        after is not null && before.Kind == after.Kind && before.Device.Direction == after.Device.Direction &&
        before.Device.State == after.Device.State && (!compareMixFormat || before.Device.MixFormat == after.Device.MixFormat) &&
        before.Adapter is { } previousAdapter && after.Adapter is { IsHealthy: true } currentAdapter &&
        Ids.Equals(previousAdapter.InstanceId, currentAdapter.InstanceId) &&
        Ids.Equals(previousAdapter.Service, currentAdapter.Service) && Ids.Equals(before.Connection, after.Connection);

    private static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 2048;
}
