using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed partial class NativeSingleCableProofTests
{
    [Fact(Explicit = true)]
    [Trait("Category", "NativeBoundedSingleCable")]
    public async Task AuthorizedOperatorRunsMicrophoneOnlyAfterQuietCable()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var flag in new[] { "AUTHORIZED", "ISOLATION_CONFIRMED", "DRIVER_CHECKED" })
            Assert.Equal("1", Read(flag));
        Assert.True(Environment.UserInteractive && !Console.IsInputRedirected);
        CheckOtherRunners();
        using var snapshot = File.OpenRead(Read("SNAPSHOT_PATH"));
        var saved = JsonSerializer.Deserialize<PrivateObsSnapshot>(snapshot)
            ?? throw new InvalidOperationException("Snapshot do OBS ausente.");
        using var obs = Process.GetProcessById(saved.Obs.Pid);
        Assert.Equal("obs64", obs.ProcessName, ignoreCase: true);
        var ids = new SingleCableEndpointIds(Read("RENDER"), Read("CAPTURE"), Read("HEADSET"), Read("MIC"));
        var before = Original(saved.Obs, obs, ids.Capture, allowDisabled: true);
        var topology = await NativeExternalRoute.ProbeSingleAsync(ids, 1, token);
        var isolation = await VerifyIsolation(topology, new(default, before), token);
        string files = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts/f3-single-cable"));
        string evidence = Path.Combine(files, $"microphone-only-{Guid.NewGuid():N}.json");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var watchStop = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        await using var batch = new SingleCableAcceptance(topology, before, stop.Token);
        var topologyReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isolationReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var topologyWatch = NativeExternalRouteProofTests.WatchTopology(stop, topologyReady);
        Task isolationWatch = Task.CompletedTask;
        CableQuietReport? quiet = null;
        ExternalRestoreReport? restored = null;
        PhaseEvidence? trial = null;
        int requireObs = 0, allowOwnRender = 0;
        var obsSamples = new ConcurrentQueue<(long Started, long Finished)>();
        bool obsPreflight = false, obsTerminal = false, obsMeterConfirmed = false;
        string? monitorFailure = null;
        try
        {
            await topologyReady.Task.WaitAsync(stop.Token);
            Console.WriteLine("Confirme no OBS a fonte original e que gravação, transmissão, câmera virtual, buffer de repetição e monitoração estão desligados.");
            var original = await Observe(stop.Token);
            var quietTopology = await Reprobe(batch.QuietTopology, stop.Token);
            isolationWatch = WatchIsolationAsync();
            await isolationReady.Task.WaitAsync(stop.Token);
            Console.WriteLine("Pressione Esc para verificar a parada e Enter para confirmar captura de quietude por 3 s, sem reprodução.");
            await WasapiNativeAudibleProofTests.ConfirmStart(stop.Token);
            bool quietCaptureUnoccupied = await Task.Run(() => NativeCableIsolation.IsQuietCaptureUnoccupied(
                NativeWasapiPreparationDevice.ReadActiveCaptureSessions(ids.Capture, stop.Token),
                (uint)obs.Id, ids.Capture, ids.Microphone), stop.Token).WaitAsync(IsolationTimeout, stop.Token);
            Assert.True(quietCaptureUnoccupied, "O OBS, o microfone ou o cabo já tem uma sessão ativa de captura.");
            using (var quietStop = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
            {
                var keys = WatchQuietStopAsync(null, obs, quietStop.Token, stop);
                try
                {
                    quiet = await batch.CheckQuietAsync(quietTopology, original, true,
                        () => isolation.HasNoForeignProducer(token: stop.Token));
                }
                finally
                {
                    await quietStop.CancelAsync();
                    await keys;
                }
            }
            Assert.True(quiet.Passed, "Quietude não confirmada: " + quiet.Failure);

            Console.WriteLine("Selecione somente CABLE Output na fonte isolada do OBS. Mantenha as demais entradas e a monitoração desativadas.");
            var applied = await Observe(stop.Token);
            var current = await Reprobe(batch.MicrophoneTopology, stop.Token);
            Console.WriteLine("Pressione Esc para verificar a parada e Enter para confirmar até 5 s de microfone no OBS sem gravação ou transmissão.");
            await WasapiNativeAudibleProofTests.ConfirmStart(stop.Token);
            Volatile.Write(ref requireObs, 1);
            long preflightAt = Stopwatch.GetTimestamp();
            obsPreflight = await CheckIsolationAsync(checkObs: true, allowSelf: false, stop.Token);
            var session = batch.Begin(ExternalFlow.Microphone, current, applied, true, () => obsPreflight &&
                Stopwatch.GetElapsedTime(preflightAt) <= IsolationTimeout);
            try
            {
                using var phase = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                Volatile.Write(ref allowOwnRender, 1);
                Console.WriteLine("Observe o medidor da fonte exata e use um estímulo autorizado. B alterna a atenuação. Esc encerra.");
                var keys = NativeExternalRouteProofTests.WatchKeys(session, null, obs, phase, stop);
                ExternalRouteReport result;
                long phaseStarted = Stopwatch.GetTimestamp();
                long phaseEnded;
                using var self = Process.GetCurrentProcess();
                var cpu = self.TotalProcessorTime;
                long rss = self.WorkingSet64;
                try
                {
                    result = await session.RunAsync(WasapiExternalRouteSession.MaximumDuration, phase.Token);
                    phaseEnded = Stopwatch.GetTimestamp();
                    self.Refresh();
                    var route = current.Route(ExternalFlow.Microphone);
                    trial = new(route.Capture.Mix!, route.Playback.Mix!, result,
                        Stopwatch.GetElapsedTime(phaseStarted, phaseEnded).TotalMilliseconds,
                        (self.TotalProcessorTime - cpu).TotalMilliseconds, rss, self.WorkingSet64);
                }
                finally { await phase.CancelAsync(); await keys; }
                var observed = result.Transport.Cleanup;
                obsTerminal = result.Passed &&
                    HasIsolationCoverage(observed.ObservationStarted100ns, observed.ObservationEnded100ns, obsSamples) &&
                    await CheckIsolationAsync(checkObs: true, allowSelf: true, stop.Token);
                if (!obsTerminal) await stop.CancelAsync();
            }
            finally { await batch.FinishFlowAsync(); }

            Assert.Equal(SingleCableState.FinalRestore, batch.State);
            Console.WriteLine("M confirma que o medidor da fonte exata recebeu sinal sem gravação, transmissão ou monitoração. N para indicar falha.");
            obsMeterConfirmed = await NativeExternalRouteProofTests.ReadKey(stop.Token,
                ConsoleKey.M, ConsoleKey.N, ConsoleKey.Escape) == ConsoleKey.M;
        }
        finally
        {
            try
            {
                try { await watchStop.CancelAsync(); await isolationWatch; }
                finally
                {
                    if (!batch.ResourcesRetained && !token.IsCancellationRequested)
                        restored = await RestoreAsync(token);
                    else
                        Console.WriteLine("Confira a fonte do OBS e restaure a seleção original antes de voltar ao uso normal.");
                }
            }
            finally
            {
                try { await stop.CancelAsync(); await topologyWatch; }
                finally
                {
                    // O relatório omite o snapshot, as sessões, a topologia e qualquer PCM.
                    Directory.CreateDirectory(files);
                    File.WriteAllText(evidence + ".tmp", JsonSerializer.Serialize(new
                    {
                        Scope = "MicrophoneOnly", State = batch.State.ToString(), batch.ResourcesRetained, Quiet = quiet,
                        ObsPreflight = obsPreflight, SessionChecks = obsSamples.Count, MonitorFailure = monitorFailure,
                        ObsTerminal = obsTerminal, ObsMeterConfirmed = obsMeterConfirmed, Trial = trial,
                        Accepted = batch.State == SingleCableState.Complete && obsMeterConfirmed,
                        Restored = restored?.Consumer.ToString(), FinalRestorationPending = restored is not { Complete: true }
                    }, new JsonSerializerOptions { WriteIndented = true }));
                    File.Move(evidence + ".tmp", evidence, overwrite: true);
                }
            }
        }

        Assert.Equal(SingleCableState.Complete, batch.State);
        Assert.True(restored is { Complete: true });
        Assert.True(obsMeterConfirmed, "O operador não confirmou o medidor e o estado isolado do OBS.");

        async Task<ExternalSelections> Observe(CancellationToken ct) => new(default,
            await NativeExternalRouteProofTests.ObserveSelection("OBS", obs, before, batch.MicrophoneSelections.Consumer, ct));

        async Task<ExternalRestoreReport> RestoreAsync(CancellationToken ct)
        {
            var current = await Observe(ct);
            var available = await NativeExternalRouteProofTests.OriginalAvailability(batch.Before, ct);
            if (batch.Restoration(current, originalConsumerPresent: available.Consumer).Consumer == ExternalRestoreState.Restore)
            {
                Console.WriteLine(before.Disabled
                    ? "Volte a fonte de prova do OBS para Desativado e confira."
                    : "Restaure somente a seleção original do OBS que consta no snapshot e confira.");
                current = await Observe(ct);
                available = await NativeExternalRouteProofTests.OriginalAvailability(batch.Before, ct);
            }
            return batch.FinishRestoration(current, originalConsumerPresent: available.Consumer);
        }

        async Task<SingleCableTopology> Reprobe(SingleCableTopology expected, CancellationToken ct)
        {
            Assert.False(obs.HasExited, "O OBS da prova foi fechado.");
            CheckOtherRunners();
            var fresh = await NativeExternalRoute.ProbeSingleAsync(ids, expected.Generation, ct);
            Assert.True(fresh == expected, "Topologia ou formato mudou.");
            var checkedIsolation = await VerifyIsolation(fresh, batch.Before, ct);
            Assert.True(isolation.EndpointIds.SequenceEqual(checkedIsolation.EndpointIds), "Os pinos do cabo mudaram.");
            return fresh;
        }

        async Task<bool> CheckIsolationAsync(bool checkObs, bool allowSelf, CancellationToken ct)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var queryToken = deadline.Token;
            var query = Task.Run(() => !obs.HasExited && (checkObs
                ? isolation.HasIsolatedMicrophoneRoute(ids.Render, ids.Capture, ids.Microphone, (uint)obs.Id,
                    allowSelf ? Environment.ProcessId : null, queryToken)
                : isolation.HasNoForeignProducer(token: queryToken)) && !obs.HasExited, queryToken);
            try { return await query.WaitAsync(IsolationTimeout, ct); }
            catch (TimeoutException)
            {
                await deadline.CancelAsync();
                return false;
            }
        }

        async Task WatchIsolationAsync()
        {
            try
            {
                while (!watchStop.IsCancellationRequested)
                {
                    bool checkObs = Volatile.Read(ref requireObs) == 1;
                    bool allowSelf = Volatile.Read(ref allowOwnRender) == 1;
                    long started = WasapiTime.Now100ns();
                    bool isolated = await CheckIsolationAsync(checkObs, allowSelf, watchStop.Token);
                    if (checkObs != (Volatile.Read(ref requireObs) == 1) ||
                        allowSelf != (Volatile.Read(ref allowOwnRender) == 1)) continue;
                    if (!isolated)
                    {
                        monitorFailure = checkObs ? "ObsSessionOrIsolation" : "CableProducerOrIsolation";
                        await stop.CancelAsync();
                        return;
                    }
                    if (checkObs) obsSamples.Enqueue((started, WasapiTime.Now100ns()));
                    isolationReady.TrySetResult();
                    await Task.Delay(20, watchStop.Token);
                }
            }
            catch (OperationCanceledException) when (watchStop.IsCancellationRequested) { }
            catch
            {
                monitorFailure = "SessionQueryUnavailable";
                await stop.CancelAsync();
            }
        }
    }

    private static readonly TimeSpan IsolationTimeout = TimeSpan.FromMilliseconds(100);

    internal static bool HasIsolationCoverage(long phaseStarted, long phaseEnded,
        IEnumerable<(long Started, long Finished)> samples)
    {
        if (phaseStarted <= 0 || phaseEnded <= phaseStarted) return false;
        long coveredUntil = phaseStarted;
        foreach (var (started, finished) in samples)
        {
            if (started < phaseStarted || finished <= started || finished > phaseEnded) continue;
            if (finished <= coveredUntil || finished - coveredUntil > IsolationTimeout.Ticks) return false;
            coveredUntil = finished;
        }
        return coveredUntil > phaseStarted && phaseEnded - coveredUntil <= IsolationTimeout.Ticks;
    }

    private sealed record PrivateObsSnapshot(PrivateSelection Obs);
}
