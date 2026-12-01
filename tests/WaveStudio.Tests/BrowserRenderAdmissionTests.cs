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
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin, Observe(new ActiveRenderSession("headset", 42)));
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin, Observe(new("entrada", 42), new("entrada-16ch", 42)));
        Assert.Equal(BrowserRenderStatus.BrowserOutsideSelectedPin, Observe(new("entrada", 42), new("hdmi", 42)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new("entrada", 42), new("entrada-16ch", 60)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new("entrada", 42), new("entrada", null)));
        Assert.Equal(BrowserRenderStatus.ConcurrentCableProducer, Observe(new ActiveRenderSession("entrada", 60)));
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

    private static BrowserRenderStatus Observe(params ActiveRenderSession[] sessions) =>
        Cable.EvaluateBrowserRender("entrada", pid => pid == 42 ? true : pid == 43 ? null : false, sessions);
}
