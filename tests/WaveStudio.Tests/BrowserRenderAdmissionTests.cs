using System.Diagnostics;
using WaveStudio.Audio.Engine;
using Xunit;

namespace WaveStudio.Tests;

public sealed class BrowserRenderAdmissionTests
{
    private static readonly NativeCableIsolation Cable = new(["entrada", "entrada-16ch"], ["entrada", "entrada-16ch", "saida"]);

    [Fact]
    public void ConfirmsOnlyTheAuthorizedBrowserAndExactPin()
    {
        Assert.Equal(BrowserRenderStatus.Confirmed, Observe(new("entrada", 42), new("headset", 60)));
        Assert.Equal(BrowserRenderStatus.BrowserAbsent, Observe());
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin, Observe(new ActiveEndpointSession("headset", 42)));
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin, Observe(new("entrada", 42), new("entrada-16ch", 42)));
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin, Observe(new("entrada", 42), new("hdmi", 42)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new("entrada", 42), new("entrada-16ch", 60)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new("entrada", 42), new("entrada", null)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new ActiveEndpointSession("entrada", 60)));
        Assert.Equal(BrowserRenderStatus.Unavailable, Observe(new("entrada", 42), new("headset", null)));
        Assert.Equal(BrowserRenderStatus.Unavailable, Observe(new("entrada", 42), new("headset", 43)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new("entrada", 42), new("entrada-16ch", null, SystemSounds: true)));
        Assert.Equal(BrowserRenderStatus.Confirmed, Observe(new("entrada", 42), new("headset", null, SystemSounds: true)));
    }

    [Fact]
    public void RequiresLiveAncestryAndTheOriginalRootStartTime()
    {
        var parents = new Dictionary<uint, uint> { [42] = 1, [43] = 42, [44] = 43, [60] = 1, [65] = 66, [66] = 65 };
        var starts = new Dictionary<uint, long> { [42] = 100, [43] = 110, [44] = 120, [60] = 105, [65] = 111, [66] = 112 };
        long? ReadStart(uint pid) => starts.TryGetValue(pid, out long start) ? start : null;

        Assert.True(NativeBrowserProcessTree.BelongsTo(42, 100, 42, 130, parents, ReadStart));
        Assert.True(NativeBrowserProcessTree.BelongsTo(42, 100, 44, 130, parents, ReadStart));
        Assert.False(NativeBrowserProcessTree.BelongsTo(42, 100, 60, 130, parents, ReadStart));
        Assert.False(NativeBrowserProcessTree.BelongsTo(42, 100, 65, 130, parents, ReadStart));
        Assert.False(NativeBrowserProcessTree.BelongsTo(42, 100, 44, 115, parents, ReadStart));
        starts[43] = 125;
        Assert.False(NativeBrowserProcessTree.BelongsTo(42, 100, 44, 130, parents, ReadStart));
        Assert.False(NativeBrowserProcessTree.BelongsTo(42, 99, 43, 130, parents, ReadStart));
    }

    [Fact]
    public void IdentifiesDescendantWithDifferentExecutableBeforeConsideringName()
    {
        var parents = new Dictionary<uint, uint> { [42] = 1, [43] = 42, [60] = 1, [70] = 1 };
        var names = new Dictionary<uint, string> { [42] = "browser.exe", [43] = "utility.exe", [60] = "browser.exe", [70] = "player.exe" };
        var starts = new Dictionary<uint, long> { [42] = 100, [43] = 110, [60] = 110, [70] = 110 };
        bool? Find(uint pid) => NativeBrowserProcessTree.Classify(42, 100, pid, 120, parents, names,
            id => starts.TryGetValue(id, out long start) ? start : null);

        Assert.True(Find(43));
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin,
            Cable.EvaluateBrowserRender("entrada", Find, [new("entrada", 42), new("headset", 43)]));
        Assert.Null(Find(60));
        Assert.False(Find(70));
        starts[43] = 90;
        Assert.Null(Find(43));
    }

    [Fact]
    public void BrowserAcceptanceRequiresFreshCompletedSampleAndTerminalConfirmation()
    {
        long tick = Stopwatch.Frequency;
        long start = 2 * tick, end = 4 * tick;
        var stale = new NativeSingleCableProofTests.BrowserSample(3 * tick, 3 * tick);
        var fresh = new NativeSingleCableProofTests.BrowserSample(end - tick / 4, end - tick / 8);
        var completedLate = new NativeSingleCableProofTests.BrowserSample(end - tick / 8, end + tick / 8);
        var age = NativeSingleCableProofTests.LastBrowserSampleAge(start, end, [stale, fresh, completedLate]);

        Assert.Equal(TimeSpan.FromMilliseconds(250), age);
        Assert.True(NativeSingleCableProofTests.BrowserRouteConfirmed(age, null, BrowserRenderStatus.Confirmed));
        Assert.False(NativeSingleCableProofTests.BrowserRouteConfirmed(age, BrowserRenderStatus.Unavailable, BrowserRenderStatus.Confirmed));
        Assert.False(NativeSingleCableProofTests.BrowserRouteConfirmed(age, null, BrowserRenderStatus.BrowserAbsent));
        Assert.False(NativeSingleCableProofTests.BrowserRouteConfirmed(null, null, BrowserRenderStatus.Confirmed));
        Assert.False(NativeSingleCableProofTests.BrowserRouteConfirmed(
            NativeSingleCableProofTests.LastBrowserSampleAge(start, end, [stale, completedLate]), null, BrowserRenderStatus.Confirmed));
        Assert.Null(NativeSingleCableProofTests.LastBrowserSampleAge(start, end, [completedLate]));
    }

    [Fact]
    public void QuietAndMicrophoneRequireAnUnambiguousProducerOnTheExactPin()
    {
        Assert.True(NativeCableIsolation.OnlyExpectedProducer([], null, null));
        Assert.True(NativeCableIsolation.OnlyExpectedProducer([new("entrada", 42)], 42, "entrada"));
        Assert.False(NativeCableIsolation.OnlyExpectedProducer([new("entrada", 42)], null, null));
        Assert.False(NativeCableIsolation.OnlyExpectedProducer([new("entrada", null)], 42, "entrada"));
        Assert.False(NativeCableIsolation.OnlyExpectedProducer([new("entrada-16ch", 42)], 42, "entrada"));
        Assert.False(NativeCableIsolation.OnlyExpectedProducer([new("entrada", 42, SystemSounds: true)], 42, "entrada"));
    }

    private static BrowserRenderStatus Observe(params ActiveEndpointSession[] sessions) =>
        Cable.EvaluateBrowserRender("entrada", pid => pid == 42 ? true : pid == 43 ? null : false, sessions);
}
