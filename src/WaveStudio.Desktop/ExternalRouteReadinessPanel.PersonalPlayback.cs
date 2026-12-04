using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;

namespace WaveStudio.Desktop;

internal sealed partial class ExternalRouteReadinessPanel
{
    private readonly Button startLive = NewPersonalButton("LiveStart");
    private readonly Button stopLive = NewPersonalButton("LiveStop");
    private readonly CheckBox bypassLive = new() { AutoSize = true, Checked = true, Text = PersonalText("LiveBypass") };
    private readonly ComboBox liveMode = NewChoice(PersonalText("LiveMode"));
    private readonly Label liveStatus = NewLabel(PersonalText("LiveReady"));
    private readonly System.Windows.Forms.Timer liveTimer = new() { Interval = 250 };
    private GraphicEqualizerSettings? savedGraphic;
    private PreviewEffectsSettings? savedAdvanced;
    private PersonalMonitorControls? liveControls;
    private CancellationTokenSource? liveCancellation;
    private Task liveOperation = Task.CompletedTask;
    private PersonalMonitorResult? liveResult;
    private bool liveBindingsReady;

    private Control BuildPersonalPlayback()
    {
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Top };
        layout.SuspendLayout();
        var controls = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        liveMode.Items.AddRange([PersonalText("LiveGraphic"), PersonalText("LiveParametric")]);
        liveMode.SelectedIndex = 0;
        controls.Controls.AddRange([startLive, stopLive, liveMode, bypassLive]);
        layout.Controls.Add(NewLabel(PersonalText("LiveExplanation")), 0, 0);
        layout.Controls.Add(controls, 0, 1);
        layout.Controls.Add(liveStatus, 0, 2);
        startLive.Click += (_, _) => StartPersonalPlayback();
        stopLive.Click += (_, _) => StopPersonalPlayback();
        liveMode.SelectedIndexChanged += (_, _) => ApplyPersonalEffects();
        bypassLive.CheckedChanged += (_, _) => ApplyPersonalEffects();
        liveTimer.Tick += (_, _) => UpdatePersonalPlayback();
        layout.ResumeLayout(true);
        return layout;
    }

    internal void SetPersonalEffects(GraphicEqualizerSettings graphic, PreviewEffectsSettings advanced)
    {
        savedGraphic = graphic;
        savedAdvanced = advanced;
        liveBindingsReady = true;
        ApplyPersonalEffects();
        UpdatePersonalPlayback();
    }

    private PersonalPlaybackEffects PersonalEffects()
    {
        bool graphic = liveMode.SelectedIndex == 0;
        var advanced = savedAdvanced;
        if (graphic && advanced is not null) advanced = advanced with { Equalizer = ParametricEqualizerSettings.Off };
        return new(graphic ? savedGraphic : null, advanced, bypassLive.Checked);
    }

    private void ApplyPersonalEffects() => liveControls?.SetEffects(PersonalEffects());

    internal void RevokePersonalPlaybackOnDeviceChange() => Volatile.Read(ref liveControls)?.Revoke();

    private bool CanStartPlayback => active && personalSelectionConfirmed && personalRequest is null &&
        liveCancellation is null && processProbeCancellation is null && liveBindingsReady && !stopped && !personalQuarantined;

    private void StartPersonalPlayback()
    {
        if (!CanStartPlayback ||
            selection is not { Mode: RouteMode.Single, BrowserRender: { } render, BrowserCapture: { } capture, Headset: { } headset })
            return;

        var answer = MessageBox.Show(this, PersonalText("LiveConsent"), PersonalText("LiveStart"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes || !CanStartPlayback ||
            selection.BrowserRender != render || selection.BrowserCapture != capture || selection.Headset != headset) return;

        var request = new NativeBusRouteRequest(TransportActivityGuard.Shared.AllocateOwnedBusGeneration(), render, capture, headset);
        var cancellation = new CancellationTokenSource();
        var controls = new PersonalMonitorControls(PersonalEffects());
        Volatile.Write(ref liveControls, controls);
        liveCancellation = cancellation;
        liveResult = null;
        liveTimer.Start();
        UpdatePersonalSection();
        liveOperation = RunPersonalPlaybackAsync(request, controls, cancellation);
    }

    private async Task RunPersonalPlaybackAsync(NativeBusRouteRequest request, PersonalMonitorControls controls,
        CancellationTokenSource stop)
    {
        try
        {
            var service = new PersonalAggregateRouteService(this.service);
            liveResult = await service.RunAsync(request, controls, aggregateConfirmed: true, stop.Token);
            if (liveResult == PersonalMonitorResult.CleanupUncertain) personalQuarantined = true;
        }
        finally
        {
            Volatile.Write(ref liveControls, null);
            liveCancellation = null;
            stop.Dispose();
            if (!IsDisposed) { liveTimer.Stop(); UpdatePersonalSection(); }
        }
    }

    private void StopPersonalPlayback()
    {
        RevokePersonalPlaybackOnDeviceChange();
        liveCancellation?.Cancel();
    }

    private void UpdatePersonalPlayback()
    {
        if (IsDisposed) return;
        startLive.Enabled = CanStartPlayback;
        stopLive.Enabled = liveCancellation is { IsCancellationRequested: false };
        liveMode.Enabled = bypassLive.Enabled = liveBindingsReady && !stopped && !personalQuarantined;
        string key = liveCancellation?.IsCancellationRequested == true ? "LiveStopping" :
            liveControls?.IsPlaying == true ? "LivePlaying" :
            liveCancellation is not null ? "LiveChecking" :
            liveResult is { } result ? "Live" + result : "LiveReady";
        ShowStatus(liveStatus, PersonalText(key));
    }
}
