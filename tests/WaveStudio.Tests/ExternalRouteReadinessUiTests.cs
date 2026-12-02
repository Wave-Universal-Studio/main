using WaveStudio.Audio;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

public sealed class ExternalRouteReadinessUiTests
{
    [Fact]
    public Task ShowsRealChoicesAndKeepsLivePlaybackOffUntilEffectsAreLoaded() => PreferencesUiTests.OnSta(async () =>
    {
        var inventory = ExternalRouteReadinessTests.Fixture();
        int queries = 0;
        var service = new ExternalRouteReadinessService(_ =>
        {
            queries++;
            return Task.FromResult(inventory);
        }, ExternalRouteReadinessTests.Probe);
        using var panel = new ExternalRouteReadinessPanel(service);
        using var host = Show(panel);
        panel.SetActive(true);
        await PreferencesUiTests.PumpUntilAsync(() => Choices(panel, ExternalRouteText.Headset).Items.Count > 1);
        SelectSingleCable(panel);
        await PreferencesUiTests.PumpUntilAsync(() => Status(panel, ExternalRouteText.Browser).Text.Contains(ExternalRouteText.FlowConfirmed));
        Assert.Equal(2, queries);
        Assert.Contains(ExternalRouteText.ProofPending, PreferencesUiTests.Descendants(panel).OfType<Label>().Select(x => x.Text));
        Assert.Contains(PreferencesUiTests.Descendants(panel).OfType<Label>(), x => x.Text.Contains(ExternalRouteText.DualNotDetected));
        Assert.Contains(PreferencesUiTests.Descendants(panel).OfType<Label>(), x => x.Text.Contains(ExternalRouteText.SeparateCode10));
        var instructions = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<TextBox>().Where(x => x.Multiline));
        Assert.True(instructions.ReadOnly);
        Assert.Contains("quietude", instructions.Text);
        Assert.Contains("https://obsproject.com/", instructions.Text);
        Assert.False(PersonalButton(panel, "LiveStart").Enabled);
        Assert.False(PersonalButton(panel, "LiveStop").Enabled);
        Assert.True(PersonalButton(panel, "ProcessCheck").Enabled);
        Assert.Contains(PreferencesUiTests.Descendants(panel).OfType<Button>(), x => x.Text == ExternalRouteText.RefreshButton);
        Assert.All(PreferencesUiTests.Descendants(panel).OfType<ComboBox>(), x => Assert.False(string.IsNullOrWhiteSpace(x.AccessibleName)));

        using var newPanel = new ExternalRouteReadinessPanel(service);
        Assert.Empty(Choices(newPanel, ExternalRouteText.Headset).Items);
        await panel.StopAsync();
    });

    [Fact]
    public Task HotplugCancelsTheOldQueryAndKeepsTheMissingSelectionInsteadOfFallingBack() => PreferencesUiTests.OnSta(async () =>
    {
        var available = ExternalRouteReadinessTests.Fixture();
        var missing = available with { Endpoints = available.Endpoints.Where(p => p.Device.Id != "headset").ToArray() };
        var pending = new TaskCompletionSource<RouteInventory>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken oldToken = default;
        int calls = 0;
        var service = new ExternalRouteReadinessService(token => ++calls switch
        {
            1 => Task.FromResult(available),
            2 => Hold(token),
            _ => Task.FromResult(missing)
        }, ExternalRouteReadinessTests.Probe);
        Task<RouteInventory> Hold(CancellationToken token)
        {
            oldToken = token;
            return pending.Task;
        }
        using var panel = new ExternalRouteReadinessPanel(service);
        using var host = Show(panel);
        panel.SetActive(true);
        await PreferencesUiTests.PumpUntilAsync(() => Choices(panel, ExternalRouteText.Headset).Items.Count > 1);
        SelectSingleCable(panel);
        await PreferencesUiTests.PumpUntilAsync(() => calls == 2);
        panel.InvalidateInventory();
        Assert.True(oldToken.IsCancellationRequested);
        pending.SetResult(available);
        await PreferencesUiTests.PumpUntilAsync(() => calls == 3 &&
            Status(panel, ExternalRouteText.Browser).Text.Contains(ExternalRouteText.Missing));
        Assert.Contains(ExternalRouteText.PreviousUnavailable, Choices(panel, ExternalRouteText.Headset).Text);
        await panel.StopAsync();
    });

    [Fact]
    public Task StopCancelsAndAwaitsAnActiveQueryWithoutPublishingLateResults() => PreferencesUiTests.OnSta(async () =>
    {
        var pending = new TaskCompletionSource<RouteInventory>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken queryToken = default;
        var service = new ExternalRouteReadinessService(token =>
        {
            queryToken = token;
            return pending.Task;
        }, ExternalRouteReadinessTests.Probe);
        using var panel = new ExternalRouteReadinessPanel(service);
        using var host = Show(panel);
        panel.SetActive(true);
        await PreferencesUiTests.PumpUntilAsync(() => queryToken.CanBeCanceled);
        var stop = panel.StopAsync();
        Assert.True(queryToken.IsCancellationRequested);
        Assert.False(stop.IsCompleted);
        pending.SetResult(ExternalRouteReadinessTests.Fixture());
        await stop;
        Assert.Empty(Choices(panel, ExternalRouteText.Headset).Items);
        Assert.All(PreferencesUiTests.Descendants(panel).OfType<Button>(), button => Assert.False(button.Enabled));
    });

    [Fact]
    public Task ExposesAbChoicesOnlyWhenBothRealPairsArePresent() => PreferencesUiTests.OnSta(async () =>
    {
        var service = ExternalRouteReadinessTests.Service(ExternalRouteReadinessTests.WithDualCable(distinct: true));
        using var panel = new ExternalRouteReadinessPanel(service);
        using var host = Show(panel);
        panel.SetActive(true);
        var mode = Choices(panel, ExternalRouteText.Mode);
        await PreferencesUiTests.PumpUntilAsync(() => mode.Items.Contains(ExternalRouteText.DualMode));
        mode.SelectedIndex = 1;
        await PreferencesUiTests.PumpUntilAsync(() => Choices(panel, ExternalRouteText.MicCapture).Items.Count == 2);
        var guide = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<TextBox>().Where(x => x.Multiline));
        Assert.Contains("cabo A → DSP → headset", guide.Text);
        Assert.Contains("cabo B → fonte do OBS", guide.Text);
        Assert.Equal(0, Choices(panel, ExternalRouteText.BrowserCapture).SelectedIndex);
        await panel.StopAsync();
    });

    [Fact]
    public Task PersonalChecksUseTheExplicitCableAndOnlyPrepareOnItsOwnCommand() => PreferencesUiTests.OnSta(async () =>
    {
        var calls = new List<(NativeBusRouteRequest Route, bool Prepare)>();
        using var panel = new ExternalRouteReadinessPanel(ExternalRouteReadinessTests.Service(ExternalRouteReadinessTests.Fixture()),
            (route, current, _, _, prepare) =>
            {
                Assert.True(current(route.Generation));
                calls.Add((route, prepare));
                return Task.FromResult(new NativeBusReadiness(route.Generation,
                    prepare ? NativeBusReadinessStatus.Prepared : NativeBusReadinessStatus.Compatible));
            });
        using var host = Show(panel);
        var check = PersonalButton(panel, "Check");
        var prepare = PersonalButton(panel, "Prepare");
        Assert.False(check.Enabled);
        Assert.False(prepare.Enabled);
        await ShowValidPersonalSelection(panel);
        Assert.Empty(calls);
        check.PerformClick();
        Assert.Contains(StudioStrings.Get("PersonalReadiness.Compatible"), PersonalStatus(panel).Text);
        prepare.PerformClick();
        Assert.Contains(StudioStrings.Get("PersonalReadiness.Prepared"), PersonalStatus(panel).Text);
        Assert.Equal(new[] { false, true }, calls.Select(item => item.Prepare));
        Assert.All(calls, item =>
        {
            Assert.Equal("single-extra", item.Route.CableRender);
            Assert.Equal("single-out", item.Route.CableCapture);
            Assert.Equal("headset", item.Route.Headset);
        });
        Assert.True(calls[1].Route.Generation > calls[0].Route.Generation);
        await panel.StopAsync();
    });

    [Fact]
    public Task SelectionInvalidationDiscardsStaleSuccessAndWaitsForTheOldOwner() => PreferencesUiTests.OnSta(async () =>
    {
        var finish = new TaskCompletionSource<NativeBusReadiness>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        Func<long, bool> isCurrent = _ => false;
        long engineGeneration = 0;
        using var panel = new ExternalRouteReadinessPanel(ExternalRouteReadinessTests.Service(ExternalRouteReadinessTests.Fixture()),
            (route, current, _, ct, _) =>
            {
                token = ct;
                isCurrent = current;
                engineGeneration = route.Generation;
                return Task.FromResult(new NativeBusReadiness(route.Generation, NativeBusReadinessStatus.DeadlinePending,
                    Completion: finish.Task));
            });
        using var host = Show(panel);
        await ShowValidPersonalSelection(panel);
        var prepare = PersonalButton(panel, "Prepare");
        prepare.PerformClick();
        Assert.True(isCurrent(engineGeneration));
        Assert.Contains(StudioStrings.Get("PersonalReadiness.DeadlinePending"), PersonalStatus(panel).Text);
        panel.InvalidateInventory();
        Assert.True(token.IsCancellationRequested);
        Assert.False(isCurrent(engineGeneration));
        Assert.False(prepare.Enabled);
        finish.SetResult(new(engineGeneration, NativeBusReadinessStatus.Prepared));
        await PreferencesUiTests.PumpUntilAsync(() => prepare.Enabled);
        Assert.DoesNotContain(StudioStrings.Get("PersonalReadiness.Prepared"), PersonalStatus(panel).Text);
        await panel.StopAsync();
    });

    [Fact]
    public Task PersonalCancellationPreservesQuarantineAcrossInventoryRefresh() => PreferencesUiTests.OnSta(async () =>
    {
        var finish = new TaskCompletionSource<NativeBusReadiness>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        long engineGeneration = 0;
        using var panel = new ExternalRouteReadinessPanel(ExternalRouteReadinessTests.Service(ExternalRouteReadinessTests.Fixture()),
            (route, _, _, ct, _) =>
            {
                token = ct;
                engineGeneration = route.Generation;
                return Task.FromResult(new NativeBusReadiness(route.Generation, NativeBusReadinessStatus.CancellationPending,
                    Completion: finish.Task));
            });
        using var host = Show(panel);
        await ShowValidPersonalSelection(panel);
        PersonalButton(panel, "Prepare").PerformClick();
        PersonalButton(panel, "Cancel").PerformClick();
        Assert.True(token.IsCancellationRequested);
        Assert.False(PersonalButton(panel, "Prepare").Enabled);
        finish.SetResult(new(engineGeneration, NativeBusReadinessStatus.CleanupUncertain));
        await PreferencesUiTests.PumpUntilAsync(() => PersonalStatus(panel).Text.Contains(StudioStrings.Get("PersonalReadiness.CleanupUncertain")));
        panel.InvalidateInventory();
        Assert.Contains(StudioStrings.Get("PersonalReadiness.CleanupUncertain"), PersonalStatus(panel).Text);
        Assert.False(PersonalButton(panel, "Check").Enabled);
        await panel.StopAsync();
    });

    [Fact]
    public Task ClosingCancelsPersonalAndAwaitsTheNativeCompletion() => PreferencesUiTests.OnSta(async () =>
    {
        var finish = new TaskCompletionSource<NativeBusReadiness>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        long engineGeneration = 0;
        using var panel = new ExternalRouteReadinessPanel(ExternalRouteReadinessTests.Service(ExternalRouteReadinessTests.Fixture()),
            (route, _, _, ct, _) =>
            {
                token = ct;
                engineGeneration = route.Generation;
                return Task.FromResult(new NativeBusReadiness(route.Generation, NativeBusReadinessStatus.DeadlinePending,
                    Completion: finish.Task));
            });
        using var host = Show(panel);
        await ShowValidPersonalSelection(panel);
        PersonalButton(panel, "Prepare").PerformClick();
        var stopping = panel.StopAsync();
        Assert.True(token.IsCancellationRequested);
        Assert.False(stopping.IsCompleted);
        finish.SetResult(new(engineGeneration, NativeBusReadinessStatus.Canceled));
        await stopping;
        Assert.All(PreferencesUiTests.Descendants(panel).OfType<Button>(), button => Assert.False(button.Enabled));
    });

    private static async Task ShowValidPersonalSelection(ExternalRouteReadinessPanel panel)
    {
        panel.SetActive(true);
        await PreferencesUiTests.PumpUntilAsync(() => Choices(panel, ExternalRouteText.Headset).Items.Count > 1);
        SelectSingleCable(panel);
        await PreferencesUiTests.PumpUntilAsync(() => PersonalButton(panel, "Check").Enabled);
    }

    private static Button PersonalButton(Control panel, string key) => PreferencesUiTests.Descendants(panel).OfType<Button>()
        .Single(button => button.Text == StudioStrings.Get("PersonalReadiness." + key));

    private static Label PersonalStatus(Control panel) => Status(panel, StudioStrings.Get("PersonalReadiness.Status"));

    private static Form Show(Control panel)
    {
        var host = new Form { ClientSize = new Size(900, 620), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        host.Show();
        return host;
    }

    private static void SelectSingleCable(Control panel)
    {
        Choices(panel, ExternalRouteText.SingleRender).SelectedIndex = 1;
        Choices(panel, ExternalRouteText.SingleCapture).SelectedIndex = 1;
        Choices(panel, ExternalRouteText.Headset).SelectedIndex = 1;
        Choices(panel, ExternalRouteText.Mic).SelectedIndex = 1;
    }

    private static ComboBox Choices(Control panel, string name) =>
        PreferencesUiTests.Descendants(panel).OfType<ComboBox>().Single(c => c.AccessibleName == name);

    private static Label Status(Control panel, string name) =>
        PreferencesUiTests.Descendants(panel).OfType<Label>().Single(c => c.AccessibleName == name);
}
