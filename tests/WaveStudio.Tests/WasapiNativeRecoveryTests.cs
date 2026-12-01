using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed class WasapiNativeRecoveryTests
{
    private const int EndpointNotFound = unchecked((int)0x80070490);
    private const int EndpointInvalidated = unchecked((int)0x88890004);

    [Fact(Explicit = true)]
    [Trait("Category", "NativeSilentRecovery")]
    public async Task AuthorizedHeadsetRemovalInvalidatesAndReopensOnlyTheSameRoute()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("WAVESTUDIO_RECOVERY_START_AUTHORIZED"));
        Assert.Equal("1", Environment.GetEnvironmentVariable("WAVESTUDIO_RECOVERY_PREFLIGHT_CONFIRMED"));
        Assert.True(Environment.UserInteractive && !Console.IsInputRedirected);
        WasapiNativeAudibleProofTests.AssertNoOtherTestApphost();
        var token = TestContext.Current.CancellationToken;
        const string captureName = "WAVESTUDIO_RECOVERY_CAPTURE_NAME";
        const string renderName = "WAVESTUDIO_RECOVERY_HEADSET_NAME";
        var firstRoute = await WasapiNativeSilentTests.Preflight(captureName, renderName, token);
        var headset = firstRoute.Playback.Endpoint;
        var mic = firstRoute.Capture.Endpoint;

        Console.WriteLine("Prova SILENT. Deixe o microfone conectado e só retire o USB do headset ao sinal.");
        Console.WriteLine("Pressione Esc e depois Enter. Esc durante a prova cancela.");
        await WasapiNativeAudibleProofTests.ConfirmStart(token, TimeSpan.FromSeconds(60));
        WasapiNativeAudibleProofTests.AssertNoOtherTestApphost();
        WasapiNativeSilentTests.AssertNoPreviewProcess();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var watcher = WasapiNativeAudibleProofTests.WatchStop(stop);
        var guard = new TransportActivityGuard();
        bool flowing = false, removed = false, returned = false, staleRejected = false;
        WasapiSilentSnapshot? before = null, after = null;
        try
        {
            await using (var first = new WasapiSilentSession(firstRoute, guard, nativeDriftDiagnostic: true))
            {
                var run = first.RunAsync(TimeSpan.FromSeconds(18), stop.Token);
                try
                {
                    flowing = await Poll(() => Task.FromResult(
                        first.ReadCheckpoint(headset.Generation).Checkpoint is { Render.Counts.FifoFrames: > 0 }),
                        TimeSpan.FromSeconds(4));
                    if (flowing)
                    {
                        Console.WriteLine("DESCONECTE AGORA só o cabo USB do headset.");
                        removed = await Poll(async () => (await ReadHeadsetState()) is DeviceState.NotPresent or DeviceState.Unplugged,
                            TimeSpan.FromSeconds(12));
                        if (removed)
                        {
                            first.Invalidate(headset.Generation);
                            staleRejected = first.ReadCheckpoint(headset.Generation).Status == WasapiCheckpointStatus.Inactive;
                            Console.WriteLine("RECONECTE AGORA o headset na mesma porta.");
                        }
                    }
                }
                finally
                {
                    first.RequestStop();
                    before = await run;
                }
                Assert.True(removed && staleRejected && before.AlwaysSilent && !before.DurationReached,
                    "Perda ou invalidação não confirmada.");
                returned = await Poll(async () => (await ReadHeadsetState()) == DeviceState.Active, TimeSpan.FromSeconds(22));
                Assert.True(returned, "O headset não retornou com a mesma identidade.");
                Assert.True(before.Failure == "SelectionInvalidated" || before.HResult == EndpointInvalidated,
                    "A perda do headset não explica o encerramento do transporte.");
                Assert.True(before.Completed && !before.ResourcesRetained &&
                    before.Capture.StopConfirmed && before.Capture.Released &&
                    before.Playback.StopConfirmed && before.Playback.Released, "Recuperação bloqueada até confirmar Stop e Release.");
            }

            var secondRoute = await WasapiNativeSilentTests.Preflight(captureName, renderName, stop.Token, headset.Generation + 1);
            Assert.True(mic.Id == secondRoute.Capture.Endpoint.Id && headset.Id == secondRoute.Playback.Endpoint.Id &&
                firstRoute.Capture.Mix == secondRoute.Capture.Mix && firstRoute.Playback.Mix == secondRoute.Playback.Mix,
                "A identidade ou o formato mudou. Início da segunda geração cancelado.");
            Console.WriteLine("Headset reconhecido. Confirmando transporte SILENT na nova geração.");
            await using var second = new WasapiSilentSession(secondRoute, guard);
            after = await second.RunAsync(TimeSpan.FromSeconds(4), stop.Token);
            Assert.True(after.TransportObserved && after.AlwaysSilent && after.DroppedFrames == 0 && after.UnderrunFrames == 0);
        }
        finally
        {
            await stop.CancelAsync();
            await watcher;
            string directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../artifacts/wasapi-recovery"));
            Directory.CreateDirectory(directory);
            // As seleções, os nomes do hardware e o áudio não fazem parte da evidência.
            string report = JsonSerializer.Serialize(new { Flowing = flowing, Removed = removed, Returned = returned,
                StaleRejected = staleRejected, Before = Summarize(before), After = Summarize(after) });
            File.WriteAllText(Path.Combine(directory, $"native-recovery-{Guid.NewGuid():N}.json"), report);
        }

        async Task<bool> Poll(Func<Task<bool>> condition, TimeSpan duration)
        {
            var watch = Stopwatch.StartNew();
            while (true)
            {
                TimeSpan remaining = duration - watch.Elapsed;
                if (remaining <= TimeSpan.Zero) return false;
                stop.Token.ThrowIfCancellationRequested();
                try
                {
                    if (await condition().WaitAsync(remaining, stop.Token)) return true;
                }
                catch (TimeoutException) { return false; }
                await Task.Delay(120, stop.Token);
            }
        }

        Task<DeviceState> ReadHeadsetState() => Task.Run(() =>
        {
            using var enumerator = new MMDeviceEnumerator();
            try
            {
                using var device = enumerator.GetDevice(headset.Id);
                return device.State;
            }
            catch (COMException error) when (error.HResult == EndpointNotFound)
            {
                // GetDevice informa a ausência da identidade exata com E_NOTFOUND.
                return DeviceState.NotPresent;
            }
        }, stop.Token);
    }

    private static object? Summarize(WasapiSilentSnapshot? run) => run is null ? null : new
    {
        run.Completed, run.ResourcesRetained, run.Failure, run.HResult, run.AlwaysSilent, run.TransportObserved,
        run.Observation100ns, run.ProducedFrames, run.ReadFrames, run.DroppedFrames, run.UnderrunFrames,
        Capture = new { run.Capture.StopConfirmed, run.Capture.Released, run.Capture.StopHResult },
        Playback = new { run.Playback.StopConfirmed, run.Playback.Released, run.Playback.StopHResult }
    };
}
