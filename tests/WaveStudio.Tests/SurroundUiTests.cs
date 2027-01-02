using System.Globalization;
using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Tela do surround virtual (F10-I11). A saída é simulada: nenhum teste abre um dispositivo físico.
[Collection("MainForm UI")]
public sealed class SurroundUiTests
{
    [Fact]
    public Task SoundPlaysOnlyOnTestClickOnTheChosenSideAndStops() => OnPanel(async (panel, backend) =>
    {
        Assert.False(Find<Button>(panel, "TestFrontLeft").Enabled); // Sem saída escolhida.
        panel.SelectOutput(Output("saida"));
        Assert.True(Find<Button>(panel, "TestFrontLeft").Enabled);
        Assert.Empty(backend.Opened);

        Find<Button>(panel, "TestFrontLeft").PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened.Count == 1 && backend.Opened[0].Started);
        Assert.Equal("saida", backend.Opened[0].DeviceId);
        var samples = backend.Opened[0].Render(2400);
        float left = samples.Where((_, index) => index % 2 == 0).Max(Math.Abs);
        float right = samples.Where((_, index) => index % 2 == 1).Max(Math.Abs);
        Assert.True(left > right && right > 0);
        var status = Find<Label>(panel, "SurroundStatus");
        string playing = StudioStrings.Format("Surround.Playing", StudioStrings.Get("Surround.ChannelFrontLeft"));
        await PreferencesUiTests.PumpUntilAsync(() => status.Text == playing);

        Find<Button>(panel, "SurroundStop").PerformClick();
        backend.Opened[0].Render(480);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));
    });

    [Fact]
    public Task SilentChannelExplainsAndOpensNothing() => OnPanel((panel, backend) =>
    {
        panel.SelectOutput(Output("saida"));
        Assert.False(Find<NumericUpDown>(panel, "AngleLowFrequency").Enabled);
        Find<Button>(panel, "TestLowFrequency").PerformClick();
        Assert.Equal(StudioStrings.Format("Surround.Silent", StudioStrings.Get("Surround.ChannelLowFrequency")),
            Find<Label>(panel, "SurroundStatus").Text);
        Find<CheckBox>(panel, "MuteCenter").Checked = true;
        Find<Button>(panel, "TestCenter").PerformClick();
        Assert.Equal(StudioStrings.Format("Surround.Silent", StudioStrings.Get("Surround.ChannelCenter")),
            Find<Label>(panel, "SurroundStatus").Text);
        Assert.Empty(backend.Opened);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FormatAddsBackChannelsAndResetRestoresDefaults() => OnPanel((panel, backend) =>
    {
        Assert.Equal(6, Tests(panel).Length);
        Assert.Equal(-110, Find<NumericUpDown>(panel, "AngleSideLeft").Value);
        Find<ComboBox>(panel, "SurroundLayout").SelectedIndex = 1;
        Assert.Equal(8, Tests(panel).Length);
        Assert.Equal(-90, Find<NumericUpDown>(panel, "AngleSideLeft").Value);
        Assert.Equal(-150, Find<NumericUpDown>(panel, "AngleBackLeft").Value);

        Find<NumericUpDown>(panel, "SurroundRotation").Value = 45;
        Find<NumericUpDown>(panel, "AngleBackLeft").Value = 10;
        Find<Button>(panel, "SurroundReset").PerformClick();
        Assert.Equal(0, Find<NumericUpDown>(panel, "SurroundRotation").Value);
        Assert.Equal(-150, Find<NumericUpDown>(panel, "AngleBackLeft").Value);
        Assert.Equal(8, Tests(panel).Length); // Restaurar mantém o formato.
        Assert.Empty(backend.Opened);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EachFormatKeepsItsAdjustmentsAndTheyLoadBack() => OnPanel((panel, backend) =>
    {
        var changes = new List<SurroundPreferences?>();
        panel.PreferencesChanged += changes.Add;
        Find<NumericUpDown>(panel, "AngleCenter").Value = 5; // Antes de carregar, nada é informado.
        Assert.False(panel.TryCapturePreferences(out _));
        panel.LoadPreferences(null, writable: true);
        Assert.Equal(0, Find<NumericUpDown>(panel, "AngleCenter").Value);
        Assert.Empty(changes);

        Find<NumericUpDown>(panel, "AngleCenter").Value = 20;
        Find<ComboBox>(panel, "SurroundLayout").SelectedIndex = 1;
        Find<CheckBox>(panel, "MuteCenter").Checked = true;
        Find<ComboBox>(panel, "SurroundLayout").SelectedIndex = 0;
        Assert.Equal(20, Find<NumericUpDown>(panel, "AngleCenter").Value);
        Assert.False(Find<CheckBox>(panel, "MuteCenter").Checked);
        var saved = changes[^1];

        Find<Button>(panel, "SurroundReset").PerformClick(); // Só o 5.1 volta ao padrão.
        Assert.Equal(0, Find<NumericUpDown>(panel, "AngleCenter").Value);
        Assert.True(changes[^1]!.Surround71[2].Muted);

        int count = changes.Count;
        panel.LoadPreferences(saved, writable: true);
        Assert.Equal(20, Find<NumericUpDown>(panel, "AngleCenter").Value);
        Assert.Equal(count, changes.Count);
        Assert.True(panel.TryCapturePreferences(out var captured));
        Assert.True(SurroundPreferences.SameAs(saved, captured));
        Assert.Empty(backend.Opened);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    public Task ControlsFitTheMinimumWidth(string culture) => PreferencesUiTests.OnSta(async () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture); // Vale só para a thread deste teste.
        await using var session = new SoundboardSession(new FakeSoundboardBackend(), new TransportActivityGuard());
        using var panel = new SurroundPanel(session);
        using var host = new Form { ClientSize = new Size(480, 900), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
        Find<ComboBox>(panel, "SurroundLayout").SelectedIndex = 1;
        var area = panel.RectangleToScreen(panel.ClientRectangle);
        area.Height = int.MaxValue / 2; // A altura rola; só a largura não pode transbordar.
        foreach (var field in PreferencesUiTests.Descendants(panel).Where(item => item is ButtonBase or NumericUpDown or ComboBox or Label))
        {
            var bounds = field.RectangleToScreen(field.ClientRectangle);
            Assert.True(area.Contains(bounds), LayoutOverflowDiagnostics.Message(field.Name + " " + field.Text, field, area, bounds));
        }
        await panel.StopAsync();
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task MainWindowShowsTheSurroundTabAndClosesWithoutPlaying() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        var backend = new FakeSoundboardBackend();
        using var form = new MainForm(new SettingsStore(directory.FilePath), _ => { },
            microphoneSession: new MicrophoneTestSession(new MicrophoneTestTests.FakeBackend()),
            soundboardSession: new SoundboardSession(new FakeSoundboardBackend(), new TransportActivityGuard()),
            surroundSession: new SoundboardSession(backend, new TransportActivityGuard())) { ShowInTaskbar = false, Opacity = 0 };
        form.Show();
        var panel = Assert.Single(PreferencesUiTests.Descendants(form).OfType<SurroundPanel>());
        var page = (TabPage)panel.Parent!;
        Assert.Equal(StudioStrings.Get("Surround.Tab"), page.Text);
        ((TabControl)page.Parent!).SelectedTab = page;
        await PreferencesUiTests.PumpUntilAsync(() => panel.Enabled); // Liberada quando as preferências carregam.
        Find<NumericUpDown>(panel, "SurroundRotation").Value = 45;
        form.Close();
        await PreferencesUiTests.PumpUntilAsync(() => form.IsDisposed);
        Assert.Empty(backend.Opened);
        Assert.Equal(45, SettingsJson.Decode(File.ReadAllBytes(directory.FilePath)).Surround!.RotationDegrees);
    });

    private static Task OnPanel(Func<SurroundPanel, FakeSoundboardBackend, Task> test) =>
        PreferencesUiTests.OnSta(async () =>
        {
            var backend = new FakeSoundboardBackend();
            using var panel = new SurroundPanel(new SoundboardSession(backend, new TransportActivityGuard()));
            using var host = new Form { ClientSize = new Size(720, 900), ShowInTaskbar = false, Opacity = 0 };
            host.Controls.Add(panel);
            LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
            try { await test(panel, backend); }
            finally { await panel.StopAsync(); }
        });

    private static Button[] Tests(Control panel) => PreferencesUiTests.Descendants(panel).OfType<Button>()
        .Where(button => button.Name.StartsWith("Test", StringComparison.Ordinal)).ToArray();
    private static T Find<T>(Control panel, string name) where T : Control =>
        PreferencesUiTests.Descendants(panel).OfType<T>().Single(control => control.Name == name);
    private static DeviceSnapshot Output(string id) =>
        new(id, "Fone", EndpointDirection.Playback, EndpointState.Active, true, false, null, null);
}
