using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed partial class OwnedWasapiBusSessionTests
{
    private static readonly NativeBusRouteRequest BrowserRoute = new(1, "single-in", "single-out", "headset");

    [Fact]
    public async Task RouteCompatibilityDoesNotOpenOrReserveClientsWithoutExplicitPreparation()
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

        var result = await CheckRoute(rig, prepare: true, token: TestContext.Current.CancellationToken);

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

        Assert.Equal(NativeBusReadinessStatus.Canceled, result.Status);
        Assert.Single(rig.OpenedGenerations);
        Assert.Contains("headset:dispose-device", rig.Calls);
        AssertNoAudio(rig);
    }

    [Fact]
    public async Task PreparationPastDeadlineReleasesOnItsOwnerBeforeReturning()
    {
        using var insideActivation = new ManualResetEventSlim();
        using var allowReturn = new ManualResetEventSlim();
        var rig = new Rig { OnActivate = _ => { insideActivation.Set(); Assert.True(allowReturn.Wait(TimeSpan.FromSeconds(10))); } };
        var token = TestContext.Current.CancellationToken;
        var preparing = CheckRoute(rig, prepare: true, token: token, budget: TimeSpan.FromSeconds(1));
        try
        {
            Assert.True(insideActivation.Wait(TimeSpan.FromSeconds(5), token));
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            Assert.False(preparing.IsCompleted);
            Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
        }
        finally { allowReturn.Set(); }

        var result = await preparing;
        Assert.Equal(NativeBusReadinessStatus.Deadline, result.Status);
        Assert.Single(rig.OpenedGenerations);
        Assert.Contains("headset:dispose-device", rig.Calls);
        AssertNoAudio(rig);
        using var lease = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(lease);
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

        Assert.Equal(NativeBusReadinessStatus.Canceled, result.Status);
        Assert.DoesNotContain(rig.Calls, call => call.EndsWith(":open-packets"));
        Assert.Contains("single-out:dispose-clock", rig.Calls);
        Assert.Equal(2, rig.Calls.Count(call => call.EndsWith(":dispose-device")));
        AssertNoAudio(rig);
    }

    private static Task<NativeBusReadiness> CheckRoute(Rig rig, NativeBusRouteRequest? request = null, bool prepare = false,
        Func<long, bool>? current = null, CancellationToken token = default, TimeSpan? budget = null,
        Func<TransportEndpoint, CancellationToken, Task<WasapiEndpointInfo>>? reprobe = null)
    {
        var inventory = ExternalRouteReadinessTests.Fixture();
        var readability = new ExternalRouteReadinessService(_ => Task.FromResult(inventory), Probe);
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
