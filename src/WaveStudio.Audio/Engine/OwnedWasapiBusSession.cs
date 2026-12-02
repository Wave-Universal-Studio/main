using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio.Engine;

internal readonly record struct WasapiBusCaptureRoute(MixSource Source, WasapiPcm NativeFormat);
internal readonly record struct WasapiBusRenderRoute(TransportEndpoint Endpoint, MixBus Bus, WasapiPcm NativeFormat, LivePlaybackEffects? Effects = null);

internal sealed record OwnedWasapiBusResult(long Generation, int OwnerThreadId, long BlocksProcessed,
    bool DurationReached, bool Canceled, bool ResourcesRetained, Exception? Failure,
    IReadOnlyList<Exception> CleanupFailures, OwnedBusClockFailure ClockFailure, NativeClockReason NativeClockFailure);

internal enum OwnedBusPreparationFailure { Stale, Deadline, InterlockDenied, ClockUnavailable, AuthorizationDenied }
internal sealed class OwnedBusPreparationException(OwnedBusPreparationFailure reason) : InvalidOperationException(reason.ToString())
{
    public OwnedBusPreparationFailure Reason { get; } = reason;
}

// O prazo ativo pertence à MTA. Na preparação, o serviço e a MTA observam a mesma expiração.
internal sealed class OwnedBusDeliveryDeadline(TimeSpan duration, TimeProvider timeProvider, Func<bool>? isAuthorized = null)
{
    public OwnedBusDeliveryDeadline(TimeSpan duration) : this(duration, TimeProvider.System) { }

    private readonly long started = timeProvider.GetTimestamp();
    public TimeSpan Remaining => duration - timeProvider.GetElapsedTime(started);
    private int reached;
    public bool Reached => Volatile.Read(ref reached) != 0;

    internal void MarkExpired() => Volatile.Write(ref reached, 1);

    public bool HasExpired()
    {
        if (Remaining <= TimeSpan.Zero) MarkExpired();
        return Reached;
    }

    internal bool CanDeliver(CancellationToken cancellation)
    {
        if (cancellation.IsCancellationRequested || HasExpired()) return false;
        if (isAuthorized is null) return true;
        return isAuthorized() && !cancellation.IsCancellationRequested && !HasExpired();
    }
}

// Entrada explícita para uma geração. A MTA conserva todos os recursos WASAPI desde a preparação até a parada.
internal static class OwnedWasapiBusSession
{
    private const uint MaximumBufferFrames = 4096;
    private static readonly TimeSpan BlockInterval = TimeSpan.FromMilliseconds(BusMixSession.BlockMilliseconds);

    // O chamador vincula a autorização à geração. A MTA reconfere antes da entrega de cada pacote.
    // A função deve ler o estado vigente sem bloquear ou consultar a UI.
    internal static Task<OwnedWasapiBusResult> RunAsync(long generation, PcmFloatFormat format,
        ReadOnlySpan<WasapiBusCaptureRoute> captures, ReadOnlySpan<WasapiBusRenderRoute> renders,
        TimeSpan maximumDuration, TimeSpan maximumStartup, Func<long, bool> isAuthorized,
        TransportActivityGuard guard, CancellationToken cancellation,
        Func<TransportEndpoint, IWasapiPreparationDevice> open, Func<long>? readReferenceTime = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumDuration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumStartup, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(isAuthorized);
        var start = new StartAuthorization(generation, maximumDuration, maximumStartup,
            isAuthorized, timeProvider ?? TimeProvider.System);
        return ExecuteAsync(generation, format, captures, renders, guard, cancellation, open, readReferenceTime,
            checkPreparationBoundary: null, start);
    }

    internal static Task<OwnedWasapiBusResult> PrepareAsync(long generation, PcmFloatFormat format,
        ReadOnlySpan<WasapiBusCaptureRoute> captures, ReadOnlySpan<WasapiBusRenderRoute> renders,
        TransportActivityGuard guard, CancellationToken cancellation, Func<TransportEndpoint, IWasapiPreparationDevice> open,
        Action checkPreparationBoundary)
    {
        ArgumentNullException.ThrowIfNull(checkPreparationBoundary);
        return ExecuteAsync(generation, format, captures, renders, guard, cancellation, open, null,
            checkPreparationBoundary, start: null);
    }

    private static Task<OwnedWasapiBusResult> ExecuteAsync(long generation, PcmFloatFormat format,
        ReadOnlySpan<WasapiBusCaptureRoute> captures, ReadOnlySpan<WasapiBusRenderRoute> renders,
        TransportActivityGuard guard, CancellationToken cancellation,
        Func<TransportEndpoint, IWasapiPreparationDevice> open, Func<long>? readReferenceTime,
        Action? checkPreparationBoundary, StartAuthorization? start)
    {
        ValidateRoutes(generation, format, captures, renders);
        if (start is null)
        {
            foreach (var render in renders)
                if (render.Effects is not null) throw new ArgumentException("O preparo sem áudio não recebe efeitos.", nameof(renders));
        }
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(open);

        var captureRoutes = captures.ToArray();
        var renderRoutes = renders.ToArray();
        var completion = new TaskCompletionSource<OwnedWasapiBusResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                var result = Run(generation, format, captureRoutes, renderRoutes, guard, cancellation,
                    open, readReferenceTime, checkPreparationBoundary, start, out bool nativeResourcesRetained);
                completion.SetResult(result);
                // A quarentena conserva a MTA e os objetos nativos. Não há nova tentativa implícita de Stop ou de ReleaseBuffer.
                if (nativeResourcesRetained) Thread.Sleep(Timeout.Infinite);
            }
            catch (Exception error) { completion.TrySetException(error); }
        }) { IsBackground = true, Name = "WaveStudio WASAPI bus owner" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
        return completion.Task;
    }

    private static OwnedWasapiBusResult Run(long generation, PcmFloatFormat format, WasapiBusCaptureRoute[] captureRoutes,
        WasapiBusRenderRoute[] renderRoutes, TransportActivityGuard guard, CancellationToken cancellation,
        Func<TransportEndpoint, IWasapiPreparationDevice> open, Func<long>? readReferenceTime, Action? checkPreparationBoundary,
        StartAuthorization? start, out bool nativeResourcesRetained)
    {
        var sources = Array.ConvertAll(captureRoutes, static route => route.Source);
        using var bridge = new BoundedBusPcmTransport(generation, format, sources);
        var captureStreams = Array.ConvertAll(captureRoutes, static r => new Stream(r.Source.Endpoint, r.NativeFormat));
        var renderStreams = Array.ConvertAll(renderRoutes, static r => new Stream(r.Endpoint, r.NativeFormat));
        Stream[] startOrder = [.. renderStreams, .. captureStreams];
        TransportActivityGuard.OwnedBusLease? lease = null;
        OwnedBusScheduler? scheduler = null;
        Exception? failure = null;
        var cleanupFailures = new List<Exception>();
        bool canceled = false, durationReached = false, retained = false;
        long processed = 0;

        void CheckBoundary()
        {
            cancellation.ThrowIfCancellationRequested();
            checkPreparationBoundary?.Invoke();
            start?.Check(cancellation);
        }

        try
        {
            CheckBoundary();
            var stopSignal = checkPreparationBoundary is null ? cancellation.WaitHandle : null;
            lease = checkPreparationBoundary is null ? guard.TryAcquireOwnedBus(generation) :
                guard.TryAcquireOwnedBusVerification(generation);
            if (lease is null)
            {
                if (checkPreparationBoundary is not null)
                    throw new OwnedBusPreparationException(OwnedBusPreparationFailure.InterlockDenied);
                throw new InvalidOperationException("Atividade ocupada ou geração WASAPI já utilizada.");
            }
            // A cadeia pode ser vinculada uma vez. Recusa o reuso antes de ativar os endpoints.
            var renderAdapters = Array.ConvertAll(renderRoutes, route => new WasapiRenderBlockAdapter(bridge, format, route.NativeFormat, route.Effects));
            foreach (var stream in startOrder)
            {
                stream.Prepare(open, CheckBoundary);
                start?.RequireSystemTimeForNative(stream);
            }

            var captures = new PreparedBusCaptureSlot[captureStreams.Length];
            var renders = new PreparedBusRenderSlot[renderStreams.Length];
            for (int i = 0; i < captures.Length; i++)
            {
                var source = sources[i];
                var client = captureStreams[i].Client;
                captures[i] = new(source, client, new(bridge, source.Endpoint, source.Format, captureRoutes[i].NativeFormat));
            }
            for (int i = 0; i < renders.Length; i++)
            {
                var route = renderRoutes[i];
                renders[i] = new(route.Endpoint, route.Bus, renderStreams[i].Client, renderAdapters[i]);
            }
            scheduler = OwnedBusScheduler.CreateForLifecycle(generation, format, bridge, captures, renders, guard,
                lease, cancellation, readReferenceTime, CheckBoundary);

            if (checkPreparationBoundary is not null)
            {
                scheduler.VerifyPreparedClocks(CheckBoundary);
                foreach (var stream in startOrder) stream.Revalidate(CheckBoundary);
                CheckBoundary();
            }
            else
            {
                foreach (var stream in startOrder) stream.Revalidate(CheckBoundary);
                for (int i = 0; i < renders.Length; i++)
                {
                    CheckBoundary();
                    if (renderStreams[i].Client.ReadPadding() != 0)
                        throw new InvalidOperationException("O buffer de render precisa estar vazio antes do preenchimento inicial.");
                    CheckBoundary();
                    scheduler.PrimeOutputSilence(i, renderStreams[i].Capacity);
                }
                // Reconfere a identidade e os formatos após o silêncio inicial. Os destinos iniciam antes das fontes.
                foreach (var stream in startOrder) stream.Revalidate(CheckBoundary);
                CheckBoundary();
                var deadline = start!.BeginDelivery();
                foreach (var stream in startOrder)
                {
                    if (deadline.HasExpired()) break;
                    stream.Start();
                    CheckBoundary();
                }
                long nextBlock = 0;
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    TimeSpan remaining = deadline.Remaining;
                    if (remaining <= TimeSpan.Zero) break;

                    // O trecho final de duração inferior a um bloco só espera. O arredondamento evita uma espera de zero milissegundos.
                    bool finalWait = remaining <= BlockInterval;
                    int waitMilliseconds = finalWait ? (int)Math.Ceiling(remaining.TotalMilliseconds) : BusMixSession.BlockMilliseconds;
                    stopSignal!.WaitOne(waitMilliseconds);
                    cancellation.ThrowIfCancellationRequested();
                    if (finalWait || deadline.HasExpired()) continue;

                    // Um passo por espera. Se o owner atrasar, não tenta recuperar o atraso em rajada.
                    if (!scheduler.Tick(nextBlock++, deadline))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (deadline.HasExpired()) break;
                        if (start.Revoked)
                            throw new OwnedBusPreparationException(OwnedBusPreparationFailure.AuthorizationDenied);
                        throw new InvalidOperationException("O scheduler recusou o bloco WASAPI da geração ativa.");
                    }
                    if (scheduler.ClockAdmitted) processed++;
                }
                durationReached = true;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { canceled = true; }
        catch (Exception error)
        {
            failure = error;
            retained = error is WasapiBusBindingCleanupException;
        }
        finally
        {
            scheduler?.Quiesce();
            bridge.Dispose();
            if (lease is not null)
            {
                // Tenta parar inclusive o cliente cujo Start retornou falha. Uma falha não interrompe os demais Stops.
                for (int i = startOrder.Length - 1; i >= 0; i--)
                    retained |= !startOrder[i].TryStop(cleanupFailures);

                if (!retained)
                {
                    try { scheduler?.Dispose(); }
                    catch (Exception error) { cleanupFailures.Add(error); retained = true; }
                    retained |= scheduler?.ResourcesRetained == true;
                }

                if (!retained)
                {
                    for (int i = startOrder.Length - 1; i >= 0; i--)
                        retained |= !startOrder[i].TryRelease(cleanupFailures);
                }

                if (retained) WasapiResourceScope.Retain((lease, scheduler, startOrder));
                else lease.Dispose();
            }
        }

        nativeResourcesRetained = retained && startOrder.Any(static stream => stream.HasNativeDevice);
        return new(generation, Environment.CurrentManagedThreadId, processed, durationReached, canceled, retained,
            failure, cleanupFailures.AsReadOnly(), scheduler?.ClockFailure ?? OwnedBusClockFailure.None,
            scheduler?.NativeClockFailure ?? NativeClockReason.None);
    }

    private static void ValidateRoutes(long generation, PcmFloatFormat format, ReadOnlySpan<WasapiBusCaptureRoute> captures,
        ReadOnlySpan<WasapiBusRenderRoute> renders)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(generation);
        ArgumentNullException.ThrowIfNull(format);
        if (captures.Length is < 1 or > BusMixSession.MaximumSources || renders.Length is < 1 or > 2)
            throw new ArgumentException("O ciclo WASAPI exige fontes e destinos explícitos.");
        foreach (var capture in captures)
        {
            ArgumentNullException.ThrowIfNull(capture.Source);
            Validate(capture.Source.Endpoint, EndpointDirection.Capture, capture.NativeFormat, capture.Source.Format);
        }
        for (int i = 0; i < renders.Length; i++)
        {
            var render = renders[i];
            Validate(render.Endpoint, EndpointDirection.Playback, render.NativeFormat, format);
            if (render.Effects is { } effects && (render.Bus != MixBus.Personal ||
                effects.SampleRate != format.SampleRate || effects.Channels != format.Channels))
                throw new ArgumentException("Os efeitos precisam corresponder ao formato da saída Personal.", nameof(renders));
            if (!Enum.IsDefined(render.Bus) || (i > 0 && (render.Bus == renders[0].Bus || render.Endpoint == renders[0].Endpoint)))
                throw new ArgumentException("Cada render precisa de barramento e endpoint exclusivos.", nameof(renders));
        }

        void Validate(TransportEndpoint endpoint, EndpointDirection direction, WasapiPcm native, PcmFloatFormat expected)
        {
            endpoint.Validate();
            ArgumentNullException.ThrowIfNull(native);
            native.Validate();
            if (endpoint.Generation != generation || endpoint.Direction != direction || native.FloatFormat != expected)
                throw new ArgumentException("A rota WASAPI precisa coincidir com a geração, a direção e o formato declarados.");
        }
    }

    private sealed class StartAuthorization(long generation, TimeSpan maximumDuration, TimeSpan maximumStartup,
        Func<long, bool> isAuthorized, TimeProvider timeProvider)
    {
        private readonly OwnedBusDeliveryDeadline startup = new(maximumStartup, timeProvider);
        internal bool Revoked { get; private set; }

        internal void Check(CancellationToken cancellation)
        {
            if (startup.HasExpired()) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Deadline);
            bool authorized = CheckAuthorization();
            cancellation.ThrowIfCancellationRequested();
            if (startup.HasExpired()) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.Deadline);
            if (!authorized) throw new OwnedBusPreparationException(OwnedBusPreparationFailure.AuthorizationDenied);
        }

        internal void RequireSystemTimeForNative(Stream stream)
        {
            if (stream.HasNativeDevice && !ReferenceEquals(timeProvider, TimeProvider.System))
                throw new ArgumentException("Os clientes do hardware exigem o relógio monotônico do sistema.", nameof(timeProvider));
        }

        private bool CheckAuthorization()
        {
            if (!Revoked) Revoked = !isAuthorized(generation);
            return !Revoked;
        }

        internal OwnedBusDeliveryDeadline BeginDelivery() => new(maximumDuration, timeProvider, CheckAuthorization);
    }

    private sealed class Stream(TransportEndpoint endpoint, WasapiPcm expected)
    {
        private readonly WasapiResourceScope resources = new();
        private IWasapiPreparationDevice? device;
        private bool startAttempted;
        internal uint Capacity { get; private set; }
        internal IWasapiBoundStreamClient Client { get; private set; } = null!;
        internal bool HasNativeDevice => device is NativeWasapiPreparationDevice || Client is IWasapiNativeBoundStreamClient;

        internal void Prepare(Func<TransportEndpoint, IWasapiPreparationDevice> open, Action checkBoundary)
        {
            checkBoundary();
            device = resources.Add(open(endpoint) ?? throw new InvalidOperationException("Dispositivo WASAPI ausente."));
            checkBoundary();
            device.ValidateIdentity(endpoint);
            checkBoundary();
            var prepared = resources.Add(device.Activate() ?? throw new InvalidOperationException("Cliente WASAPI ausente."));
            if (prepared is not IWasapiBoundStreamClient client || client.Endpoint != endpoint)
                throw new InvalidOperationException("Cliente WASAPI não corresponde ao endpoint solicitado.");
            Client = client;
            checkBoundary();
            if (client.ReadMixFormat() != expected)
                throw new InvalidOperationException("Formato WASAPI divergiu do formato autorizado.");
            checkBoundary();
            client.RequireExactSupport();
            checkBoundary();
            (long period, long minimum) = client.ReadPeriods();
            if (period <= 0 || minimum <= 0) throw new InvalidOperationException("Período WASAPI inválido.");
            checkBoundary();
            device.ValidateIdentity(endpoint);
            checkBoundary();
            client.Initialize();
            checkBoundary();
            (uint capacity, long latency) = client.ReadBufferInfo();
            if (capacity < (uint)(expected.SampleRate / 100) || capacity > MaximumBufferFrames || latency < 0)
                throw new InvalidOperationException("Capacidade ou latência WASAPI fora do orçamento dos blocos.");
            Capacity = capacity;
        }

        internal void Revalidate(Action checkBoundary)
        {
            checkBoundary();
            device!.ValidateIdentity(endpoint);
            checkBoundary();
            Client.RevalidateFormat(expected);
        }

        internal void Start()
        {
            startAttempted = true;
            WasapiCallException.RequireSuccess(Client.Start(), "IAudioClient.Start");
        }

        internal bool TryStop(List<Exception> cleanupFailures)
        {
            if (!startAttempted) return true;
            try
            {
                int result = Client.Stop();
                if (result is not (0 or 1)) throw new WasapiCallException("IAudioClient.Stop", result);
                return true;
            }
            catch (Exception error)
            {
                cleanupFailures.Add(error);
                return false;
            }
        }

        internal bool TryRelease(List<Exception> cleanupFailures)
        {
            resources.Dispose();
            if (resources.Released) return true;
            cleanupFailures.Add(new InvalidOperationException($"Liberação do cliente/dispositivo WASAPI incerta: {resources.CleanupError}."));
            return false;
        }
    }
}
