using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Controles e persistência da largura estéreo e dos graves mono (F10-I10): campos opcionais `stereoWidth` e
// `stereoBassMono` dentro de `advancedEffects` no esquema atual e no perfil portátil 1, gravados só quando
// diferem do padrão, e controles na seção Imagem estéreo do painel avançado. Arquivos sintéticos em pasta
// temporária exclusiva; nenhum dispositivo, rota ou áudio é usado.
// Esta classe só lê e grava preferências (sem formulário nem STA) e roda em paralelo; os testes do painel
// ficam em StereoWidthBassMonoPanelUiTests, na coleção serial "MainForm UI" (CI-T15, mesma separação da EFX-I17).
// No Debug lento do CI 49065192354 (prazo global de 330 s estourado, 0 falhas) a coleção serial somou
// 142 s e esta classe inteira somou 27,8 s (45 casos) nela. Nenhum caso, asserção ou prazo muda: só sai do
// caminho crítico serial o que não monta UI.
public sealed class StereoWidthBassMonoPreferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] WidthFields = ["width", "invertLeftPolarity", "invertRightPolarity", "normalize"];

    private static readonly string[] BassMonoFields = ["enabled", "crossoverHz"];

    internal static StereoWidthPreferences CustomWidth() => new(1.5, true, false, false);

    internal static StereoBassMonoPreferences CustomBassMono() => new(true, 80);

    internal static AdvancedEffectsPreferences With(StereoWidthPreferences? width, StereoBassMonoPreferences? bassMono) =>
        new(new(true, [new(ParametricFilterType.Peak, 1000, 3)], -2), new(true, -24, 4, 15, 180), new(true, -2, 90),
            null, width, bassMono);

    private static AdvancedEffectsPreferences OnlyStereo(StereoWidthPreferences? width, StereoBassMonoPreferences? bassMono) =>
        new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off, null, width, bassMono);

    [Fact]
    public void DefaultsAreNeutralAndAreNotWritten()
    {
        var preferences = new AdvancedEffectsPreferences();
        Assert.True(preferences.Width.IsDefault);
        Assert.True(preferences.BassMono.IsDefault);
        Assert.False(preferences.Width.IsActive);
        Assert.False(preferences.BassMono.IsActive);
        Assert.Equal(StereoWidthSettings.NeutralWidth, preferences.Width.Width);
        Assert.True(preferences.Width.Normalize);
        Assert.Equal(StereoBassMonoSettings.DefaultCrossoverHz, preferences.BassMono.CrossoverHz);
        Assert.Null(preferences.StereoWidth);
        Assert.Null(preferences.StereoBassMono);
        Assert.Null(preferences.ToDsp().StereoWidth);
        Assert.Null(preferences.ToDsp().StereoBassMono);
        Assert.False(preferences.ToDsp().Enabled);
        Assert.False(preferences.HasEffects);

        byte[] bytes = SettingsJson.Encode(new StudioSettings());
        string text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("stereoWidth", text, StringComparison.Ordinal);
        Assert.DoesNotContain("stereoBassMono", text, StringComparison.Ordinal);
        // Objetos explícitos iguais ao padrão são aceitos e voltam a ser omitidos na próxima gravação.
        var root = JsonNode.Parse(bytes)!.AsObject();
        root["advancedEffects"]!["stereoWidth"] = new JsonObject
        {
            ["width"] = 1, ["invertLeftPolarity"] = false, ["invertRightPolarity"] = false, ["normalize"] = true
        };
        root["advancedEffects"]!["stereoBassMono"] = new JsonObject { ["enabled"] = false, ["crossoverHz"] = 120 };
        var decoded = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.True(decoded.AdvancedEffects.Width.IsDefault);
        Assert.True(decoded.AdvancedEffects.BassMono.IsDefault);
        Assert.Equal(bytes, SettingsJson.Encode(decoded));
    }

    [Fact]
    public async Task CustomSettingsAreSavedWithAllFieldsAndReachTheEffectsChain()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        var effects = With(CustomWidth(), CustomBassMono());

        Assert.True((await store.SaveAsync(new StudioSettings { AdvancedEffects = effects }, Token)).Success);

        var root = JsonNode.Parse(File.ReadAllBytes(directory.FilePath))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, (int)root["schemaVersion"]!);
        var advanced = root["advancedEffects"]!.AsObject();
        Assert.Null(advanced["stereoImage"]);
        var width = advanced["stereoWidth"]!.AsObject();
        Assert.Equal(WidthFields, width.Select(property => property.Key).ToArray());
        Assert.Equal(1.5, (double)width["width"]!);
        Assert.True((bool)width["invertLeftPolarity"]!);
        Assert.False((bool)width["invertRightPolarity"]!);
        Assert.False((bool)width["normalize"]!);
        var bassMono = advanced["stereoBassMono"]!.AsObject();
        Assert.Equal(BassMonoFields, bassMono.Select(property => property.Key).ToArray());
        Assert.True((bool)bassMono["enabled"]!);
        Assert.Equal(80, (double)bassMono["crossoverHz"]!);

        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        var loaded = reopened.Settings.AdvancedEffects;
        Assert.True(effects.SameAs(loaded));
        Assert.True(CustomWidth().SameAs(loaded.Width));
        Assert.True(CustomBassMono().SameAs(loaded.BassMono));
        Assert.True(loaded.HasEffects);
        var dsp = loaded.ToDsp();
        Assert.True(dsp.HasStereoWidth);
        Assert.True(dsp.HasStereoBassMono);
        Assert.False(dsp.HasStereoImage);
        var widthSettings = Assert.IsType<StereoWidthSettings>(dsp.StereoWidth);
        Assert.Equal(1.5, widthSettings.Width);
        Assert.True(widthSettings.InvertLeftPolarity);
        Assert.False(widthSettings.InvertRightPolarity);
        Assert.False(widthSettings.Normalize);
        var bassSettings = Assert.IsType<StereoBassMonoSettings>(dsp.StereoBassMono);
        Assert.True(bassSettings.Enabled);
        Assert.Equal(80, bassSettings.CrossoverHz);

        // Cada campo sozinho muda SameAs, para a preferência ser gravada.
        Assert.False(effects.SameAs(With(new(1.55, true, false, false), CustomBassMono())));
        Assert.False(effects.SameAs(With(new(1.5, false, false, false), CustomBassMono())));
        Assert.False(effects.SameAs(With(new(1.5, true, true, false), CustomBassMono())));
        Assert.False(effects.SameAs(With(new(1.5, true, false, true), CustomBassMono())));
        Assert.False(effects.SameAs(With(CustomWidth(), new(false, 80))));
        Assert.False(effects.SameAs(With(CustomWidth(), new(true, 90))));
        Assert.False(effects.SameAs(With(null, null)));
    }

    [Fact]
    public void InactiveSettingsAreRememberedButStayOutOfTheChain()
    {
        // Largura 1 sem inversão não age, mesmo sem normalização; graves mono desligados guardam o corte.
        var width = new StereoWidthPreferences(1, false, false, false);
        var bassMono = new StereoBassMonoPreferences(false, 200);
        var effects = OnlyStereo(width, bassMono);

        Assert.False(width.IsActive);
        Assert.False(width.IsDefault);
        Assert.False(bassMono.IsActive);
        Assert.False(bassMono.IsDefault);
        Assert.Null(effects.ToDsp().StereoWidth);
        Assert.Null(effects.ToDsp().StereoBassMono);
        Assert.False(effects.ToDsp().Enabled);
        Assert.False(effects.HasEffects);
        var decoded = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { AdvancedEffects = effects }));
        Assert.True(width.SameAs(decoded.AdvancedEffects.Width));
        Assert.True(bassMono.SameAs(decoded.AdvancedEffects.BassMono));
    }

    [Theory]
    [InlineData(.5, false, false, false)]
    [InlineData(2, false, false, false)]
    [InlineData(1, true, false, false)]
    [InlineData(1, false, true, false)]
    [InlineData(1, false, false, true)]
    public void EachStageAloneTurnsTheEffectsOn(double width, bool invertLeft, bool invertRight, bool bassMono)
    {
        var effects = OnlyStereo(new(width, invertLeft, invertRight, true), new(bassMono, 120));
        Assert.True(effects.HasEffects);
        var dsp = effects.ToDsp();
        Assert.True(dsp.Enabled);
        Assert.Equal(!bassMono, dsp.HasStereoWidth);
        Assert.Equal(bassMono, dsp.HasStereoBassMono);
        Assert.False(dsp.HasStereoImage);
    }

    [Theory]
    [InlineData("width")]
    [InlineData("invertLeftPolarity")]
    [InlineData("invertRightPolarity")]
    [InlineData("normalize")]
    [InlineData("enabled")]
    [InlineData("crossoverHz")]
    [InlineData("widthNull")]
    [InlineData("bassMonoNull")]
    [InlineData("widthArray")]
    [InlineData("bassMonoArray")]
    [InlineData("widthTooLarge")]
    [InlineData("negativeWidth")]
    [InlineData("crossoverTooLow")]
    [InlineData("crossoverTooHigh")]
    [InlineData("widthUnknownField")]
    [InlineData("bassMonoUnknownField")]
    [InlineData("widthAsText")]
    [InlineData("enabledAsText")]
    public void IncompleteOrInvalidSettingsAreRejected(string change)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings
        {
            AdvancedEffects = With(CustomWidth(), CustomBassMono())
        }))!.AsObject();
        Change(root["advancedEffects"]!.AsObject(), change);

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.GetType().Name);
    }

    [Theory]
    [InlineData(5, "stereoWidth")]
    [InlineData(6, "stereoWidth")]
    [InlineData(7, "stereoWidth")]
    [InlineData(5, "stereoBassMono")]
    [InlineData(6, "stereoBassMono")]
    [InlineData(7, "stereoBassMono")]
    public void OlderSchemasCannotCarryTheNewFields(int version, string field)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings
        {
            AdvancedEffects = With(CustomWidth(), CustomBassMono())
        }))!.AsObject();
        root["schemaVersion"] = version;
        root.Remove("soundboard");
        if (version < 7) root["microphoneVoiceChain"]!.AsObject().Remove("noiseSuppression");
        if (version < 6) root.Remove("microphoneVoiceChain");
        var effects = root["advancedEffects"]!.AsObject();
        // Só o campo em teste fica no arquivo antigo.
        effects.Remove(field == "stereoWidth" ? "stereoBassMono" : "stereoWidth");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        // Sem o campo novo, o mesmo arquivo antigo é aceito e a largura e os graves mono ficam no padrão.
        effects.Remove(field);
        var migrated = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(StudioSettings.CurrentVersion, migrated.SchemaVersion);
        Assert.True(migrated.AdvancedEffects.Width.IsDefault);
        Assert.True(migrated.AdvancedEffects.BassMono.IsDefault);
        Assert.Null(migrated.AdvancedEffects.ToDsp().StereoWidth);
        Assert.Null(migrated.AdvancedEffects.ToDsp().StereoBassMono);
    }

    [Fact]
    public async Task PortableProfileCarriesTheSettingsAndStillReadsProfilesWithoutThem()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string withSettings = Path.Combine(directory.Path, "com-largura.json");
        string without = Path.Combine(directory.Path, "sem-largura.json");
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings
        {
            AdvancedEffects = With(CustomWidth(), CustomBassMono())
        }, withSettings, Token)).Success);
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings(), without, Token)).Success);
        Assert.Contains("stereoWidth", File.ReadAllText(withSettings), StringComparison.Ordinal);
        Assert.Contains("stereoBassMono", File.ReadAllText(withSettings), StringComparison.Ordinal);
        Assert.DoesNotContain("stereoWidth", File.ReadAllText(without), StringComparison.Ordinal);
        Assert.DoesNotContain("stereoBassMono", File.ReadAllText(without), StringComparison.Ordinal);

        var read = await SettingsStore.ReadPortableProfileAsync(withSettings, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        var profile = Assert.IsType<PortableProfile>(read.Profile);
        Assert.True(CustomWidth().SameAs(profile.AdvancedEffects.Width));
        Assert.True(CustomBassMono().SameAs(profile.AdvancedEffects.BassMono));
        var applied = profile.ApplyTo(new StudioSettings()).AdvancedEffects;
        Assert.True(CustomWidth().SameAs(applied.Width));
        Assert.True(CustomBassMono().SameAs(applied.BassMono));

        var old = await SettingsStore.ReadPortableProfileAsync(without, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, old.Status);
        var oldEffects = Assert.IsType<PortableProfile>(old.Profile).AdvancedEffects;
        Assert.True(oldEffects.Width.IsDefault);
        Assert.True(oldEffects.BassMono.IsDefault);
    }

    [Theory]
    [InlineData("normalize")]
    [InlineData("crossoverHz")]
    [InlineData("widthNull")]
    [InlineData("widthTooLarge")]
    public async Task PortableProfileRejectsInvalidSettingsWithoutChangingTheFile(string change)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "perfil.json");
        var node = JsonNode.Parse(SettingsJson.EncodePortable(PortableProfile.From(
            new StudioSettings { AdvancedEffects = With(CustomWidth(), CustomBassMono()) })))!.AsObject();
        Change(node["advancedEffects"]!.AsObject(), change);
        byte[] original = Encoding.UTF8.GetBytes(node.ToJsonString());
        File.WriteAllBytes(path, original);

        var read = await SettingsStore.ReadPortableProfileAsync(path, Token);

        Assert.Equal(SettingsBackupReadStatus.Invalid, read.Status);
        Assert.Null(read.Profile);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    private static void Change(JsonObject effects, string change)
    {
        var width = effects["stereoWidth"]!.AsObject();
        var bassMono = effects["stereoBassMono"]!.AsObject();
        switch (change)
        {
            case "widthNull": effects["stereoWidth"] = null; break;
            case "bassMonoNull": effects["stereoBassMono"] = null; break;
            case "widthArray": effects["stereoWidth"] = new JsonArray(); break;
            case "bassMonoArray": effects["stereoBassMono"] = new JsonArray(); break;
            case "widthTooLarge": width["width"] = 2.5; break;
            case "negativeWidth": width["width"] = -.1; break;
            case "crossoverTooLow": bassMono["crossoverHz"] = 30; break;
            case "crossoverTooHigh": bassMono["crossoverHz"] = 400; break;
            case "widthUnknownField": width["hrtf"] = true; break;
            case "bassMonoUnknownField": bassMono["slope"] = 24; break;
            case "widthAsText": width["width"] = "1.5"; break;
            case "enabledAsText": bassMono["enabled"] = "true"; break;
            default:
                Assert.True(width.Remove(change) || bassMono.Remove(change), change);
                break;
        }
    }
}

// Controles da largura estéreo e dos graves mono no painel avançado (F10-I10). Na coleção serial "MainForm UI":
// os testes de STA montam o painel avançado inteiro, três vezes no teste de idiomas, e, na fase paralela em
// runners de 2 núcleos, disputam a CPU com as demais classes. O Release do CI 48284048163 estourou o prazo de
// 20 s do OnSta duas vezes seguidas em ImageControlsFitTheMinimumPreviewWidthInEveryLanguage quando os testes
// de painel desta frente rodavam em paralelo. Prazos, asserções e critérios não mudam; o prazo de 20 s segue
// valendo como guarda contra travamento real da UI.
[Collection("MainForm UI")]
public sealed class StereoWidthBassMonoPanelUiTests
{
    private static StereoWidthPreferences CustomWidth() => StereoWidthBassMonoPreferencesTests.CustomWidth();

    private static StereoBassMonoPreferences CustomBassMono() => StereoWidthBassMonoPreferencesTests.CustomBassMono();

    private static AdvancedEffectsPreferences With(StereoWidthPreferences? width, StereoBassMonoPreferences? bassMono) =>
        StereoWidthBassMonoPreferencesTests.With(width, bassMono);

    [Fact]
    public Task PanelStartsNeutralLoadsAndCapturesTheSettings() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        var width = Control<NumericUpDown>(panel, "StereoWidth");
        var normalize = Control<CheckBox>(panel, "NormalizeWidth");
        var invertLeft = Control<CheckBox>(panel, "InvertLeftPolarity");
        var invertRight = Control<CheckBox>(panel, "InvertRightPolarity");
        var bassMono = Control<CheckBox>(panel, "BassMono");
        var crossover = Control<NumericUpDown>(panel, "BassMonoCrossover");

        Assert.Equal(1, width.Value);
        Assert.Equal((decimal)StereoWidthSettings.MinimumWidth, width.Minimum);
        Assert.Equal((decimal)StereoWidthSettings.MaximumWidth, width.Maximum);
        Assert.True(normalize.Checked);
        Assert.False(invertLeft.Checked);
        Assert.False(invertRight.Checked);
        Assert.False(bassMono.Checked);
        Assert.Equal((decimal)StereoBassMonoSettings.DefaultCrossoverHz, crossover.Value);
        Assert.Equal((decimal)StereoBassMonoSettings.MinimumCrossoverHz, crossover.Minimum);
        Assert.Equal((decimal)StereoBassMonoSettings.MaximumCrossoverHz, crossover.Maximum);
        var initial = panel.CapturePreferences();
        Assert.True(initial.Width.IsDefault);
        Assert.True(initial.BassMono.IsDefault);
        Assert.False(panel.HasEffects);

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        var effects = With(CustomWidth(), CustomBassMono());
        panel.LoadPreferences(effects);
        Assert.Equal(0, changes);
        Assert.Equal(1.5m, width.Value);
        Assert.False(normalize.Checked);
        Assert.True(invertLeft.Checked);
        Assert.False(invertRight.Checked);
        Assert.True(bassMono.Checked);
        Assert.Equal(80, crossover.Value);
        Assert.True(effects.SameAs(panel.CapturePreferences()));

        width.Value = .5m;
        normalize.Checked = true;
        invertLeft.Checked = false;
        invertRight.Checked = true;
        bassMono.Checked = false;
        crossover.Value = 200;
        Assert.Equal(6, changes);
        var captured = panel.CapturePreferences();
        Assert.True(new StereoWidthPreferences(.5, false, true, true).SameAs(captured.Width));
        Assert.True(new StereoBassMonoPreferences(false, 200).SameAs(captured.BassMono));
        Assert.True(captured.ToDsp().HasStereoWidth);
        // Desligados, os graves mono ficam fora da cadeia, mas o corte continua lembrado.
        Assert.False(captured.ToDsp().HasStereoBassMono);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("StereoWidth")]
    [InlineData("InvertLeftPolarity")]
    [InlineData("InvertRightPolarity")]
    [InlineData("BassMono")]
    public Task EachControlAloneMakesThePanelReportEffects(string key) => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        if (key == "StereoWidth") Control<NumericUpDown>(panel, key).Value = 1.25m;
        else Control<CheckBox>(panel, key).Checked = true;

        Assert.True(panel.HasEffects);
        var dsp = panel.CapturePreferences().ToDsp();
        Assert.Equal(key != "BassMono", dsp.HasStereoWidth);
        Assert.Equal(key == "BassMono", dsp.HasStereoBassMono);
        Assert.False(dsp.HasStereoImage);
        Assert.False(dsp.Equalizer.Enabled);
        Assert.False(dsp.Compressor.Enabled);
        Assert.False(dsp.Limiter.Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task NormalizationOrCrossoverAloneDoNotTurnEffectsOn() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        Control<CheckBox>(panel, "NormalizeWidth").Checked = false;
        Control<NumericUpDown>(panel, "BassMonoCrossover").Value = 250;

        Assert.False(panel.HasEffects);
        var captured = panel.CapturePreferences();
        Assert.False(captured.Width.IsDefault);
        Assert.False(captured.BassMono.IsDefault);
        Assert.False(captured.ToDsp().Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ImportingAPresetKeepsWidthAndBassMono() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "fone.txt");
        File.WriteAllText(path, "Preamp: -3 dB\nFilter 1: ON PK Fc 250 Hz Gain -2 dB Q 1.5\n", new UTF8Encoding(false));
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) => true);
        using var host = Show(panel);
        panel.LoadPreferences(With(CustomWidth(), CustomBassMono()));

        Control<Button>(panel, "ImportPreset").PerformClick();

        var captured = panel.CapturePreferences();
        Assert.Equal(-3, captured.PreampDb);
        Assert.Equal(new ParametricFilterSettings(ParametricFilterType.Peak, 250, -2, 1.5), Assert.Single(captured.Filters));
        Assert.True(CustomWidth().SameAs(captured.Width));
        Assert.True(CustomBassMono().SameAs(captured.BassMono));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ControlsFitTheMinimumPreviewWidthInEveryLanguage() => PreferencesUiTests.OnSta(async () =>
    {
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in new[] { "pt-BR", "en-US", "es-ES" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                await AssertControlsFit(language);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    });

    private static async Task AssertControlsFit(string language)
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        host.ClientSize = new Size(480, 620);
        // O painel confere o próprio layout pelo laço de mensagens depois do redimensionamento (CI-T17).
        await Task.Yield();
        var area = panel.RectangleToScreen(panel.ClientRectangle);
        foreach (string key in new[]
                 {
                     "StereoWidth", "NormalizeWidth", "InvertLeftPolarity", "InvertRightPolarity", "BassMono", "BassMonoCrossover"
                 })
        {
            var control = PreferencesUiTests.Descendants(panel)
                .Single(item => item.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));
            Assert.True(control.Visible, key);
            var bounds = control.RectangleToScreen(control.ClientRectangle);
            Assert.True(bounds.Width > 0 && bounds.Height > 0, key);
            Assert.True(area.Contains(bounds),
                LayoutOverflowDiagnostics.Message(language + " " + key, control, area, bounds));
        }
        Assert.NotEmpty(StudioStrings.Get("AdvancedPreview.StereoWidthNote"));
    }

    private static T Control<T>(Control root, string key) where T : Control =>
        PreferencesUiTests.Descendants(root).OfType<T>()
            .Single(control => control.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));

    private static Form Show(Control panel)
    {
        var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        // CI-T16: exibe com o layout suspenso, pelo mesmo LayoutBatch que o MicrophoneTestPanel usa para
        // mostrar o painel avançado (CI-T14). Em AdvancedPreviewCostMeasurementTests (CI 49068901801) os
        // Bounds finais ficaram idênticos e a subfase mostrar caiu de ≈2,0–2,4 s para ≈0,14–0,16 s por
        // montagem. Asserções, prazos e critérios não mudam.
        LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
        return host;
    }
}
