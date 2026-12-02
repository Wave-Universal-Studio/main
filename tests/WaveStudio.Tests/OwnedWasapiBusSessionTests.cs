using System.Buffers.Binary;
using System.Runtime.InteropServices;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed partial class OwnedWasapiBusSessionTests
{
    private static readonly PcmFloatFormat Format = new(48000, 1);
    private static readonly WasapiPcm Pcm = new(1, 48000, 1, 16, 16, 2, 96000, 0, WasapiPcm.PcmSubFormat, null);
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(5);
    private const int Failure = unchecked((int)0x80004005);

    [Fact]
    public async Task PrimesEveryRenderBeforeStartingAndStopsOnTheSameMtaBeforeReleasingServices()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig { OnStart = id => { if (id == "mic") cancel.Cancel(); return 0; }, OnStop = _ => 1 };

        var result = await Run(rig, 1, cancel.Token);

        Assert.True(result.Canceled);
        Assert.False(result.ResourcesRetained);
        Assert.Null(result.Failure);
        Assert.Equal([result.OwnerThreadId], rig.Threads.Distinct());
        Assert.All(rig.Apartments, state => Assert.Equal(ApartmentState.MTA, state));
        Assert.Equal(["personal:release-buffer:1056:2", "stream:release-buffer:1056:2",
            "personal:start", "stream:start", "game:start", "mic:start",
            "mic:stop", "game:stop", "stream:stop", "personal:stop"],
            rig.Calls.Where(x => x.Contains(":release-buffer:") || x.EndsWith(":start") || x.EndsWith(":stop")));
        Assert.True(rig.Calls.IndexOf("personal:stop") < rig.Calls.FindIndex(x => x.EndsWith(":dispose-packets")));
        Assert.True(rig.Calls.IndexOf("personal:dispose-packets") < rig.Calls.IndexOf("personal:dispose-client"));
        Assert.True(rig.Calls.IndexOf("personal:dispose-client") < rig.Calls.IndexOf("personal:dispose-device"));
        Assert.DoesNotContain(rig.Calls, x => x.EndsWith(":clock-read"));
        using var available = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(available);
    }

    [Fact]
    public async Task FailedStartAndStopStillStopEveryAttemptedStreamAndQuarantineTheGuard()
    {
        var rig = new Rig { OnStart = id => id == "mic" ? Failure : 0, OnStop = id => id == "game" ? Failure : 0 };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken);

        var start = Assert.IsType<WasapiCallException>(result.Failure);
        Assert.Equal("IAudioClient.Start", start.Stage);
        Assert.Equal(Failure, start.Result);
        Assert.Equal("IAudioClient.Stop", Assert.IsType<WasapiCallException>(Assert.Single(result.CleanupFailures)).Stage);
        Assert.Equal(["mic:stop", "game:stop", "stream:stop", "personal:stop"], rig.Calls.Where(x => x.EndsWith(":stop")));
        Assert.True(result.ResourcesRetained);
        Assert.DoesNotContain(rig.Calls, x => x.Contains(":dispose-"));
        int count = rig.Calls.Count;
        var refused = await Run(rig, 2, TestContext.Current.CancellationToken);
        Assert.IsType<InvalidOperationException>(refused.Failure);
        Assert.Equal(count, rig.Calls.Count);
    }

    [Fact]
    public async Task FailedPrimeReleaseRetainsBorrowedResourcesWithoutStartingAnyStream()
    {
        var rig = new Rig { OnRelease = (id, _) => id == "stream" ? Failure : 0 };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken);

        Assert.Equal("IAudioRenderClient.ReleaseBuffer", Assert.IsType<WasapiCallException>(result.Failure).Stage);
        Assert.True(result.ResourcesRetained);
        Assert.DoesNotContain(rig.Calls, x => x.EndsWith(":start") || x.EndsWith(":stop"));
        Assert.DoesNotContain("stream:dispose-packets", rig.Calls);
        Assert.DoesNotContain("stream:dispose-client", rig.Calls);
        Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
    }

    [Fact]
    public async Task FaultEndsGenerationAndExplicitRecoveryRevalidatesAndPublishesOnlyFreshPcm()
    {
        var rig = new Rig { Sample = 8192 };
        var first = await Run(rig, 7, TestContext.Current.CancellationToken);

        Assert.Equal(1, first.BlocksProcessed);
        Assert.NotNull(first.Failure);
        Assert.False(first.ResourcesRetained);
        Assert.Equal([8192, 8192], rig.OutputSamples);

        int calls = rig.Calls.Count;
        var stale = await Run(rig, 7, TestContext.Current.CancellationToken);
        Assert.IsType<InvalidOperationException>(stale.Failure);
        Assert.Equal(calls, rig.Calls.Count);

        rig.Sample = 4096;
        rig.DivergentFormat = true;
        var changed = await Run(rig, 8, TestContext.Current.CancellationToken);
        Assert.NotNull(changed.Failure);
        Assert.False(changed.ResourcesRetained);
        Assert.DoesNotContain(rig.Calls.Skip(calls), x => x.EndsWith(":start"));

        rig.DivergentFormat = false;
        rig.ClockGroup = 0;
        var recovered = await Run(rig, 9, TestContext.Current.CancellationToken);
        Assert.Equal(1, recovered.BlocksProcessed);
        Assert.False(recovered.ResourcesRetained);
        Assert.Equal([8192, 8192, 4096, 4096], rig.OutputSamples);
        Assert.Equal([7L, 8L, 9L], rig.OpenedGenerations.Distinct());
    }

    [Fact]
    public async Task CancellationDuringRuntimeStopsClientsBeforeDisposingEvenWhenNoSecondBlockArrives()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var rig = new Rig
        {
            OnRelease = (id, flags) => { if (id == "stream" && flags == 0) cancel.Cancel(); return 0; }
        };

        var result = await Run(rig, 1, cancel.Token);

        Assert.True(result.Canceled);
        Assert.Null(result.Failure);
        Assert.False(result.ResourcesRetained);
        Assert.Equal(["mic:stop", "game:stop", "stream:stop", "personal:stop"], rig.Calls.Where(x => x.EndsWith(":stop")));
        Assert.True(rig.Calls.IndexOf("personal:stop") < rig.Calls.FindIndex(x => x.EndsWith(":dispose-packets")));
    }

    [Fact]
    public async Task RevalidationFailureAfterPrimingRefusesEveryStartAndReleasesPreparedStreams()
    {
        bool primed = false;
        var rig = new Rig
        {
            OnRelease = (_, _) => { primed = true; return 0; },
            OnRevalidate = id => id == "mic" && primed ? Failure : 0
        };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken);

        Assert.Equal("IAudioClient.IsFormatSupported(revalidate)", Assert.IsType<WasapiCallException>(result.Failure).Stage);
        Assert.False(result.ResourcesRetained);
        Assert.Contains("personal:release-buffer:1056:2", rig.Calls);
        Assert.Contains("stream:release-buffer:1056:2", rig.Calls);
        Assert.DoesNotContain(rig.Calls, x => x.EndsWith(":start") || x.EndsWith(":stop"));
        Assert.Equal(4, rig.Calls.Count(x => x.EndsWith(":dispose-client")));
        using var available = rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic);
        Assert.NotNull(available);
    }

    [Fact]
    public async Task DurationShorterThanABlockStopsWithoutTakingAClockCut()
    {
        var duration = TimeSpan.FromTicks(9_500);
        var time = new ManualTime();
        var rig = new Rig { OnStart = id => { if (id == "mic") time.Advance(duration); return 0; } };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, duration, time: time);

        Assert.True(result.DurationReached);
        Assert.False(result.Canceled);
        Assert.Null(result.Failure);
        Assert.Equal(0, result.BlocksProcessed);
        Assert.DoesNotContain(rig.Calls, x => x.EndsWith(":clock-read"));
        Assert.Equal(4, rig.Calls.Count(x => x.EndsWith(":stop")));
    }

    [Fact]
    public async Task InvalidatedPacketReadStopsAllClientsAndExposesTheHResultWithoutOpeningAnotherEndpoint()
    {
        const int invalidated = unchecked((int)0x88890004);
        var rig = new Rig { CaptureFailure = invalidated };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken);

        var error = Assert.IsType<WasapiCallException>(result.Failure);
        Assert.Equal("IAudioCaptureClient.GetNextPacketSize", error.Stage);
        Assert.Equal(invalidated, error.Result);
        Assert.Equal(0, result.BlocksProcessed);
        Assert.False(result.ResourcesRetained);
        Assert.Empty(rig.OutputSamples);
        Assert.Equal(4, rig.OpenedGenerations.Count);
        Assert.Equal(4, rig.Calls.Count(x => x.EndsWith(":stop")));
    }

    [Theory]
    [InlineData("clock")]
    [InlineData("capture")]
    [InlineData("render")]
    [InlineData("render-release-fails")]
    public async Task DeadlineCrossedInsideNativeCallDoesNotSubmitLatePcm(string boundary)
    {
        TimeSpan duration = TimeSpan.FromSeconds(1);
        bool delayed = false;
        void CrossDeadline()
        {
            delayed = true;
            Thread.Sleep(duration + TimeSpan.FromMilliseconds(50));
        }

        var rig = new Rig
        {
            OnClockRead = (id, cut) => { if (boundary == "clock" && id == "personal" && cut == 2) CrossDeadline(); },
            OnCaptureAcquire = id => { if (boundary == "capture" && id == "mic") CrossDeadline(); },
            OnRenderAcquire = (id, frames) =>
            {
                if (boundary.StartsWith("render", StringComparison.Ordinal) && id == "stream" && frames == 480)
                    CrossDeadline();
            },
            OnRelease = (id, _) => delayed && id == "stream" && boundary == "render-release-fails" ? Failure : 0
        };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, duration);

        Assert.True(delayed);
        Assert.Equal(0, result.BlocksProcessed);
        Assert.Equal(4, rig.Calls.Count(x => x.EndsWith(":stop")));
        if (boundary.StartsWith("render", StringComparison.Ordinal))
        {
            Assert.Equal([4096], rig.OutputSamples);
            Assert.Contains("stream:release-buffer:480:2", rig.Calls);
            Assert.DoesNotContain("stream:release-buffer:480:0", rig.Calls);
        }
        else
        {
            Assert.Empty(rig.OutputSamples);
            Assert.DoesNotContain(rig.Calls, x => x.EndsWith(":get-buffer:480"));
            if (boundary == "clock") Assert.Equal(1, rig.Calls.Count(x => x == "stream:clock-read"));
            if (boundary == "capture") Assert.Contains("mic:capture-release:480", rig.Calls);
        }

        if (boundary == "render-release-fails")
        {
            Assert.True(result.ResourcesRetained);
            Assert.False(result.DurationReached);
            Assert.Equal("IAudioRenderClient.ReleaseBuffer", Assert.IsType<WasapiCallException>(result.Failure).Stage);
            Assert.DoesNotContain("stream:dispose-packets", rig.Calls);
            Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
        }
        else
        {
            Assert.False(result.ResourcesRetained);
            Assert.True(result.DurationReached);
            Assert.Null(result.Failure);
        }
    }

    [Fact]
    public async Task RevokedAuthorizationBeforePrimeLeavesEveryBufferUntouched()
    {
        bool authorized = true;
        var rig = new Rig { OnActivate = id => { if (id == "mic") authorized = false; } };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, isAuthorized: _ => authorized);

        Assert.Equal(OwnedBusPreparationFailure.AuthorizationDenied,
            Assert.IsType<OwnedBusPreparationException>(result.Failure).Reason);
        Assert.DoesNotContain(rig.Calls, x => x.Contains(":get-buffer:") || x.EndsWith(":start"));
        Assert.Equal(4, rig.Calls.Count(x => x.EndsWith(":dispose-device")));
        Assert.False(result.ResourcesRetained);
    }

    [Fact]
    public async Task RevocationDuringClockBindingClosesServicesBeforePrimeAndStart()
    {
        bool authorized = true;
        var clocksOpened = new List<string>();
        var rig = new Rig { OnClockOpen = id => { clocksOpened.Add(id); authorized = false; } };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, isAuthorized: _ => authorized);

        Assert.Equal(OwnedBusPreparationFailure.AuthorizationDenied,
            Assert.IsType<OwnedBusPreparationException>(result.Failure).Reason);
        Assert.Equal(["game"], clocksOpened);
        Assert.DoesNotContain(rig.Calls, x => x.Contains(":get-buffer:") || x.EndsWith(":start"));
        Assert.Equal(4, rig.Calls.Count(x => x.EndsWith(":dispose-device")));
        Assert.False(result.ResourcesRetained);
    }

    [Fact]
    public async Task StartupDeadlineCrossedDuringPrimeRefusesStartAndReleasesSilentBuffer()
    {
        var time = new ManualTime();
        var startup = TimeSpan.FromSeconds(1);
        var rig = new Rig
        {
            OnRenderAcquire = (_, _) => time.Advance(startup),
        };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, startup: startup, time: time);

        Assert.Equal(OwnedBusPreparationFailure.Deadline,
            Assert.IsType<OwnedBusPreparationException>(result.Failure).Reason);
        Assert.Contains("personal:release-buffer:1056:2", rig.Calls);
        Assert.DoesNotContain(rig.Calls, x => x.EndsWith(":start"));
        Assert.Single(rig.Calls, x => x.Contains(":release-buffer:"));
        Assert.False(result.ResourcesRetained);
    }

    [Fact]
    public async Task RevokedAuthorizationInsideFirstStartStopsTheAttemptAndNeverStartsCapture()
    {
        bool authorized = true;
        var rig = new Rig { OnStart = _ => { authorized = false; return 0; } };
        long checkedGeneration = 0;

        var result = await Run(rig, 7, TestContext.Current.CancellationToken, isAuthorized: generation =>
        {
            checkedGeneration = generation;
            return authorized;
        });

        Assert.Equal(7, checkedGeneration);
        Assert.Equal(OwnedBusPreparationFailure.AuthorizationDenied,
            Assert.IsType<OwnedBusPreparationException>(result.Failure).Reason);
        Assert.Equal(["personal:start", "personal:stop"],
            rig.Calls.Where(x => x.EndsWith(":start") || x.EndsWith(":stop")));
        Assert.Empty(rig.OutputSamples);
        Assert.False(result.ResourcesRetained);
    }

    [Fact]
    public async Task ActiveDeadlineStartsBeforeFirstNativeStartAndRefusesLateRemainingClients()
    {
        var time = new ManualTime();
        var rig = new Rig { OnStart = _ => { time.Advance(Duration); return 0; } };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, startup: Duration + Duration, time: time);

        Assert.True(result.DurationReached);
        Assert.Null(result.Failure);
        Assert.Equal(0, result.BlocksProcessed);
        Assert.Equal(["personal:start", "personal:stop"],
            rig.Calls.Where(x => x.EndsWith(":start") || x.EndsWith(":stop")));
        Assert.Empty(rig.OutputSamples);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LostIsolationWhileAcquiringRenderCannotSubmitPcm(bool observerThrows)
    {
        bool authorized = true;
        var rig = new Rig
        {
            OnRenderAcquire = (id, frames) =>
            {
                if (id == "personal" && frames == 480) authorized = false;
            }
        };

        int observationsAfterAcquire = 0;
        var result = await Run(rig, 1, TestContext.Current.CancellationToken, isAuthorized: _ =>
        {
            if (authorized) return true;
            if (!observerThrows) return false;
            if (++observationsAfterAcquire == 1) return true;
            throw new InvalidOperationException("Falha da observação simulada.");
        });

        if (observerThrows) Assert.IsType<InvalidOperationException>(result.Failure);
        else Assert.Equal(OwnedBusPreparationFailure.AuthorizationDenied,
            Assert.IsType<OwnedBusPreparationException>(result.Failure).Reason);
        Assert.Empty(rig.OutputSamples);
        Assert.Contains("personal:release-buffer:480:2", rig.Calls);
        Assert.DoesNotContain("stream:get-buffer:480", rig.Calls);
        Assert.Equal(4, rig.Calls.Count(call => call.EndsWith(":stop")));
        Assert.False(result.ResourcesRetained);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopOrDeadlineInsideFinalObservationCannotSubmitPcm(bool cancelAtCommit)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var time = new ManualTime();
        bool acquired = false;
        int observationsAfterAcquire = 0;
        var rig = new Rig
        {
            OnRenderAcquire = (id, frames) => acquired |= id == "personal" && frames == 480,
        };

        var result = await Run(rig, 1, stop.Token, startup: Duration + Duration, time: time, isAuthorized: _ =>
        {
            if (acquired && ++observationsAfterAcquire == 2)
            {
                if (cancelAtCommit) stop.Cancel();
                else time.Advance(Duration);
            }
            return true;
        });

        Assert.Equal(cancelAtCommit, result.Canceled);
        Assert.Equal(!cancelAtCommit, result.DurationReached);
        Assert.Null(result.Failure);
        Assert.Empty(rig.OutputSamples);
        Assert.Contains("personal:release-buffer:480:2", rig.Calls);
        Assert.DoesNotContain("stream:get-buffer:480", rig.Calls);
        Assert.False(result.ResourcesRetained);
    }

    [Fact]
    public async Task CaptureReleaseFailureAfterObserverFaultRemainsQuarantined()
    {
        bool captureAcquired = false;
        var rig = new Rig
        {
            OnCaptureAcquire = _ => captureAcquired = true,
            CaptureReleaseFailure = Failure,
        };

        var result = await Run(rig, 1, TestContext.Current.CancellationToken, isAuthorized: _ =>
            captureAcquired ? throw new InvalidOperationException("Falha da observação simulada.") : true);

        var failedRelease = Assert.IsType<WasapiCallException>(result.Failure);
        Assert.Equal("IAudioCaptureClient.ReleaseBuffer", failedRelease.Stage);
        Assert.Equal(Failure, failedRelease.Result);
        Assert.True(result.ResourcesRetained);
        Assert.Empty(rig.OutputSamples);
        Assert.DoesNotContain(rig.Calls, call => call.EndsWith(":dispose-client"));
        Assert.Null(rig.Guard.TryAcquire(AudioActivity.ShortDiagnostic));
    }

    [Fact]
    public async Task LiveEffectsProcessOnlyTheAuthorizedPersonalOutput()
    {
        var effects = new LivePlaybackEffects(48000, 1);
        effects.Publish(null, new(ParametricEqualizerSettings.Off, CompressorSettings.Off, new(true, -24)), bypass: false);
        var rig = new Rig();

        await Run(rig, 1, TestContext.Current.CancellationToken, personalEffects: effects);

        Assert.Equal(2, rig.OutputSamples.Count);
        Assert.InRange(rig.OutputPeaks[0], 1, (int)Math.Round(32768 * Math.Pow(10, -24 / 20d)));
        Assert.Equal(4096, rig.OutputPeaks[1]);

        int opened = rig.OpenedGenerations.Count;
        var reuse = await Run(rig, 2, TestContext.Current.CancellationToken, personalEffects: effects);
        Assert.IsType<ArgumentException>(reuse.Failure);
        Assert.Equal(opened, rig.OpenedGenerations.Count);
        Assert.False(reuse.ResourcesRetained);
    }

    [Fact]
    public async Task EffectsWithMismatchedFormatFailBeforeOpeningEndpoints()
    {
        var effects = new LivePlaybackEffects(44100, 1);
        var rig = new Rig();

        await Assert.ThrowsAsync<ArgumentException>(() => Run(rig, 1, TestContext.Current.CancellationToken, personalEffects: effects));
        Assert.Empty(rig.OpenedGenerations);
    }

    private sealed class ManualTime : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Advance(TimeSpan elapsed) => ticks += elapsed.Ticks;
    }

    private static Task<OwnedWasapiBusResult> Run(Rig rig, long generation, CancellationToken token,
        TimeSpan? duration = null, Func<long, bool>? isAuthorized = null, TimeSpan? startup = null, TimeProvider? time = null, LivePlaybackEffects? personalEffects = null)
    {
        MixSource Source(string id) => new(new(id, EndpointDirection.Capture, generation), Format,
            MixSourceKind.Game, MixOrigin.Discrete, ChannelPolicy.Preserve, new(0.5f), new(0.5f));
        TransportEndpoint Output(string id) => new(id, EndpointDirection.Playback, generation);
        return OwnedWasapiBusSession.RunAsync(generation, Format,
            [new(Source("game"), Pcm), new(Source("mic"), Pcm)],
            [new(Output("personal"), MixBus.Personal, Pcm, personalEffects), new(Output("stream"), MixBus.Stream, Pcm)],
            duration ?? Duration, startup ?? Duration, isAuthorized ?? (_ => true), rig.Guard, token, rig.Open, rig.ReadReference, time);
    }

    private sealed class Rig
    {
        internal TransportActivityGuard Guard { get; } = new();
        internal List<string> Calls { get; } = [];
        internal List<int> Threads { get; } = [];
        internal List<ApartmentState> Apartments { get; } = [];
        internal List<long> OpenedGenerations { get; } = [];
        internal List<int> OutputSamples { get; } = [];
        internal List<int> OutputPeaks { get; } = [];
        internal int ClockGroup { get; set; }
        internal int Sample { get; set; } = 4096;
        internal bool DivergentFormat { get; set; }
        internal WasapiPcm NativeFormat { get; init; } = Pcm;
        internal string? MissingClock { get; init; }
        internal ulong ClockFrequency { get; init; } = 48000;
        internal string? FailedRelease { get; init; }
        internal Action<string> OnClockOpen { get; init; } = _ => { };
        internal Action<string> OnActivate { get; init; } = _ => { };
        internal int CaptureFailure { get; init; }
        internal int CaptureReleaseFailure { get; init; }
        internal Func<string, int> OnRevalidate { get; init; } = _ => 0;
        internal Action<string, int> OnClockRead { get; init; } = (_, _) => { };
        internal Action<string> OnCaptureAcquire { get; init; } = _ => { };
        internal Action<string, uint> OnRenderAcquire { get; init; } = (_, _) => { };
        internal Func<string, int> OnStart { get; init; } = _ => 0;
        internal Func<string, int> OnStop { get; init; } = _ => 0;
        internal Func<string, uint, int> OnRelease { get; init; } = (_, _) => 0;
        internal IWasapiPreparationDevice Open(TransportEndpoint endpoint)
        {
            OpenedGenerations.Add(endpoint.Generation);
            return new Device(this, endpoint);
        }
        internal long ReadReference() => 2_000_000 + ClockGroup * 100_000 + 1;
        internal void Record(string call)
        {
            using var competing = Guard.TryAcquire(AudioActivity.ShortDiagnostic);
            Assert.Null(competing);
            Calls.Add(call);
            Threads.Add(Environment.CurrentManagedThreadId);
            Apartments.Add(Thread.CurrentThread.GetApartmentState());
        }
    }

    private sealed class Device(Rig rig, TransportEndpoint endpoint) : IWasapiPreparationDevice
    {
        public void ValidateIdentity(TransportEndpoint actual)
        {
            Assert.Equal(endpoint, actual);
            rig.Record(endpoint.Id + ":identity");
        }
        public IWasapiPreparationClient Activate()
        {
            rig.Record(endpoint.Id + ":activate");
            rig.OnActivate(endpoint.Id);
            return new Client(rig, endpoint);
        }
        public void Dispose() => rig.Record(endpoint.Id + ":dispose-device");
    }

    private sealed class Client(Rig rig, TransportEndpoint endpoint) : IWasapiBoundStreamClient
    {
        internal const uint Capacity = 1056;
        private bool borrowed;
        public TransportEndpoint Endpoint => endpoint;
        public WasapiPcm PreparedFormat { get; private set; } = null!;
        public WasapiPcm ReadMixFormat()
        {
            rig.Record(endpoint.Id + ":format");
            return rig.DivergentFormat ? Pcm with { Tag = 65534, ExtraBytes = 22, ChannelMask = 0 } : rig.NativeFormat;
        }
        public void RequireExactSupport() => rig.Record(endpoint.Id + ":support");
        public (long, long) ReadPeriods() => (100_000, 30_000);
        public void Initialize() { rig.Record(endpoint.Id + ":initialize"); PreparedFormat = rig.NativeFormat; }
        public (uint, long) ReadBufferInfo() => (Capacity, 0);
        public IWasapiPreparationClock OpenClock()
        {
            rig.OnClockOpen(endpoint.Id);
            return rig.MissingClock == endpoint.Id ? null! : new Clock(rig, endpoint.Id);
        }
        public int Start() { rig.Record(endpoint.Id + ":start"); return rig.OnStart(endpoint.Id); }
        public int Stop() { rig.Record(endpoint.Id + ":stop"); return rig.OnStop(endpoint.Id); }
        public void RevalidateFormat(WasapiPcm expected)
        {
            Assert.Equal(rig.NativeFormat, expected);
            rig.Record(endpoint.Id + ":revalidate");
            WasapiCallException.RequireSuccess(rig.OnRevalidate(endpoint.Id), "IAudioClient.IsFormatSupported(revalidate)");
        }
        public uint ReadPadding() => 0;
        public IWasapiCapturePackets OpenCapture()
        {
            rig.Record(endpoint.Id + ":open-packets");
            return new Capture(rig, endpoint.Id);
        }
        public IWasapiRenderPackets OpenRender()
        {
            rig.Record(endpoint.Id + ":open-packets");
            return new Render(rig, endpoint.Id);
        }
        public IDisposable BorrowBusServices() { Assert.False(borrowed); borrowed = true; return new Borrow(this); }
        public void Dispose() { Assert.False(borrowed); rig.Record(endpoint.Id + ":dispose-client"); }

        private sealed class Borrow(Client client) : IDisposable
        {
            public void Dispose() => client.borrowed = false;
        }
    }

    private sealed class Clock(Rig rig, string id) : IWasapiPreparationClock
    {
        public WasapiClockReading Read()
        {
            rig.Record(id + ":clock-read");
            if (id == "game") rig.ClockGroup++;
            rig.OnClockRead(id, rig.ClockGroup);
            return new(0, rig.ClockFrequency, 0, (ulong)(1000 + rig.ClockGroup * 480), (ulong)(rig.ReadReference() - 1));
        }
        public void Dispose()
        {
            rig.Record(id + ":dispose-clock");
            if (rig.FailedRelease == id) throw new InvalidOperationException("Falha de liberação injetada.");
        }
    }

    private sealed class Capture(Rig rig, string id) : IWasapiCapturePackets
    {
        private nint pointer;
        private bool supplied;
        public uint NextPacketSize()
        {
            WasapiCallException.RequireSuccess(rig.CaptureFailure, "IAudioCaptureClient.GetNextPacketSize");
            return supplied ? 0u : 480u;
        }
        public WasapiCaptureBuffer GetBuffer()
        {
            rig.OnCaptureAcquire(id);
            pointer = Marshal.AllocHGlobal(960);
            for (int offset = 0; offset < 960; offset += 2) Marshal.WriteInt16(pointer, offset, (short)rig.Sample);
            supplied = true;
            return new(0, pointer, 480, 0, 0, (ulong)(rig.ReadReference() - 1));
        }
        public int ReleaseBuffer(uint framesRead)
        {
            rig.Record(id + $":capture-release:{framesRead}");
            Marshal.FreeHGlobal(pointer);
            pointer = 0;
            return rig.CaptureReleaseFailure;
        }
        public void Dispose() { Assert.Equal(0, pointer); rig.Record(id + ":dispose-packets"); }
    }

    private sealed class Render(Rig rig, string id) : IWasapiRenderPackets
    {
        private nint pointer;
        public nint GetBuffer(uint frames)
        {
            rig.Record(id + ":get-buffer:" + frames);
            rig.OnRenderAcquire(id, frames);
            return pointer = Marshal.AllocHGlobal(checked((int)frames * 2));
        }
        public int ReleaseBuffer(uint framesWritten, uint flags)
        {
            rig.Record(id + $":release-buffer:{framesWritten}:{flags}");
            if (flags == 0)
            {
                byte[] sample = new byte[2];
                Marshal.Copy(pointer + ((int)framesWritten - 1) * 2, sample, 0, sample.Length);
                rig.OutputSamples.Add(BinaryPrimitives.ReadInt16LittleEndian(sample));
                int peak = 0;
                for (int frame = 0; frame < framesWritten; frame++)
                    peak = Math.Max(peak, Math.Abs((int)Marshal.ReadInt16(pointer, frame * sizeof(short))));
                rig.OutputPeaks.Add(peak);
            }
            Marshal.FreeHGlobal(pointer);
            pointer = 0;
            return rig.OnRelease(id, flags);
        }
        public void Dispose() { Assert.Equal(0, pointer); rig.Record(id + ":dispose-packets"); }
    }
}
