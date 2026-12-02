using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed partial class OwnedWasapiBusSessionTests
{
    private static readonly NativeBusRouteRequest BrowserRoute = new(1, "single-in", "single-out", "headset");

    [Fact]
    public async Task RouteCompatibilityDoesNotInitializeOrReserveClientsWithoutExplicitPreparation()
    {
        var rig = new Rig();

        var result = await CheckRoute(rig, token: TestContext.Current.CancellationToken);

        Assert.Equal(NativeBusReadinessStatus.Compatible, result.Status);
        Assert.Empty(rig.OpenedGenerations);
        using var lease = rig.Guard.TryAcquireOwnedBus(BrowserRoute.Generation);
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task ExplicitRoutePreparationChecksClockAndReleasesEveryClientWithoutStarting()
    {
        var rig = new Rig();

        var identity = ExternalRouteReadinessTests.Fixture();
        identity = identity with { Endpoints = identity.Endpoints
            .Select(port => port with { Device = port.Device with { MixFormat = null } }).ToArray() };
        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken,
            identityInventorySource: _ => Task.FromResult(identity));

        Assert.Equal(NativeBusReadinessStatus.Prepared, result.Status);
        Assert.Equal([1L, 1L], rig.OpenedGenerations);
        Assert.Equal(["single-out:clock-read", "headset:clock-read"], rig.Calls.Where(call => call.EndsWith(":clock-read")));
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        Assert.Single(rig.Threads.Distinct());
        Assert.All(rig.Apartments, state => Assert.Equal(ApartmentState.MTA, state));
        AssertNoAudio(rig);
        using var lease = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    [Theory]
    [InlineData("stream")]
    [InlineData("mic")]
    [InlineData("same")]
    [InlineData("cable-destination")]
    public async Task PreparationRejectsUnisolatedOrSensitiveRoutes(string violation)
    {
        var rig = new Rig();
        var request = violation switch
        {
            "stream" => BrowserRoute with { Destination = MixBus.Stream },
            "mic" => BrowserRoute with { CableCapture = "mic" },
            "same" => BrowserRoute with { Headset = "SINGLE-OUT" },
            _ => BrowserRoute with { Headset = "single-extra" }
        };

        var result = await CheckRoute(rig, request, prepare: true, token: TestContext.Current.CancellationToken);

        Assert.Equal(NativeBusReadinessStatus.InvalidRoute, result.Status);
        Assert.Empty(rig.OpenedGenerations);
    }

    [Theory]
    [InlineData("stale", "Stale")]
    [InlineData("canceled", "Canceled")]
    [InlineData("occupied", "InterlockDenied")]
    [InlineData("used-generation", "InterlockDenied")]
    public async Task PreparationChecksCancellationSelectionAndExclusiveOwnershipBeforeActivation(string blocker, string status)
    {
        var rig = new Rig();
        using var stop = new CancellationTokenSource();
        if (blocker == "canceled") await stop.CancelAsync();
        if (blocker == "used-generation")
            rig.Guard.TryAcquireOwnedBus(BrowserRoute.Generation)!.Dispose();
        using var held = blocker == "occupied" ? rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic) : null;

        var result = await CheckRoute(rig, prepare: true, current: _ => blocker != "stale", token: stop.Token);

        Assert.Equal(status, result.Status.ToString());
        Assert.Empty(rig.OpenedGenerations);
    }

    [Fact]
    public async Task RemovedEndpointDuringPreparationReturnsFailureAndReleasesClients()
    {
        var rig = new Rig { OnRevalidate = id => id == "single-out" ? Failure : 0 };

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken);

        Assert.Equal(NativeBusReadinessStatus.PreparationFailed, result.Status);
        Assert.Equal(Failure, result.HResult);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task ChangedNativeFormatRefusesInitialization()
    {
        var rig = new Rig { DivergentFormat = true };

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken);

        Assert.Equal(NativeBusReadinessStatus.PreparationFailed, result.Status);
        Assert.DoesNotContain(rig.Calls, call => call.EndsWith(":initialize"));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task MissingClockServicePreventsReadinessAndReleasesThePartialBinding()
    {
        var rig = new Rig { MissingClock = "single-out" };

        var result = await CheckRoute(rig, token: TestContext.Current.CancellationToken, prepare: true);

        Assert.Equal(NativeBusReadinessStatus.ClockUnavailable, result.Status);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task ZeroClockFrequencyPreventsReadinessWithoutClaimingProgress()
    {
        var rig = new Rig { ClockFrequency = 0 };

        var result = await CheckRoute(rig, token: TestContext.Current.CancellationToken, prepare: true);

        Assert.Equal(NativeBusReadinessStatus.ClockUnavailable, result.Status);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task ReadinessRejectsReprobeWithIdentityFromAnEarlierGeneration()
    {
        var rig = new Rig();
        var request = BrowserRoute with { Generation = 2 };

        var result = await CheckRoute(rig, request, prepare: true, token: TestContext.Current.CancellationToken,
            reprobe: (endpoint, _) => Task.FromResult(Exact(endpoint with { Generation = 1 })));

        Assert.Equal(NativeBusReadinessStatus.Stale, result.Status);
        Assert.Empty(rig.OpenedGenerations);
    }

    [Fact]
    public async Task ReadinessRejectsSelectionInvalidatedInsidePreparation()
    {
        bool current = true;
        var rig = new Rig { OnClockRead = (_, _) => current = false };

        var result = await CheckRoute(rig, prepare: true, current: _ => current,
            token: TestContext.Current.CancellationToken);

        Assert.Equal(NativeBusReadinessStatus.Stale, result.Status);
        Assert.DoesNotContain("headset:clock-read", rig.Calls);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task CancellationInsideActivationReleasesWithoutAnyFurtherActivation()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig { OnActivate = _ => stop.Cancel() };

        var result = await CheckRoute(rig, prepare: true, token: stop.Token);

        result = result.Completion is { } completion ? await completion : result;
        Assert.Equal(NativeBusReadinessStatus.Canceled, result.Status);
        Assert.Single(rig.OpenedGenerations);
        Assert.Contains("headset:dispose-device", rig.Calls);
        AssertNoAudio(rig);
    }

    [Theory]
    [InlineData(false, "DeadlinePending", "Deadline")]
    [InlineData(true, "CancellationPending", "Canceled")]
    public async Task PendingResultDoesNotClaimReleaseOrAllowConcurrentOwnership(bool cancel, string pending, string terminal)
    {
        using var insideActivation = new ManualResetEventSlim();
        using var allowReturn = new ManualResetEventSlim();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig { OnActivate = _ => { insideActivation.Set(); Assert.True(allowReturn.Wait(TimeSpan.FromSeconds(10))); } };
        var token = TestContext.Current.CancellationToken;
        var preparing = CheckRoute(rig, prepare: true, token: stop.Token,
            budget: TimeSpan.FromSeconds(cancel ? 5 : 2));
        Task<NativeBusReadiness> completion;
        try
        {
            Assert.True(insideActivation.Wait(TimeSpan.FromSeconds(5), token));
            if (cancel) await stop.CancelAsync();
            var status = await preparing.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(pending, status.Status.ToString());
            completion = Assert.IsAssignableFrom<Task<NativeBusReadiness>>(status.Completion);
            Assert.False(completion.IsCompleted);
            Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
        }
        finally { allowReturn.Set(); }

        var result = await completion.WaitAsync(TimeSpan.FromSeconds(3), token);
        Assert.Equal(terminal, result.Status.ToString());
        Assert.Single(rig.OpenedGenerations);
        Assert.Contains("headset:dispose-device", rig.Calls);
        AssertNoAudio(rig);
        using var lease = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
    }

    [Fact]
    public async Task PreparationLeavesCurrentGenerationAvailableForPreparationAndExecution()
    {
        var rig = new Rig { OnStart = _ => Failure };
        var token = TestContext.Current.CancellationToken;

        var first = await CheckRoute(rig, prepare: true, token: token);
        var again = await CheckRoute(rig, prepare: true, token: token);
        var run = await Run(rig, BrowserRoute.Generation, token);
        var reused = await CheckRoute(rig, prepare: true, token: token);

        Assert.Equal(NativeBusReadinessStatus.Prepared, first.Status);
        Assert.Equal(NativeBusReadinessStatus.Prepared, again.Status);
        Assert.Equal("IAudioClient.Start", Assert.IsType<WasapiCallException>(run.Failure).Stage);
        Assert.Equal(NativeBusReadinessStatus.InterlockDenied, reused.Status);
    }

    [Theory]
    [InlineData("defaults")]
    [InlineData("connection")]
    [InlineData("missing")]
    public async Task ChangedInventoryDuringOwnerPreparationIsNotReportedAsPrepared(string change)
    {
        var original = ExternalRouteReadinessTests.Fixture();
        var current = original;
        var rig = new Rig
        {
            OnClockRead = (_, _) => current = change switch
            {
                "defaults" => original with { WindowsDefaults = ["other", "headset", "headset", "mic", "mic", "mic"] },
                "connection" => original with { Endpoints = original.Endpoints.Select(port => port.Device.Id == "headset"
                    ? port with { Connection = "replaced-connection" } : port).ToArray() },
                _ => original with { Endpoints = original.Endpoints.Where(port => port.Device.Id != "headset").ToArray() }
            }
        };

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken,
            inventorySource: _ => Task.FromResult(current));

        Assert.Equal(NativeBusReadinessStatus.Stale, result.Status);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task UncertainReleaseQuarantinesThePreparationAndPreventsAnotherGeneration()
    {
        var rig = new Rig { FailedRelease = "single-out" };
        var token = TestContext.Current.CancellationToken;

        var failed = await CheckRoute(rig, prepare: true, token: token);
        var blocked = await CheckRoute(rig, BrowserRoute with { Generation = 2 }, prepare: true, token: token);

        Assert.Equal(NativeBusReadinessStatus.CleanupUncertain, failed.Status);
        Assert.Equal(NativeBusReadinessStatus.InterlockDenied, blocked.Status);
        Assert.Equal([1L, 1L], rig.OpenedGenerations);
        Assert.DoesNotContain("single-out:dispose-device", rig.Calls);
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task CancellationWhileOpeningClockPreventsPacketBinding()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig { OnClockOpen = _ => stop.Cancel() };

        var result = await CheckRoute(rig, prepare: true, token: stop.Token);

        result = result.Completion is { } completion ? await completion : result;
        Assert.Equal(NativeBusReadinessStatus.Canceled, result.Status);
        Assert.DoesNotContain(rig.Calls, call => call.EndsWith(":open-packets"));
        Assert.Contains("single-out:dispose-clock", rig.Calls);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task ExecutionThatReservesTheGenerationDuringFinalInventoryMakesReadinessObsolete()
    {
        var rig = new Rig();
        int queries = 0;

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken,
            inventorySource: _ =>
            {
                if (++queries == 2)
                {
                    using var active = rig.Guard.TryAcquireOwnedBus(BrowserRoute.Generation);
                    Assert.NotNull(active);
                }
                return Task.FromResult(ExternalRouteReadinessTests.Fixture());
            });

        Assert.Equal(NativeBusReadinessStatus.InterlockDenied, result.Status);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task PendingCancellationEventuallyReportsUncertainCleanupAndKeepsOwnership()
    {
        using var insideClock = new ManualResetEventSlim();
        using var allowReturn = new ManualResetEventSlim();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig
        {
            OnClockRead = (_, _) => { insideClock.Set(); Assert.True(allowReturn.Wait(TimeSpan.FromSeconds(10))); },
            FailedRelease = "single-out"
        };
        var token = TestContext.Current.CancellationToken;
        var preparing = CheckRoute(rig, prepare: true, token: stop.Token);
        Task<NativeBusReadiness> completion;
        try
        {
            Assert.True(insideClock.Wait(TimeSpan.FromSeconds(5), token));
            await stop.CancelAsync();
            var pending = await preparing.WaitAsync(TimeSpan.FromSeconds(3), token);
            Assert.Equal(NativeBusReadinessStatus.CancellationPending, pending.Status);
            completion = Assert.IsAssignableFrom<Task<NativeBusReadiness>>(pending.Completion);
            Assert.False(completion.IsCompleted);
            Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
        }
        finally { allowReturn.Set(); }

        var result = await completion.WaitAsync(TimeSpan.FromSeconds(3), token);
        Assert.Equal(NativeBusReadinessStatus.CleanupUncertain, result.Status);
        Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task CancellationInsideTheFinalSelectionCheckPreventsPrepared()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig();
        int inventoryReads = 0;

        var result = await CheckRoute(rig, prepare: true, token: stop.Token, current: _ =>
        {
            if (inventoryReads >= 2)
            {
                using var available = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
                if (available is null) stop.Cancel();
            }
            return true;
        }, inventorySource: _ =>
        {
            inventoryReads++;
            return Task.FromResult(ExternalRouteReadinessTests.Fixture());
        });

        result = result.Completion is { } completion ? await completion : result;
        Assert.True(stop.IsCancellationRequested);
        Assert.Equal(NativeBusReadinessStatus.Canceled, result.Status);
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task DeadlineWhileCheckingTheFinalSelectionPreventsPrepared()
    {
        using var checking = new ManualResetEventSlim();
        using var allowReturn = new ManualResetEventSlim();
        var rig = new Rig();
        int inventoryReads = 0;
        var token = TestContext.Current.CancellationToken;
        var preparing = CheckRoute(rig, prepare: true, token: token, budget: TimeSpan.FromSeconds(2), current: _ =>
        {
            if (inventoryReads >= 2)
            {
                using var available = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
                if (available is null)
                {
                    checking.Set();
                    Assert.True(allowReturn.Wait(TimeSpan.FromSeconds(10)));
                }
            }
            return true;
        }, inventorySource: _ =>
        {
            inventoryReads++;
            return Task.FromResult(ExternalRouteReadinessTests.Fixture());
        });

        Task<NativeBusReadiness> completion;
        try
        {
            Assert.True(checking.Wait(TimeSpan.FromSeconds(5), token));
            var pending = await preparing.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(NativeBusReadinessStatus.DeadlinePending, pending.Status);
            completion = Assert.IsAssignableFrom<Task<NativeBusReadiness>>(pending.Completion);
            Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
        }
        finally { allowReturn.Set(); }

        var result = await completion.WaitAsync(TimeSpan.FromSeconds(3), token);
        Assert.Equal(NativeBusReadinessStatus.Deadline, result.Status);
        AssertNoAudio(rig);
        using var released = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(released);
    }

    [Theory]
    [InlineData("sibling")]
    [InlineData("defaults")]
    public async Task MetadataChangesDuringTheFinalFormatQueriesInvalidateReadiness(string change)
    {
        var rig = new Rig();
        var original = ExternalRouteReadinessTests.Fixture();
        var current = original;
        int inventoryReads = 0;

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken,
            inventorySource: _ =>
            {
                inventoryReads++;
                return Task.FromResult(original);
            },
            identityInventorySource: _ => Task.FromResult(current),
            formatProbe: (endpoint, _) =>
            {
                if (inventoryReads == 2 && endpoint.Id == "single-in")
                    current = change == "sibling"
                        ? original with { Endpoints = original.Endpoints.Where(port => port.Device.Id != "single-in").ToArray() }
                        : original with { WindowsDefaults = ["other", "headset", "headset", "mic", "mic", "mic"] };
                return Task.FromResult(Exact(endpoint));
            });

        Assert.Equal(NativeBusReadinessStatus.Stale, result.Status);
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task ChangedChannelMaskAfterMtaPreparationInvalidatesReadinessEvenWithTheSameFormatSummary()
    {
        var original = Pcm with { Tag = 65534, ExtraBytes = 22, ChannelMask = 0 };
        var changed = original with { ChannelMask = 1 };
        var rig = new Rig { NativeFormat = original };
        int inventoryReads = 0;

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken,
            inventorySource: _ =>
            {
                inventoryReads++;
                return Task.FromResult(ExternalRouteReadinessTests.Fixture());
            },
            reprobe: (endpoint, _) => Task.FromResult(Exact(endpoint) with { Mix = original }),
            formatProbe: (endpoint, _) => Task.FromResult(Exact(endpoint) with
            {
                Mix = inventoryReads == 2 && endpoint.Id == "headset" ? changed : original
            }));

        Assert.Equal(NativeBusReadinessStatus.Stale, result.Status);
        AssertNoAudio(rig);
    }

    private static Task<NativeBusReadiness> CheckRoute(Rig rig, NativeBusRouteRequest? request = null, bool prepare = false,
        Func<long, bool>? current = null, CancellationToken token = default, TimeSpan? budget = null,
        Func<TransportEndpoint, CancellationToken, Task<WasapiEndpointInfo>>? reprobe = null,
        Func<CancellationToken, Task<RouteInventory>>? inventorySource = null,
        Func<TransportEndpoint, CancellationToken, Task<WasapiEndpointInfo>>? formatProbe = null,
        Func<CancellationToken, Task<RouteInventory>>? identityInventorySource = null)
    {
        var inventory = ExternalRouteReadinessTests.Fixture();
        var readability = new ExternalRouteReadinessService(inventorySource ?? (_ => Task.FromResult(inventory)), formatProbe ?? Probe,
            identityInventorySource);
        var service = new NativeBusRouteReadinessService(readability, reprobe ?? Probe, rig.Guard, rig.Open);
        return service.CheckAsync(request ?? BrowserRoute, current ?? (_ => true), budget ?? TimeSpan.FromSeconds(5),
            token, allowPreparation: prepare);

        static Task<WasapiEndpointInfo> Probe(TransportEndpoint endpoint, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Exact(endpoint));
        }
    }

    private static WasapiEndpointInfo Exact(TransportEndpoint endpoint) => new(endpoint, EndpointState.Active, Pcm,
        100000, 50000, null, null, FormatEvidence.ExactCapability, false, null);

    private static void AssertNoAudio(Rig rig)
    {
        Assert.DoesNotContain(rig.Calls, call => call.EndsWith(":start") || call.EndsWith(":stop") ||
            call.Contains("buffer") || call.Contains("capture-release"));
        Assert.Empty(rig.OutputSamples);
    }
}
