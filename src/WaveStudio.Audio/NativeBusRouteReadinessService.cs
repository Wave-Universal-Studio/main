using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio;

internal enum NativeBusReadinessStatus
{
    InvalidRoute, Compatible, Prepared, Stale, Canceled, Deadline, InterlockDenied,
    ClockUnavailable, PreparationFailed, CleanupUncertain
}

internal sealed record NativeBusRouteRequest(long Generation, string CableRender, string CableCapture, string Headset,
    MixBus Destination = MixBus.Personal);

internal sealed record NativeBusReadiness(long Generation, NativeBusReadinessStatus Status,
    RouteCheck? Compatibility = null, string? FailedStage = null, int? HResult = null);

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
    // A permissão vale somente para esta preparação sem reprodução ou captura.
    internal async Task<NativeBusReadiness> CheckAsync(NativeBusRouteRequest request, Func<long, bool> isCurrent,
        TimeSpan maximumDuration, CancellationToken cancellation, bool allowPreparation = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(isCurrent);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumDuration, TimeSpan.Zero);

        var deadline = new OwnedBusDeliveryDeadline(maximumDuration);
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
            var capture = await ProbeAsync(request.CableCapture, EndpointDirection.Capture).ConfigureAwait(false);
            var render = await ProbeAsync(request.Headset, EndpointDirection.Playback).ConfigureAwait(false);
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
            if (prepared.Canceled)
                return Result(NativeBusReadinessStatus.Canceled, RouteCheck.Confirmed);
            if (prepared.Failure is { } failure)
                return Failure(failure, RouteCheck.Confirmed);
            CheckBoundary();
            return Result(NativeBusReadinessStatus.Prepared, RouteCheck.Confirmed);

            async Task<WasapiEndpointInfo> ProbeAsync(string id, EndpointDirection direction)
            {
                CheckBoundary();
                var port = report.Inventory.Endpoints.Single(p => Ids.Equals(p.Device.Id, id));
                var endpoint = new TransportEndpoint(port.Device.Id, direction, request.Generation);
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
            return Failure(error);
        }

        void CheckBoundary()
        {
            cancellation.ThrowIfCancellationRequested();
            if (deadline.HasExpired()) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Deadline);
            if (!isCurrent(request.Generation)) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Stale);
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

    private static bool ValidId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 2048;
}
