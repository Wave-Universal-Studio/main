using System.Globalization;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Recording;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// Tela de gravação (F11-I1). O microfone e a escolha do arquivo são simulados.
[Collection("MainForm UI")]
public sealed class RecordingUiTests
{
    [Fact]
    public Task RecordingStartsOnlyOnClickWithAChosenFileAndStopSaves() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "voz.wav");
        string? choice = null;
        int asked = 0;
        var backend = new MicrophoneTestTests.FakeBackend();
        using var panel = new RecordingPanel(new MicrophoneRecordingSession(backend, new TransportActivityGuard()),
            new((_, _) => { asked++; return choice; }));
        var changes = new List<bool>();
        panel.ActiveChanged += changes.Add;
        using var host = Host(panel, 700);
        var start = Find<Button>(panel, "RecordingStart");
        var stop = Find<Button>(panel, "RecordingStop");
        var status = Find<Label>(panel, "RecordingStatus");
        Assert.False(start.Enabled); // Sem microfone.

        panel.SelectDevice(Input("mic"));
        await PreferencesUiTests.PumpUntilAsync(() => start.Enabled);
        Assert.Equal((0, 0), (asked, backend.Calls.Count));

        start.PerformClick(); // Desistiu no diálogo.
        Assert.Equal(1, asked);
        choice = Path.Combine(directory.Path, "voz.mp3");
        start.PerformClick();
        Assert.Equal(StudioStrings.Get("Soundboard.SaveNeedsWav"), status.Text);
        Assert.Empty(backend.Calls);

        choice = path;
        start.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => stop.Enabled);
        Assert.Equal("mic", Assert.Single(backend.Calls).Id);
        Assert.Equal(StudioStrings.Format("Recording.Recording", "voz.wav"), status.Text);
        Assert.Equal(new[] { true }, changes);
        backend.Capture.Emit(400);
        var pause = Find<Button>(panel, "RecordingPause");
        pause.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => pause.Text == StudioStrings.Get("Recording.Resume") && pause.Enabled);
        backend.Capture.Emit(400);
        pause.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => pause.Text == StudioStrings.Get("Recording.Pause") && stop.Enabled);

        stop.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => start.Enabled);
        Assert.Equal(444, new FileInfo(path).Length);
        Assert.Equal(StudioStrings.Format("Recording.Saved", path), status.Text);
        Assert.Equal(new[] { true, false }, changes);
        await panel.StopAsync();
    });

    [Fact]
    public Task MicrophoneChangedInsideTheDialogStartsNothing() => PreferencesUiTests.OnSta(async () =>
    {
        var backend = new MicrophoneTestTests.FakeBackend();
        RecordingPanel? created = null;
        using var panel = new RecordingPanel(new MicrophoneRecordingSession(backend, new TransportActivityGuard()),
            new((_, _) => { created!.SelectDevice(Input("other")); return "voz.wav"; }));
        created = panel;
        using var host = Host(panel, 700);
        panel.SelectDevice(Input("mic"));
        var start = Find<Button>(panel, "RecordingStart");
        await PreferencesUiTests.PumpUntilAsync(() => start.Enabled);

        start.PerformClick();

        await PreferencesUiTests.PumpUntilAsync(() => start.Enabled);
        Assert.Equal(StudioStrings.Get("Recording.SelectionChanged"), Find<Label>(panel, "RecordingStatus").Text);
        Assert.Empty(backend.Calls);
        await panel.StopAsync();
    });

    [Fact]
    public Task VoiceEffectsAreOptionalAndAskForNoFileWhenNoneIsActive() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        int asked = 0;
        var settings = MicrophoneVoiceChainSettings.Off;
        var backend = new MicrophoneTestTests.FakeBackend();
        using var panel = new RecordingPanel(new MicrophoneRecordingSession(backend, new TransportActivityGuard()),
            new((_, _) => { asked++; return Path.Combine(directory.Path, "voz.wav"); }), () => settings);
        using var host = Host(panel, 700);
        var start = Find<Button>(panel, "RecordingStart");
        var apply = Find<CheckBox>(panel, "RecordingApplyVoice");
        var status = Find<Label>(panel, "RecordingStatus");
        panel.SelectDevice(Input("mic"));
        await PreferencesUiTests.PumpUntilAsync(() => start.Enabled);
        Assert.False(apply.Checked);

        apply.Checked = true;
        start.PerformClick();
        Assert.Equal(StudioStrings.Get("Recording.VoiceInactive"), status.Text);
        Assert.Equal(0, asked);
        Assert.Empty(backend.Calls);

        settings = new MicrophoneVoiceChainSettings(bypass: false, effect: VoiceEffectPreset.Robot);
        start.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "RecordingStop").Enabled);
        Assert.Equal(StudioStrings.Format("Recording.RecordingWithVoice", "voz.wav"), status.Text);
        Assert.False(apply.Enabled); // Não muda no meio da gravação.
        await panel.StopAsync();
    });

    [Fact]
    public Task SavedAndAddedRecordingsAreListedAndPlayOnlyOnClick() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        string saved = Path.Combine(directory.Path, "voz.wav");
        string? existing = null;
        var backend = new MicrophoneTestTests.FakeBackend();
        backend.Capture.Format = new NAudio.Wave.WaveFormat(48000, 16, 1);
        using var panel = new RecordingPanel(new MicrophoneRecordingSession(backend, new TransportActivityGuard()),
            new((_, _) => saved, _ => existing));
        using var host = Host(panel, 700);
        var start = Find<Button>(panel, "RecordingStart");
        var stop = Find<Button>(panel, "RecordingStop");
        var play = Find<Button>(panel, "RecordingPlay");
        var stopPlay = Find<Button>(panel, "RecordingStopPlay");
        var add = Find<Button>(panel, "RecordingAddFile");
        var list = Find<ListBox>(panel, "RecordingList");
        panel.SelectDevice(Input("mic"));
        panel.SelectOutput(Output("fones"));
        await PreferencesUiTests.PumpUntilAsync(() => start.Enabled);
        Assert.False(play.Enabled);
        Assert.Empty(list.Items);

        start.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => stop.Enabled);
        backend.Capture.Emit(400);
        stop.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => play.Enabled && start.Enabled);
        Assert.Equal("voz.wav", Assert.Single(list.Items.Cast<object>()).ToString());
        Assert.Equal(saved, Find<Label>(panel, "RecordingSelected").Text);
        Assert.Single(backend.Calls); // Gravar não toca nada sozinho.

        play.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => stopPlay.Enabled);
        Assert.Equal(("playback", "fones"), (backend.Calls.Last().Operation, backend.Calls.Last().Id));
        Assert.False(start.Enabled); // Não grava enquanto toca.
        Assert.False(play.Enabled);
        stopPlay.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => play.Enabled && start.Enabled);
        Assert.Equal(StudioStrings.Get("Recording.PlayStopped"), Find<Label>(panel, "RecordingPlayStatus").Text);

        // Invalidação (catálogo ou energia) para o som; a mesma saída volta a valer depois.
        play.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => stopPlay.Enabled);
        await panel.InvalidatePlaybackAsync();
        await PreferencesUiTests.PumpUntilAsync(() => !stopPlay.Enabled && start.Enabled);
        Assert.False(play.Enabled);
        panel.SelectOutput(Output("fones"));
        await PreferencesUiTests.PumpUntilAsync(() => play.Enabled);

        existing = Path.Combine(directory.Path, "antigo.wav"); // Não precisa existir para entrar na lista.
        add.PerformClick();
        existing = saved.ToUpperInvariant(); // O mesmo arquivo não repete; só volta para o topo.
        add.PerformClick();
        Assert.Equal(new[] { "VOZ.WAV", "antigo.wav" }, list.Items.Cast<object>().Select(item => item.ToString()));
        Assert.Equal(3, backend.Calls.Count); // Adicionar não toca.
        await panel.StopAsync();
    });

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    public Task ControlsFitTheMinimumWidth(string culture) => PreferencesUiTests.OnSta(async () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture); // Vale só para a thread deste teste.
        using var panel = new RecordingPanel(
            new MicrophoneRecordingSession(new MicrophoneTestTests.FakeBackend(), new TransportActivityGuard()),
            new((_, _) => null));
        using var host = Host(panel, 480);
        panel.SelectDevice(Input("mic"));
        var area = panel.RectangleToScreen(panel.ClientRectangle);
        area.Height = int.MaxValue / 2; // A altura rola; só a largura não pode transbordar.
        foreach (var field in PreferencesUiTests.Descendants(panel).Where(item => item is ButtonBase or Label))
        {
            var bounds = field.RectangleToScreen(field.ClientRectangle);
            Assert.True(area.Contains(bounds), LayoutOverflowDiagnostics.Message(field.Name + " " + field.Text, field, area, bounds));
        }
        await panel.StopAsync();
    });

    private static Form Host(Control panel, int width)
    {
        var host = new Form { ClientSize = new Size(width, 700), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        host.Show();
        return host;
    }

    private static DeviceSnapshot Input(string id) =>
        new(id, id, EndpointDirection.Capture, EndpointState.Active, false, false, new(48000, 1, 32, "IeeeFloat"), null);

    private static DeviceSnapshot Output(string id) =>
        new(id, id, EndpointDirection.Playback, EndpointState.Active, false, false, new(48000, 2, 32, "IeeeFloat"), null);

    private static T Find<T>(Control root, string name) where T : Control =>
        Assert.Single(PreferencesUiTests.Descendants(root).OfType<T>(), item => item.Name == name);
}
