using System.Buffers.Binary;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed class PersonalAggregatePlaybackTests
{
    private static readonly NativeBusRouteRequest Selected = new(1, "single-in", "single-out", "headset");

    [Fact]
    public void DedicatedPairRejectsTheAlternatePinIfItBecomesDefault()
    {
        var available = ExternalRouteReadinessTests.Fixture();
        Assert.True(PersonalAggregateIdentity.TryCreate(Selected, available, out var identity));
        var alternate = available.Endpoints.First(p => p.Kind == RouteEndpointKind.Single &&
            p.Device.Direction == EndpointDirection.Playback && p.Device.Id != Selected.CableRender).Device.Id;
        var changed = available with { WindowsDefaults = available.WindowsDefaults.Select((id, index) => index == 2 ? alternate : id).ToArray() };
        Assert.False(identity.Matches(changed));
        Assert.False(PersonalAggregateIdentity.TryCreate(Selected, changed, out _));
    }

    [Fact]
    public void ExpiredEvidenceCannotRearmTheSameGeneration()
    {
        var time = new FakeTime();
        var controls = new PersonalMonitorControls(PersonalPlaybackEffects.Off, time);
        Assert.False(controls.IsAuthorized);
        long began = controls.BeginObservation();
        time.Advance(TimeSpan.FromMilliseconds(700));
        Assert.True(controls.Confirm(began));
        time.Advance(TimeSpan.FromMilliseconds(1300));
        Assert.False(controls.IsAuthorized);
        Assert.False(controls.Confirm(controls.BeginObservation()));
    }

    [Fact]
    public async Task ContinuousPersonalProcessesPcmAndStopsWithoutPublishingTheRevokedBuffer()
    {
        using var rig = new WasapiDriftTests.VirtualRig(48000, 48000, 0, 0);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var time = new FakeTime();
        var eq = new GraphicEqualizerSettings(true, new double[10], -12);
        var controls = new PersonalMonitorControls(new(eq, null, false), time);
        Assert.True(controls.Confirm(controls.BeginObservation()));
        var guard = new TransportActivityGuard();
        var route = rig.Route;
        var format = route.Playback.Mix!;
        controls.Bind(format);
        var consent = WasapiAudibleConsent.Confirm(route, true, true, cancel.Token);
        await using var session = new WasapiSessionCore(route, guard, rig.Calls.Open, simulation: rig.NominalPacing(),
            nominal: new(new(format), consent, personal: controls));

        bool revokeNext = false, revoked = false;
        int rendered = 0, silentAtRevocation = 0;
        float peak = 0;
        rig.Calls.Output.OnStep = step =>
        {
            if (step != "GetRender" || !revokeNext || revoked) return;
            revoked = true;
            controls.Revoke();
        };
        rig.Calls.Output.OnRenderSubmitted = (frames, flags) =>
        {
            if (revoked)
            {
                Assert.Equal(2u, flags);
                silentAtRevocation++;
                return;
            }
            if (flags != 0) return;
            rendered += (int)frames;
            for (int frame = 0; frame < frames; frame++)
            {
                float sample = BinaryPrimitives.ReadSingleLittleEndian(rig.Calls.Output.Data.AsSpan(frame * format.BlockAlign));
                peak = Math.Max(peak, Math.Abs(sample));
            }
        };

        var run = session.RunPersonalAsync(cancel.Token);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
        wait.CancelAfter(TimeSpan.FromSeconds(5));
        while (!session.NominalRunning && !run.IsCompleted) await Task.Delay(1, wait.Token);
        for (int cycle = 1; cycle <= 610 && !run.IsCompleted; cycle++)
        {
            time.Advance(TimeSpan.FromMilliseconds(10));
            if (cycle % 25 == 0) Assert.True(controls.Confirm(controls.BeginObservation()));
            revokeNext = cycle == 610;
            rig.Advance(cycle, run);
            session.StepNominal();
        }

        var snapshot = await run.WaitAsync(TimeSpan.FromSeconds(5), cancel.Token);
        Assert.Equal("Personal/AuthorizationLost", snapshot.Failure);
        Assert.True(snapshot.Completed);
        Assert.False(snapshot.ResourcesRetained);
        Assert.True(snapshot.FifoCapacityFrames > 0);
        Assert.True(rendered > 48000 * 5);
        Assert.InRange(peak, .0005f, .013f);
        Assert.Equal(1, silentAtRevocation);
    }

    private sealed class FakeTime : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Volatile.Read(ref ticks);
        internal void Advance(TimeSpan time) => Interlocked.Add(ref ticks, time.Ticks);
    }
}
