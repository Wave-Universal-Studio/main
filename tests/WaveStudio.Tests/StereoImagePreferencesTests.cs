using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Controles e persistência da imagem estéreo (F10-I8): campo opcional `stereoImage` dentro de `advancedEffects`
// no esquema atual e no perfil portátil 1, gravado só quando difere do padrão, e seção no painel avançado.
// Arquivos sintéticos em pasta temporária exclusiva; nenhum dispositivo, rota ou áudio é usado.
// Esta classe só lê e grava preferências (sem formulário nem STA) e roda em paralelo; os testes do painel
// ficam em StereoImagePanelUiTests, na coleção serial "MainForm UI" (CI-T15, mesma separação da EFX-I17).
// No Debug lento do CI 49065192354 (prazo global de 330 s estourado, 0 falhas) a coleção serial somou
// 142 s e esta classe inteira somou 17,0 s (31 casos) nela. Nenhum caso, asserção ou prazo muda: só sai do
// caminho crítico serial o que não monta UI.
public sealed class StereoImagePreferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] StereoFields =
        ["swapChannels", "crossfeedLevel", "crossfeedCutoffHz", "mono", "crossfeedDelayMicroseconds"];

    internal static StereoImagePreferences Custom() => new(true, .35, 900, false, 300);

    internal static AdvancedEffectsPreferences WithImage(StereoImagePreferences image) =>
        new(new(true, [new(ParametricFilterType.Peak, 1000, 3)], -2), new(true, -24, 4, 15, 180), new(true, -2, 90), image);

    [Fact]
    public void DefaultImageIsOffAndIsNotWritten()
    {
        var preferences = new AdvancedEffectsPreferences();
        Assert.True(preferences.Image.IsDefault);
        Assert.False(preferences.Image.IsActive);
        Assert.Null(preferences.StereoImage);
        Assert.Null(preferences.ToDsp().StereoImage);
        Assert.False(preferences.ToDsp().Enabled);
        Assert.False(preferences.HasEffects);

        byte[] bytes = SettingsJson.Encode(new StudioSettings());
        Assert.DoesNotContain("stereoImage", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        // Um objeto explícito igual ao padrão é aceito e volta a ser omitido na próxima gravação.
        var root = JsonNode.Parse(bytes)!.AsObject();
        root["advancedEffects"]!["stereoImage"] = new JsonObject
        {
            ["swapChannels"] = false, ["crossfeedLevel"] = 0, ["crossfeedCutoffHz"] = 700, ["mono"] = false,
            ["crossfeedDelayMicroseconds"] = 0
        };
        var decoded = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.True(decoded.AdvancedEffects.Image.IsDefault);
        Assert.Equal(bytes, SettingsJson.Encode(decoded));
    }

    [Fact]
    public async Task CustomImageIsSavedWithAllFieldsAndReachesTheEffectsChain()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        var effects = WithImage(Custom());

        Assert.True((await store.SaveAsync(new StudioSettings { AdvancedEffects = effects }, Token)).Success);

        var root = JsonNode.Parse(File.ReadAllBytes(directory.FilePath))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, (int)root["schemaVersion"]!);
        var image = root["advancedEffects"]!["stereoImage"]!.AsObject();
        Assert.Equal(StereoFields, image.Select(property => property.Key).ToArray());
        Assert.True((bool)image["swapChannels"]!);
        Assert.Equal(.35, (double)image["crossfeedLevel"]!);
        Assert.Equal(900, (double)image["crossfeedCutoffHz"]!);
        Assert.False((bool)image["mono"]!);
        Assert.Equal(300, (double)image["crossfeedDelayMicroseconds"]!);

        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        var loaded = reopened.Settings.AdvancedEffects;
        Assert.True(effects.SameAs(loaded));
        Assert.True(Custom().SameAs(loaded.Image));
        var dsp = loaded.ToDsp();
        Assert.True(dsp.HasStereoImage);
        var stereo = Assert.IsType<StereoImageSettings>(dsp.StereoImage);
        Assert.True(stereo.SwapChannels);
        Assert.Equal(.35, stereo.CrossfeedLevel);
        Assert.Equal(900, stereo.CrossfeedCutoffHz);
        Assert.Equal(300, stereo.CrossfeedDelayMicroseconds);
        Assert.True(loaded.HasEffects);
        // Só a imagem difere: SameAs percebe a mudança, para a preferência ser gravada.
        Assert.False(effects.SameAs(WithImage(new(true, .35, 900, false, 310))));
        Assert.False(effects.SameAs(WithImage(new())));
    }

    [Fact]
    public void InactiveImageKeepsItsCrossfeedSettingsButStaysOutOfTheChain()
    {
        var image = new StereoImagePreferences(false, 0, 1200, false, 500);
        var effects = new AdvancedEffectsPreferences(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off, image);

        Assert.False(image.IsActive);
        Assert.False(image.IsDefault);
        Assert.Null(effects.ToDsp().StereoImage);
        Assert.False(effects.ToDsp().Enabled);
        Assert.False(effects.HasEffects);
        var decoded = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { AdvancedEffects = effects }));
        Assert.True(image.SameAs(decoded.AdvancedEffects.Image));
    }

    [Theory]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, .5)]
    public void EachStageAloneTurnsTheImageOn(bool swap, bool mono, double level)
    {
        var effects = new AdvancedEffectsPreferences(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off,
            new(swap, level, StereoImageSettings.DefaultCrossfeedCutoffHz, mono, 0));
        Assert.True(effects.HasEffects);
        Assert.True(effects.ToDsp().Enabled);
        Assert.True(effects.ToDsp().HasStereoImage);
    }

    [Theory]
    [InlineData("swapChannels")]
    [InlineData("crossfeedLevel")]
    [InlineData("crossfeedCutoffHz")]
    [InlineData("mono")]
    [InlineData("crossfeedDelayMicroseconds")]
    [InlineData("null")]
    [InlineData("array")]
    [InlineData("levelAboveOne")]
    [InlineData("negativeLevel")]
    [InlineData("cutoffTooLow")]
    [InlineData("cutoffTooHigh")]
    [InlineData("delayTooLong")]
    [InlineData("unknownField")]
    [InlineData("levelAsText")]
    public void IncompleteOrInvalidImageIsRejected(string change)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { AdvancedEffects = WithImage(Custom()) }))!.AsObject();
        Change(root["advancedEffects"]!.AsObject(), change);

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.GetType().Name);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void OlderSchemasCannotCarryTheImage(int version)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { AdvancedEffects = WithImage(Custom()) }))!.AsObject();
        root["schemaVersion"] = version;
        root.Remove("soundboard");
        if (version < 7) root["microphoneVoiceChain"]!.AsObject().Remove("noiseSuppression");
        if (version < 6) root.Remove("microphoneVoiceChain");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        // Sem o campo novo, o mesmo arquivo antigo é aceito e a imagem fica desligada.
        root["advancedEffects"]!.AsObject().Remove("stereoImage");
        var migrated = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(StudioSettings.CurrentVersion, migrated.SchemaVersion);
        Assert.True(migrated.AdvancedEffects.Image.IsDefault);
        Assert.Null(migrated.AdvancedEffects.ToDsp().StereoImage);
    }

    [Fact]
    public async Task PortableProfileCarriesTheImageAndStillReadsProfilesWithoutIt()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string withImage = Path.Combine(directory.Path, "com-imagem.json");
        string without = Path.Combine(directory.Path, "sem-imagem.json");
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings { AdvancedEffects = WithImage(Custom()) },
            withImage, Token)).Success);
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings(), without, Token)).Success);
        Assert.Contains("stereoImage", File.ReadAllText(withImage), StringComparison.Ordinal);
        Assert.DoesNotContain("stereoImage", File.ReadAllText(without), StringComparison.Ordinal);

        var read = await SettingsStore.ReadPortableProfileAsync(withImage, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        var profile = Assert.IsType<PortableProfile>(read.Profile);
        Assert.True(Custom().SameAs(profile.AdvancedEffects.Image));
        Assert.True(Custom().SameAs(profile.ApplyTo(new StudioSettings()).AdvancedEffects.Image));

        var old = await SettingsStore.ReadPortableProfileAsync(without, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, old.Status);
        Assert.True(Assert.IsType<PortableProfile>(old.Profile).AdvancedEffects.Image.IsDefault);
    }

    [Theory]
    [InlineData("crossfeedCutoffHz")]
    [InlineData("null")]
    [InlineData("levelAboveOne")]
    public async Task PortableProfileRejectsAnIncompleteImageWithoutChangingTheFile(string change)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "perfil.json");
        var node = JsonNode.Parse(SettingsJson.EncodePortable(PortableProfile.From(
            new StudioSettings { AdvancedEffects = WithImage(Custom()) })))!.AsObject();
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
        var image = effects["stereoImage"]!.AsObject();
        switch (change)
        {
            case "null": effects["stereoImage"] = null; break;
            case "array": effects["stereoImage"] = new JsonArray(); break;
            case "levelAboveOne": image["crossfeedLevel"] = 1.5; break;
            case "negativeLevel": image["crossfeedLevel"] = -.1; break;
            case "cutoffTooLow": image["crossfeedCutoffHz"] = 200; break;
            case "cutoffTooHigh": image["crossfeedCutoffHz"] = 2500; break;
            case "delayTooLong": image["crossfeedDelayMicroseconds"] = 800; break;
            case "unknownField": image["hrtf"] = true; break;
            case "levelAsText": image["crossfeedLevel"] = ".5"; break;
            default: Assert.True(image.Remove(change)); break;
        }
    }
}

// Seção Imagem estéreo do painel avançado (F10-I8). Na coleção serial "MainForm UI" (F10-I10): os testes de STA
// montam o painel avançado inteiro, três vezes no teste de idiomas, e, na fase paralela em runners de 2 núcleos,
// disputam a CPU com as demais classes (Release do CI 48284048163: prazo de 20 s do OnSta estourado duas vezes
// em ImageControlsFitTheMinimumPreviewWidthInEveryLanguage). Prazos, asserções e critérios não mudam; o prazo
// de 20 s segue valendo como guarda contra travamento real da UI.
[Collection("MainForm UI")]
public sealed class StereoImagePanelUiTests
{
    private static StereoImagePreferences Custom() => StereoImagePreferencesTests.Custom();

    private static AdvancedEffectsPreferences WithImage(StereoImagePreferences image) =>
        StereoImagePreferencesTests.WithImage(image);

    [Fact]
    public Task PanelStartsOffLoadsAndCapturesTheImage() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        var swap = Control<CheckBox>(panel, "SwapChannels");
        var mono = Control<CheckBox>(panel, "MonoMix");
        var level = Control<NumericUpDown>(panel, "CrossfeedLevel");
        var cutoff = Control<NumericUpDown>(panel, "CrossfeedCutoff");
        var delay = Control<NumericUpDown>(panel, "CrossfeedDelay");

        Assert.False(swap.Checked);
        Assert.False(mono.Checked);
        Assert.Equal(0, level.Value);
        Assert.Equal((decimal)StereoImageSettings.DefaultCrossfeedCutoffHz, cutoff.Value);
        Assert.Equal(0, delay.Value);
        Assert.Equal((decimal)StereoImageSettings.MaximumCrossfeedCutoffHz, cutoff.Maximum);
        Assert.Equal((decimal)StereoImageSettings.MaximumCrossfeedDelayMicroseconds, delay.Maximum);
        Assert.True(panel.CapturePreferences().Image.IsDefault);
        Assert.False(panel.HasEffects);

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        var effects = WithImage(Custom());
        panel.LoadPreferences(effects);
        Assert.Equal(0, changes);
        Assert.True(swap.Checked);
        Assert.Equal(.35m, level.Value);
        Assert.Equal(900, cutoff.Value);
        Assert.Equal(300, delay.Value);
        Assert.True(effects.SameAs(panel.CapturePreferences()));

        swap.Checked = false;
        level.Value = 0;
        Assert.False(panel.CapturePreferences().Image.IsActive);
        mono.Checked = true;
        cutoff.Value = 1500;
        delay.Value = 650;
        level.Value = .8m;
        Assert.Equal(6, changes);
        var captured = panel.CapturePreferences().Image;
        Assert.True(new StereoImagePreferences(false, .8, 1500, true, 650).SameAs(captured));
        Assert.True(captured.IsActive);
        // Com mono ligado o crossfeed não é aplicado, mas seus ajustes continuam lembrados.
        Assert.False(captured.ToDsp().HasCrossfeed);
        return Task.CompletedTask;
    });

    [Fact]
    public Task OnlyTheImageMakesThePanelReportEffects() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        Control<CheckBox>(panel, "SwapChannels").Checked = true;

        Assert.True(panel.HasEffects);
        var dsp = panel.CapturePreferences().ToDsp();
        Assert.True(dsp.HasStereoImage);
        Assert.False(dsp.Equalizer.Enabled);
        Assert.False(dsp.Compressor.Enabled);
        Assert.False(dsp.Limiter.Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ImportingAPresetKeepsTheImage() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "fone.txt");
        File.WriteAllText(path, "Preamp: -3 dB\nFilter 1: ON PK Fc 250 Hz Gain -2 dB Q 1.5\n", new UTF8Encoding(false));
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) => true);
        using var host = Show(panel);
        panel.LoadPreferences(WithImage(Custom()));

        Control<Button>(panel, "ImportPreset").PerformClick();

        var captured = panel.CapturePreferences();
        Assert.Equal(-3, captured.PreampDb);
        Assert.Equal(new ParametricFilterSettings(ParametricFilterType.Peak, 250, -2, 1.5), Assert.Single(captured.Filters));
        Assert.True(Custom().SameAs(captured.Image));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ImageControlsFitTheMinimumPreviewWidthInEveryLanguage() => PreferencesUiTests.OnSta(async () =>
    {
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in new[] { "pt-BR", "en-US", "es-ES" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                await AssertImageControlsFit(language);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    });

    private static async Task AssertImageControlsFit(string language)
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        host.ClientSize = new Size(480, 620);
        // O painel confere o próprio layout pelo laço de mensagens depois do redimensionamento (CI-T17).
        await Task.Yield();
        var area = panel.RectangleToScreen(panel.ClientRectangle);
        foreach (string key in new[] { "SwapChannels", "MonoMix", "CrossfeedLevel", "CrossfeedCutoff", "CrossfeedDelay" })
        {
            var control = PreferencesUiTests.Descendants(panel)
                .Single(item => item.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));
            Assert.True(control.Visible, key);
            var bounds = control.RectangleToScreen(control.ClientRectangle);
            Assert.True(bounds.Width > 0 && bounds.Height > 0, key);
            Assert.True(area.Contains(bounds),
                LayoutOverflowDiagnostics.Message(language + " " + key, control, area, bounds));
        }
        Assert.NotEmpty(StudioStrings.Get("AdvancedPreview.StereoImageNote"));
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
