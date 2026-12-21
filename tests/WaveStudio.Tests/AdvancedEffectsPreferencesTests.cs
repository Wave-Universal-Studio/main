using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;
using static WaveStudio.Tests.PreferencesUiTests;

namespace WaveStudio.Tests;

[Collection("MainForm UI")]
public sealed class AdvancedEffectsPreferencesTests
{
    [Fact]
    public async Task VersionFourPreservesGraphicDraftsAndBacksUpOnlyWhenSaved()
    {
        using var directory = new TemporarySettingsDirectory();
        var graphics = EqualizerProfileSettingsTests.Named();
        var gains = new double[31];
        gains[20] = -5;
        var profile = new EqualizerPreferences(new(true, gains, -3), []).Create("Voz 31");
        gains[20] = -8;
        var graphicAdvanced = profile.WithCurrent(new(true, gains, -3));
        var original = new StudioSettings
        {
            Language = "es-ES", Equalizer = graphics,
            EqualizerPreview = new(GraphicEqualizerMode.Advanced, graphicAdvanced)
        };
        var json = JsonNode.Parse(SettingsJson.Encode(original))!.AsObject();
        json["schemaVersion"] = 4;
        json.Remove("advancedEffects");
        json.Remove("microphoneVoiceChain");
        json.Remove("soundboard");
        byte[] versionFour = Encoding.UTF8.GetBytes(json.ToJsonString());
        File.WriteAllBytes(directory.FilePath, versionFour);

        var store = new SettingsStore(directory.FilePath);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, loaded.State);
        Assert.Equal(StudioSettings.CurrentVersion, loaded.Settings.SchemaVersion);
        Assert.True(graphics.SameAs(loaded.Settings.Equalizer));
        Assert.True(original.EqualizerPreview.SameAs(loaded.Settings.EqualizerPreview));
        Assert.Equal("es-ES", loaded.Settings.Language);
        Assert.False(loaded.Settings.AdvancedEffects.HasEffects);
        Assert.Empty(loaded.Settings.AdvancedEffects.Filters);
        Assert.Equal(versionFour, File.ReadAllBytes(directory.FilePath));
        Assert.False(File.Exists(directory.FilePath + ".bak"));

        var advanced = new AdvancedEffectsPreferences(new(true, [new(ParametricFilterType.Notch, 440)], -2),
            new(true, -26, 4, 15, 180), new(true, -3, 100));
        Assert.True((await store.SaveAsync(loaded.Settings with { AdvancedEffects = advanced },
            TestContext.Current.CancellationToken)).Success);
        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(TestContext.Current.CancellationToken);
        Assert.True(advanced.SameAs(reopened.Settings.AdvancedEffects));
        Assert.True(graphics.SameAs(reopened.Settings.Equalizer));
        Assert.True(original.EqualizerPreview.SameAs(reopened.Settings.EqualizerPreview));
        Assert.Equal(versionFour, File.ReadAllBytes(directory.FilePath + ".bak"));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("preamp")]
    [InlineData("filterType")]
    [InlineData("filterEnabled")]
    [InlineData("compressorAttack")]
    [InlineData("compressor")]
    [InlineData("limiter")]
    public void CurrentSchemaRejectsMissingOrInvalidAdvancedEffects(string invalid)
    {
        var valid = new StudioSettings
        {
            AdvancedEffects = new(new(true, [new(ParametricFilterType.Notch, 1000, enabled: false)]), new(false), new(false))
        };
        var root = JsonNode.Parse(SettingsJson.Encode(valid))!.AsObject();
        var effects = root["advancedEffects"]!;
        switch (invalid)
        {
            case "missing": root.Remove("advancedEffects"); break;
            case "preamp": effects["preampDb"] = 1; break;
            case "filterType": effects["filters"]![0]!["type"] = 0; break;
            case "filterEnabled": effects["filters"]![0]!.AsObject().Remove("enabled"); break;
            case "compressorAttack": effects["compressor"]!.AsObject().Remove("attackMs"); break;
            case "compressor": effects["compressor"]!["ratio"] = 21; break;
            case "limiter": effects["limiter"]!["releaseMs"] = 0; break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error));
    }

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public async Task ReopeningRestoresEffectsAndKeepsPlaybackExplicit()
    {
        using var directory = new TemporarySettingsDirectory();
        var graphics = EqualizerProfileSettingsTests.Named();
        var original = SettingsJson.Encode(new StudioSettings { Equalizer = graphics });
        File.WriteAllBytes(directory.FilePath, original);
        await OnSta(async () =>
        {
            var backend = new MicrophoneTestTests.FakeBackend();
            using var form = CreateForm(directory.FilePath, backend);
            var parent = await Ready(form);
            parent.AdvancedControlsToggle.Checked = true;
            var panel = Descendants(parent).OfType<AdvancedPreviewPanel>().Single();
            Assert.False(panel.HasEffects);
            ControlByName<CheckBox>(panel, "EnableEqualizer").Checked = true;
            ControlByName<Button>(panel, "AddFilter").PerformClick();
            ControlByName<NumericUpDown>(panel, "Frequency").Value = 850;
            ControlByName<NumericUpDown>(panel, "Gain").Value = 6.5m;
            ControlByName<CheckBox>(panel, "EnableFilter").Checked = true;
            ControlByName<CheckBox>(panel, "EnableCompressor").Checked = true;
            ControlByName<NumericUpDown>(panel, "Threshold").Value = -25;
            ControlByName<CheckBox>(panel, "EnableLimiter").Checked = true;
            ControlByName<NumericUpDown>(panel, "Ceiling").Value = -4;
            await PumpUntilAsync(() => Descendants(panel).OfType<Label>()
                .Any(label => label.Text == StudioStrings.Get("AdvancedPreview.SettingsSaved")));
            Assert.Equal(-4, SettingsJson.Decode(File.ReadAllBytes(directory.FilePath)).AdvancedEffects.Limiter.CeilingDb);
            Assert.Empty(backend.Calls);
            ControlByName<NumericUpDown>(panel, "LimiterRelease").Value = 52;
            form.Close();
            await PumpUntilAsync(() => form.IsDisposed);
        });

        await OnSta(async () =>
        {
            var backend = new MicrophoneTestTests.FakeBackend();
            using var reopened = CreateForm(directory.FilePath, backend);
            var microphone = await Ready(reopened);
            Assert.Empty(Descendants(microphone).OfType<AdvancedPreviewPanel>());
            Assert.Empty(backend.Calls);
            Assert.True(graphics.SameAs(microphone.Equalizer.Preferences));
            var play = Descendants(microphone).OfType<Button>().Single(button => button.Text == StudioStrings.Get("AdvancedPreview.Play"));
            Assert.False(play.Enabled);
            microphone.RecordButton.PerformClick();
            await PumpUntilAsync(() => microphone.Snapshot.State == MicrophoneTestState.Recording);
            backend.Capture.Emit(400);
            backend.Capture.RequestStop();
            await PumpUntilAsync(() => play.Enabled);
            Assert.Equal(0, backend.Playback.Starts);
            Assert.Empty(Descendants(microphone).OfType<AdvancedPreviewPanel>());
            play.PerformClick();
            await PumpUntilAsync(() => microphone.Snapshot.State == MicrophoneTestState.Playing);
            Assert.Equal(1, backend.Playback.Starts);
            backend.Playback.RequestStop();
            await PumpUntilAsync(() => microphone.AdvancedControlsToggle.Enabled);

            microphone.AdvancedControlsToggle.Checked = true;
            var actual = Descendants(microphone).OfType<AdvancedPreviewPanel>().Single().Snapshot();
            Assert.True(actual.Equalizer.Enabled);
            var filter = Assert.Single(actual.Equalizer.Filters);
            Assert.True(filter.Enabled);
            Assert.Equal(850, filter.FrequencyHz);
            Assert.Equal(6.5, filter.GainDb);
            Assert.True(actual.Compressor.Enabled);
            Assert.Equal(-25, actual.Compressor.ThresholdDb);
            Assert.True(actual.Limiter.Enabled);
            Assert.Equal(-4, actual.Limiter.CeilingDb);
            Assert.Equal(52, actual.Limiter.ReleaseMs);
            reopened.Close();
            await PumpUntilAsync(() => reopened.IsDisposed);
        });
    }

    private static T ControlByName<T>(Control root, string key) where T : Control =>
        Descendants(root).OfType<T>().Single(control => control.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));

    private static MainForm CreateForm(string path, MicrophoneTestTests.FakeBackend backend) =>
        new(new SettingsStore(path), _ => { }, microphoneSession: new(backend),
            workAreas: () => [new WindowArea(0, 0, 1920, 1080)])
        { ShowInTaskbar = false, Opacity = 0 };

    private static async Task<MicrophoneTestPanel> Ready(MainForm form)
    {
        form.Show();
        var panel = Descendants(form).OfType<MicrophoneTestPanel>().Single();
        await PumpUntilAsync(() => panel.Equalizer.PreferencesLoaded && form.StartupTask.IsCompleted);
        await form.StartupTask;
        await form.RefreshTask;
        // O teste de microfone fica em uma aba interna de Microfone: seleciona cada nível.
        for (Control? current = panel; current is not null; current = current.Parent)
            if (current is TabPage page) ((TabControl)page.Parent!).SelectedTab = page;
        panel.SelectDevices(Device("entrada-simulada", EndpointDirection.Capture), Device("saida-simulada", EndpointDirection.Playback));
        await PumpUntilAsync(() => panel.RecordButton.Enabled && panel.AdvancedControlsToggle.Enabled);
        return panel;
    }

    private static DeviceSnapshot Device(string id, EndpointDirection direction) =>
        new(id, id, direction, EndpointState.Active, false, false, new(48000, 1, 32, "IeeeFloat"), null);
}
