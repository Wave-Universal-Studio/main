using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Persistência do limitador com antecipação (EFX-I19): campo opcional `lookaheadCeiling` dentro de
// `advancedEffects` no esquema 8 e no perfil portátil 1, no mesmo molde da EFX-I17. Só arquivos sintéticos em
// pasta temporária; os testes do painel ficam em LookaheadCeilingPanelUiTests, na coleção serial.
public sealed class LookaheadCeilingPreferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static LookaheadCeilingPreferences Custom() => new(true, -2, 120, 10, true);

    internal static AdvancedEffectsPreferences With(LookaheadCeilingPreferences? ceiling) =>
        new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off, lookaheadCeiling: ceiling);

    [Fact]
    public void DefaultsAreOffAndAreNotWritten()
    {
        var preferences = new AdvancedEffectsPreferences();
        var ceiling = preferences.LookaheadCeilingEffect;
        Assert.True(ceiling.IsDefault);
        Assert.False(ceiling.Enabled);
        Assert.Equal(-1, ceiling.CeilingDb);
        Assert.Equal(80, ceiling.ReleaseMs);
        Assert.Equal(PlaybackLookaheadLimiter.DefaultLookaheadMs, ceiling.LookaheadMs);
        Assert.False(ceiling.TruePeakDetection);
        Assert.Null(preferences.LookaheadCeiling);
        Assert.Null(preferences.ToDsp().LookaheadCeiling);
        Assert.False(preferences.HasEffects);

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!;
        Assert.False(root["advancedEffects"]!.AsObject().ContainsKey("lookaheadCeiling"));
    }

    [Fact]
    public async Task CustomSettingsSurviveReopeningAndReachTheEffectsChain()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        var effects = With(Custom());
        Assert.True((await store.SaveAsync(new StudioSettings { AdvancedEffects = effects }, Token)).Success);

        var saved = JsonNode.Parse(File.ReadAllBytes(directory.FilePath))!["advancedEffects"]!["lookaheadCeiling"]!.AsObject();
        Assert.Equal(["enabled", "ceilingDb", "releaseMs", "lookaheadMs", "truePeakDetection"],
            saved.Select(property => property.Key).ToArray());

        var loaded = (await new SettingsStore(directory.FilePath).LoadAsync(Token)).Settings.AdvancedEffects;
        Assert.True(effects.SameAs(loaded));
        Assert.True(loaded.HasEffects);
        var dsp = loaded.ToDsp();
        Assert.True(dsp.HasLookaheadCeiling);
        Assert.Equal(-2, dsp.LookaheadCeiling!.CeilingDb);
        Assert.Equal(120, dsp.LookaheadCeiling.ReleaseMs);
        Assert.Equal(10, dsp.LookaheadCeiling.LookaheadMs);
        Assert.True(dsp.LookaheadCeiling.TruePeakDetection);

        // Cada campo sozinho muda SameAs, para a preferência ser gravada.
        Assert.False(effects.SameAs(With(new(false, -2, 120, 10, true))));
        Assert.False(effects.SameAs(With(new(true, -3, 120, 10, true))));
        Assert.False(effects.SameAs(With(new(true, -2, 125, 10, true))));
        Assert.False(effects.SameAs(With(new(true, -2, 120, 11, true))));
        Assert.False(effects.SameAs(With(new(true, -2, 120, 10, false))));
    }

    [Fact]
    public void DisabledSettingsAreRememberedButStayOutOfTheChain()
    {
        var ceiling = new LookaheadCeilingPreferences(false, -6, 200, 20, true);
        var decoded = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { AdvancedEffects = With(ceiling) }))
            .AdvancedEffects;
        Assert.True(ceiling.SameAs(decoded.LookaheadCeilingEffect));
        Assert.Null(decoded.ToDsp().LookaheadCeiling);
        Assert.False(decoded.HasEffects);
    }

    [Theory]
    [InlineData("enabled", null)]
    [InlineData("ceilingDb", null)]
    [InlineData("releaseMs", null)]
    [InlineData("lookaheadMs", null)]
    [InlineData("truePeakDetection", null)]
    [InlineData("ceilingDb", "0.5")]
    [InlineData("releaseMs", "501")]
    [InlineData("lookaheadMs", "0.4")]
    [InlineData("lookaheadMs", "20.5")]
    [InlineData("truePeakDetection", "\"true\"")]
    [InlineData("desconhecido", "1")]
    [InlineData("", "null")]
    [InlineData("", "[]")]
    public void IncompleteOrInvalidSettingsAreRejected(string field, string? json)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { AdvancedEffects = With(Custom()) }))!.AsObject();
        var effects = root["advancedEffects"]!.AsObject();
        if (field.Length == 0) effects["lookaheadCeiling"] = JsonNode.Parse(json!);
        else if (json is null) Assert.True(effects["lookaheadCeiling"]!.AsObject().Remove(field));
        else effects["lookaheadCeiling"]![field] = JsonNode.Parse(json);

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.GetType().Name);
    }

    [Fact]
    public void OlderSchemaCannotCarryTheNewField()
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { AdvancedEffects = With(Custom()) }))!.AsObject();
        root["schemaVersion"] = 7;
        root.Remove("soundboard");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        root["advancedEffects"]!.AsObject().Remove("lookaheadCeiling");
        Assert.True(SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).AdvancedEffects
            .LookaheadCeilingEffect.IsDefault);
    }

    [Fact]
    public async Task PortableProfileCarriesTheSettings()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string path = Path.Combine(directory.Path, "perfil.json");
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings { AdvancedEffects = With(Custom()) },
            path, Token)).Success);

        var read = await SettingsStore.ReadPortableProfileAsync(path, Token);

        var applied = Assert.IsType<PortableProfile>(read.Profile).ApplyTo(new StudioSettings()).AdvancedEffects;
        Assert.True(Custom().SameAs(applied.LookaheadCeilingEffect));
    }
}

// Linhas do limitador com antecipação na seção Dinâmica (EFX-I19), na coleção serial como os demais painéis.
[Collection("MainForm UI")]
public sealed class LookaheadCeilingPanelUiTests
{
    [Fact]
    public Task PanelStartsOffLoadsEditsAndKeepsTheSettingsOnImport() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "fone.txt");
        File.WriteAllText(path, "Preamp: -3 dB\nFilter 1: ON PK Fc 250 Hz Gain -2 dB Q 1.5\n", new UTF8Encoding(false));
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) => true);
        using var host = Show(panel);
        var enabled = Control<CheckBox>(panel, "EnableLookahead");
        var ceiling = Control<NumericUpDown>(panel, "LookaheadCeiling");
        var release = Control<NumericUpDown>(panel, "LookaheadRelease");
        var time = Control<NumericUpDown>(panel, "LookaheadTime");
        var truePeak = Control<CheckBox>(panel, "LookaheadTruePeak");
        Assert.True(panel.CapturePreferences().LookaheadCeilingEffect.IsDefault);
        Assert.Equal((-24m, 0m), (ceiling.Minimum, ceiling.Maximum));
        Assert.Equal((1m, 500m), (release.Minimum, release.Maximum));
        Assert.Equal((.5m, 20m), (time.Minimum, time.Maximum));

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        panel.LoadPreferences(LookaheadCeilingPreferencesTests.With(LookaheadCeilingPreferencesTests.Custom()));
        Assert.Equal(0, changes);
        Assert.True(panel.HasEffects);
        Assert.True(LookaheadCeilingPreferencesTests.Custom().SameAs(panel.CapturePreferences().LookaheadCeilingEffect));

        Control<Button>(panel, "ImportPreset").PerformClick();
        Assert.Equal(-3, panel.CapturePreferences().PreampDb);
        Assert.True(LookaheadCeilingPreferencesTests.Custom().SameAs(panel.CapturePreferences().LookaheadCeilingEffect));

        changes = 0;
        enabled.Checked = false;
        ceiling.Value = -4;
        release.Value = 200;
        time.Value = 2.5m;
        truePeak.Checked = false;
        Assert.Equal(5, changes);
        var captured = panel.CapturePreferences();
        Assert.True(new LookaheadCeilingPreferences(false, -4, 200, 2.5, false).SameAs(captured.LookaheadCeilingEffect));
        Assert.False(captured.ToDsp().HasLookaheadCeiling);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ControlsFitTheMinimumPreviewWidthInEveryLanguage() => PreferencesUiTests.OnSta(() =>
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in new[] { "pt-BR", "en-US", "es-ES" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                using var panel = new AdvancedPreviewPanel();
                using var host = Show(panel);
                host.ClientSize = new Size(480, 620);
                var area = panel.RectangleToScreen(panel.ClientRectangle);
                foreach (string key in new[] { "EnableLookahead", "LookaheadTime", "LookaheadCeiling", "LookaheadRelease",
                             "LookaheadTruePeak" })
                {
                    var control = Control<Control>(panel, key);
                    var bounds = control.RectangleToScreen(control.ClientRectangle);
                    Assert.True(control.Visible && bounds.Width > 0 && bounds.Height > 0, key);
                    Assert.True(area.Contains(bounds),
                        LayoutOverflowDiagnostics.Message(language + " " + key, control, area, bounds));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
        return Task.CompletedTask;
    });

    private static T Control<T>(Control root, string key) where T : Control =>
        PreferencesUiTests.Descendants(root).OfType<T>()
            .Single(control => control.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));

    private static Form Show(Control panel)
    {
        var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
        return host;
    }
}
