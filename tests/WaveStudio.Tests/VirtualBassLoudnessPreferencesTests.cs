using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Controles e persistência do virtual bass e da normalização de loudness (EFX-I17): campos opcionais
// `virtualBass` e `loudness` dentro de `advancedEffects` no esquema atual e no perfil portátil 1, gravados só
// quando diferem do padrão, a seção Grave virtual e as linhas da normalização na seção Dinâmica do painel
// avançado. Arquivos sintéticos em pasta temporária exclusiva; nenhum dispositivo, rota ou áudio é usado.
// Esta classe só lê e grava preferências (sem formulário nem STA) e roda em paralelo; os testes do painel
// ficam em VirtualBassLoudnessPanelUiTests, na coleção serial "MainForm UI". A separação mantém fora do
// caminho crítico serial os casos que não montam UI (no CI 49063676888 o Debug estourou o prazo global de
// 330 s num runner lento; o Release levou 3m38s e a classe inteira somou 16,5 s na coleção serial).
public sealed class VirtualBassLoudnessPreferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] VirtualBassFields = ["enabled", "cutoffHz", "harmonicsDb", "removeOriginalLows"];

    private static readonly string[] LoudnessFields =
        ["enabled", "targetLufs", "maxBoostDb", "maxCutDb", "adjustDbPerSecond", "ceilingDb", "releaseMs"];

    internal static VirtualBassPreferences CustomBass() => new(true, 80, 6, true);

    internal static LoudnessPreferences CustomLoudness() => new(true, -14, 9, 6, 2, -2, 120);

    internal static AdvancedEffectsPreferences With(VirtualBassPreferences? virtualBass, LoudnessPreferences? loudness) =>
        new(new(true, [new(ParametricFilterType.Peak, 1000, 3)], -2), new(true, -24, 4, 15, 180), new(true, -2, 90),
            null, null, null, null, null, virtualBass, loudness);

    private static AdvancedEffectsPreferences Only(VirtualBassPreferences? virtualBass, LoudnessPreferences? loudness) =>
        new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off, null, null, null, null, null,
            virtualBass, loudness);

    [Fact]
    public void DefaultsAreOffAndAreNotWritten()
    {
        var preferences = new AdvancedEffectsPreferences();
        var bass = preferences.VirtualBassEffect;
        var loudness = preferences.LoudnessEffect;
        Assert.True(bass.IsDefault);
        Assert.True(loudness.IsDefault);
        Assert.False(bass.IsActive);
        Assert.False(loudness.IsActive);
        Assert.False(bass.Enabled);
        Assert.Equal(VirtualBassSettings.Off.CutoffHz, bass.CutoffHz);
        Assert.Equal(VirtualBassSettings.Off.HarmonicsDb, bass.HarmonicsDb);
        Assert.False(bass.RemoveOriginalLows);
        Assert.False(loudness.Enabled);
        Assert.Equal(LoudnessNormalizerSettings.Off.TargetLufs, loudness.TargetLufs);
        Assert.Equal(LoudnessNormalizerSettings.Off.MaxBoostDb, loudness.MaxBoostDb);
        Assert.Equal(LoudnessNormalizerSettings.Off.MaxCutDb, loudness.MaxCutDb);
        Assert.Equal(LoudnessNormalizerSettings.Off.AdjustDbPerSecond, loudness.AdjustDbPerSecond);
        Assert.Equal(LoudnessNormalizerSettings.Off.CeilingDb, loudness.CeilingDb);
        Assert.Equal(LoudnessNormalizerSettings.Off.ReleaseMs, loudness.ReleaseMs);
        Assert.Null(preferences.VirtualBass);
        Assert.Null(preferences.Loudness);
        Assert.Null(preferences.ToDsp().VirtualBass);
        Assert.Null(preferences.ToDsp().Loudness);
        Assert.False(preferences.ToDsp().Enabled);
        Assert.False(preferences.HasEffects);

        byte[] bytes = SettingsJson.Encode(new StudioSettings());
        var root = JsonNode.Parse(bytes)!.AsObject();
        var advanced = root["advancedEffects"]!.AsObject();
        Assert.False(advanced.ContainsKey("virtualBass"));
        Assert.False(advanced.ContainsKey("loudness"));
        // Objetos explícitos iguais ao padrão são aceitos e voltam a ser omitidos na próxima gravação.
        advanced["virtualBass"] = new JsonObject
        {
            ["enabled"] = false, ["cutoffHz"] = 100, ["harmonicsDb"] = 0, ["removeOriginalLows"] = false
        };
        advanced["loudness"] = new JsonObject
        {
            ["enabled"] = false, ["targetLufs"] = -16, ["maxBoostDb"] = 12, ["maxCutDb"] = 12, ["adjustDbPerSecond"] = 3,
            ["ceilingDb"] = -1, ["releaseMs"] = 80
        };
        var decoded = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.True(decoded.AdvancedEffects.VirtualBassEffect.IsDefault);
        Assert.True(decoded.AdvancedEffects.LoudnessEffect.IsDefault);
        Assert.Equal(bytes, SettingsJson.Encode(decoded));
    }

    [Fact]
    public async Task CustomSettingsAreSavedWithAllFieldsAndReachTheEffectsChain()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        var effects = With(CustomBass(), CustomLoudness());

        Assert.True((await store.SaveAsync(new StudioSettings { AdvancedEffects = effects }, Token)).Success);

        var root = JsonNode.Parse(File.ReadAllBytes(directory.FilePath))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, (int)root["schemaVersion"]!);
        var advanced = root["advancedEffects"]!.AsObject();
        Assert.Null(advanced["stereoImage"]);
        Assert.Null(advanced["delay"]);
        Assert.Null(advanced["reverb"]);
        var bass = advanced["virtualBass"]!.AsObject();
        Assert.Equal(VirtualBassFields, bass.Select(property => property.Key).ToArray());
        Assert.True((bool)bass["enabled"]!);
        Assert.Equal(80, (double)bass["cutoffHz"]!);
        Assert.Equal(6, (double)bass["harmonicsDb"]!);
        Assert.True((bool)bass["removeOriginalLows"]!);
        var loudness = advanced["loudness"]!.AsObject();
        Assert.Equal(LoudnessFields, loudness.Select(property => property.Key).ToArray());
        Assert.True((bool)loudness["enabled"]!);
        Assert.Equal(-14, (double)loudness["targetLufs"]!);
        Assert.Equal(9, (double)loudness["maxBoostDb"]!);
        Assert.Equal(6, (double)loudness["maxCutDb"]!);
        Assert.Equal(2, (double)loudness["adjustDbPerSecond"]!);
        Assert.Equal(-2, (double)loudness["ceilingDb"]!);
        Assert.Equal(120, (double)loudness["releaseMs"]!);

        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        var loaded = reopened.Settings.AdvancedEffects;
        Assert.True(effects.SameAs(loaded));
        Assert.True(CustomBass().SameAs(loaded.VirtualBassEffect));
        Assert.True(CustomLoudness().SameAs(loaded.LoudnessEffect));
        Assert.True(loaded.HasEffects);
        var dsp = loaded.ToDsp();
        Assert.True(dsp.HasVirtualBass);
        Assert.True(dsp.HasLoudness);
        Assert.False(dsp.HasDelay);
        Assert.False(dsp.HasReverb);
        Assert.False(dsp.HasStereoImage);
        var bassSettings = Assert.IsType<VirtualBassSettings>(dsp.VirtualBass);
        Assert.True(bassSettings.Enabled);
        Assert.Equal(80, bassSettings.CutoffHz);
        Assert.Equal(6, bassSettings.HarmonicsDb);
        Assert.True(bassSettings.RemoveOriginalLows);
        var loudnessSettings = Assert.IsType<LoudnessNormalizerSettings>(dsp.Loudness);
        Assert.True(loudnessSettings.Enabled);
        Assert.Equal(-14, loudnessSettings.TargetLufs);
        Assert.Equal(9, loudnessSettings.MaxBoostDb);
        Assert.Equal(6, loudnessSettings.MaxCutDb);
        Assert.Equal(2, loudnessSettings.AdjustDbPerSecond);
        Assert.Equal(-2, loudnessSettings.CeilingDb);
        Assert.Equal(120, loudnessSettings.ReleaseMs);

        // Cada campo sozinho muda SameAs, para a preferência ser gravada.
        Assert.False(effects.SameAs(With(new(false, 80, 6, true), CustomLoudness())));
        Assert.False(effects.SameAs(With(new(true, 85, 6, true), CustomLoudness())));
        Assert.False(effects.SameAs(With(new(true, 80, 6.5, true), CustomLoudness())));
        Assert.False(effects.SameAs(With(new(true, 80, 6, false), CustomLoudness())));
        Assert.False(effects.SameAs(With(CustomBass(), new(false, -14, 9, 6, 2, -2, 120))));
        Assert.False(effects.SameAs(With(CustomBass(), new(true, -14.5, 9, 6, 2, -2, 120))));
        Assert.False(effects.SameAs(With(CustomBass(), new(true, -14, 9.5, 6, 2, -2, 120))));
        Assert.False(effects.SameAs(With(CustomBass(), new(true, -14, 9, 6.5, 2, -2, 120))));
        Assert.False(effects.SameAs(With(CustomBass(), new(true, -14, 9, 6, 2.5, -2, 120))));
        Assert.False(effects.SameAs(With(CustomBass(), new(true, -14, 9, 6, 2, -2.5, 120))));
        Assert.False(effects.SameAs(With(CustomBass(), new(true, -14, 9, 6, 2, -2, 125))));
        Assert.False(effects.SameAs(With(null, null)));
    }

    [Fact]
    public void DisabledSettingsAreRememberedButStayOutOfTheChain()
    {
        var bass = new VirtualBassPreferences(false, 150, -12, true);
        var loudness = new LoudnessPreferences(false, -23, 0, 18, 10, -6, 300);
        var effects = Only(bass, loudness);

        Assert.False(bass.IsActive);
        Assert.False(bass.IsDefault);
        Assert.False(loudness.IsActive);
        Assert.False(loudness.IsDefault);
        Assert.Null(effects.ToDsp().VirtualBass);
        Assert.Null(effects.ToDsp().Loudness);
        Assert.False(effects.ToDsp().Enabled);
        Assert.False(effects.HasEffects);
        var decoded = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { AdvancedEffects = effects }));
        Assert.True(bass.SameAs(decoded.AdvancedEffects.VirtualBassEffect));
        Assert.True(loudness.SameAs(decoded.AdvancedEffects.LoudnessEffect));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachStageAloneTurnsTheEffectsOn(bool bassOnly)
    {
        // Os padrões DSP já agem quando a etapa é ligada: a intensidade 0 dB do virtual bass soma harmônicos e a
        // normalização ligada sempre mede e mantém o teto.
        var effects = bassOnly ? Only(new(true, 100, 0, false), null) : Only(null, new(true, -16, 12, 12, 3, -1, 80));
        Assert.True(effects.HasEffects);
        var dsp = effects.ToDsp();
        Assert.True(dsp.Enabled);
        Assert.Equal(bassOnly, dsp.HasVirtualBass);
        Assert.Equal(!bassOnly, dsp.HasLoudness);
        Assert.False(dsp.HasDelay);
        Assert.False(dsp.HasReverb);
        Assert.False(dsp.HasStereoImage);
        Assert.False(dsp.Equalizer.Enabled);
        Assert.False(dsp.Compressor.Enabled);
        Assert.False(dsp.Limiter.Enabled);
    }

    [Fact]
    public void RangesAreValidatedEvenWhileDisabled()
    {
        // Um arquivo nunca guarda um valor que a DSP recusaria, mesmo com a etapa desligada.
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassPreferences(false, 39, 0, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassPreferences(false, 100, 12.5, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessPreferences(false, -31, 12, 12, 3, -1, 80));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessPreferences(false, -16, 12, 12, 3, .1, 80));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LoudnessPreferences(false, -16, 12, 12, 3, -1, double.NaN));
        // Os extremos das faixas expostas aos controles são aceitos.
        _ = new VirtualBassPreferences(true, VirtualBassSettings.MinimumCutoffHz, VirtualBassSettings.MinimumHarmonicsDb, true);
        _ = new VirtualBassPreferences(true, VirtualBassSettings.MaximumCutoffHz, VirtualBassSettings.MaximumHarmonicsDb, false);
        _ = new LoudnessPreferences(true, LoudnessNormalizerSettings.MinimumTargetLufs, 0, 0,
            LoudnessNormalizerSettings.MinimumAdjustDbPerSecond, LoudnessNormalizerSettings.MinimumCeilingDb,
            LoudnessNormalizerSettings.MinimumReleaseMs);
        _ = new LoudnessPreferences(true, LoudnessNormalizerSettings.MaximumTargetLufs,
            LoudnessNormalizerSettings.MaximumGainChangeDb, LoudnessNormalizerSettings.MaximumGainChangeDb,
            LoudnessNormalizerSettings.MaximumAdjustDbPerSecond, LoudnessNormalizerSettings.MaximumCeilingDb,
            LoudnessNormalizerSettings.MaximumReleaseMs);
    }

    [Theory]
    [InlineData("virtualBass.enabled")]
    [InlineData("virtualBass.cutoffHz")]
    [InlineData("virtualBass.harmonicsDb")]
    [InlineData("virtualBass.removeOriginalLows")]
    [InlineData("loudness.enabled")]
    [InlineData("loudness.targetLufs")]
    [InlineData("loudness.maxBoostDb")]
    [InlineData("loudness.maxCutDb")]
    [InlineData("loudness.adjustDbPerSecond")]
    [InlineData("loudness.ceilingDb")]
    [InlineData("loudness.releaseMs")]
    [InlineData("virtualBassNull")]
    [InlineData("loudnessNull")]
    [InlineData("virtualBassArray")]
    [InlineData("loudnessArray")]
    [InlineData("cutoffTooLow")]
    [InlineData("cutoffTooHigh")]
    [InlineData("harmonicsTooLow")]
    [InlineData("harmonicsTooHigh")]
    [InlineData("disabledBassCutoffTooHigh")]
    [InlineData("targetTooLow")]
    [InlineData("targetTooHigh")]
    [InlineData("boostTooHigh")]
    [InlineData("negativeCut")]
    [InlineData("speedTooLow")]
    [InlineData("speedTooHigh")]
    [InlineData("ceilingAboveZero")]
    [InlineData("releaseTooLong")]
    [InlineData("disabledLoudnessTargetTooLow")]
    [InlineData("virtualBassUnknownField")]
    [InlineData("loudnessUnknownField")]
    [InlineData("removeLowsAsText")]
    [InlineData("targetNull")]
    public void IncompleteOrInvalidSettingsAreRejected(string change)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings
        {
            AdvancedEffects = With(CustomBass(), CustomLoudness())
        }))!.AsObject();
        Change(root["advancedEffects"]!.AsObject(), change);

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.GetType().Name);
    }

    [Theory]
    [InlineData(5, "virtualBass")]
    [InlineData(6, "virtualBass")]
    [InlineData(7, "virtualBass")]
    [InlineData(5, "loudness")]
    [InlineData(6, "loudness")]
    [InlineData(7, "loudness")]
    public void OlderSchemasCannotCarryTheNewFields(int version, string field)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings
        {
            AdvancedEffects = With(CustomBass(), CustomLoudness())
        }))!.AsObject();
        root["schemaVersion"] = version;
        root.Remove("soundboard");
        if (version < 7) root["microphoneVoiceChain"]!.AsObject().Remove("noiseSuppression");
        if (version < 6) root.Remove("microphoneVoiceChain");
        var effects = root["advancedEffects"]!.AsObject();
        // Só o campo em teste fica no arquivo antigo.
        effects.Remove(field == "virtualBass" ? "loudness" : "virtualBass");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        // Sem o campo novo, o mesmo arquivo antigo é aceito e as duas etapas ficam no padrão.
        effects.Remove(field);
        var migrated = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(StudioSettings.CurrentVersion, migrated.SchemaVersion);
        Assert.True(migrated.AdvancedEffects.VirtualBassEffect.IsDefault);
        Assert.True(migrated.AdvancedEffects.LoudnessEffect.IsDefault);
        Assert.Null(migrated.AdvancedEffects.ToDsp().VirtualBass);
        Assert.Null(migrated.AdvancedEffects.ToDsp().Loudness);
    }

    [Fact]
    public async Task PortableProfileCarriesTheSettingsAndStillReadsProfilesWithoutThem()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string withSettings = Path.Combine(directory.Path, "com-grave-loudness.json");
        string without = Path.Combine(directory.Path, "sem-grave-loudness.json");
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings
        {
            AdvancedEffects = With(CustomBass(), CustomLoudness())
        }, withSettings, Token)).Success);
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings(), without, Token)).Success);
        var exported = JsonNode.Parse(File.ReadAllBytes(withSettings))!["advancedEffects"]!.AsObject();
        Assert.True(exported.ContainsKey("virtualBass"));
        Assert.True(exported.ContainsKey("loudness"));
        var plain = JsonNode.Parse(File.ReadAllBytes(without))!["advancedEffects"]!.AsObject();
        Assert.False(plain.ContainsKey("virtualBass"));
        Assert.False(plain.ContainsKey("loudness"));

        var read = await SettingsStore.ReadPortableProfileAsync(withSettings, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        var profile = Assert.IsType<PortableProfile>(read.Profile);
        Assert.True(CustomBass().SameAs(profile.AdvancedEffects.VirtualBassEffect));
        Assert.True(CustomLoudness().SameAs(profile.AdvancedEffects.LoudnessEffect));
        var applied = profile.ApplyTo(new StudioSettings()).AdvancedEffects;
        Assert.True(CustomBass().SameAs(applied.VirtualBassEffect));
        Assert.True(CustomLoudness().SameAs(applied.LoudnessEffect));

        var old = await SettingsStore.ReadPortableProfileAsync(without, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, old.Status);
        var oldEffects = Assert.IsType<PortableProfile>(old.Profile).AdvancedEffects;
        Assert.True(oldEffects.VirtualBassEffect.IsDefault);
        Assert.True(oldEffects.LoudnessEffect.IsDefault);
    }

    [Theory]
    [InlineData("virtualBass.removeOriginalLows")]
    [InlineData("loudness.releaseMs")]
    [InlineData("loudnessNull")]
    [InlineData("targetTooHigh")]
    public async Task PortableProfileRejectsInvalidSettingsWithoutChangingTheFile(string change)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "perfil.json");
        var node = JsonNode.Parse(SettingsJson.EncodePortable(PortableProfile.From(
            new StudioSettings { AdvancedEffects = With(CustomBass(), CustomLoudness()) })))!.AsObject();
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
        var bass = effects["virtualBass"]!.AsObject();
        var loudness = effects["loudness"]!.AsObject();
        switch (change)
        {
            case "virtualBassNull": effects["virtualBass"] = null; break;
            case "loudnessNull": effects["loudness"] = null; break;
            case "virtualBassArray": effects["virtualBass"] = new JsonArray(); break;
            case "loudnessArray": effects["loudness"] = new JsonArray(); break;
            case "cutoffTooLow": bass["cutoffHz"] = 39; break;
            case "cutoffTooHigh": bass["cutoffHz"] = 201; break;
            case "harmonicsTooLow": bass["harmonicsDb"] = -24.5; break;
            case "harmonicsTooHigh": bass["harmonicsDb"] = 12.5; break;
            case "disabledBassCutoffTooHigh":
                bass["enabled"] = false;
                bass["cutoffHz"] = 250;
                break;
            case "targetTooLow": loudness["targetLufs"] = -31; break;
            case "targetTooHigh": loudness["targetLufs"] = -5; break;
            case "boostTooHigh": loudness["maxBoostDb"] = 25; break;
            case "negativeCut": loudness["maxCutDb"] = -1; break;
            case "speedTooLow": loudness["adjustDbPerSecond"] = .4; break;
            case "speedTooHigh": loudness["adjustDbPerSecond"] = 21; break;
            case "ceilingAboveZero": loudness["ceilingDb"] = .5; break;
            case "releaseTooLong": loudness["releaseMs"] = 501; break;
            case "disabledLoudnessTargetTooLow":
                loudness["enabled"] = false;
                loudness["targetLufs"] = -40;
                break;
            case "virtualBassUnknownField": bass["hrtf"] = true; break;
            case "loudnessUnknownField": loudness["truePeak"] = true; break;
            case "removeLowsAsText": bass["removeOriginalLows"] = "true"; break;
            case "targetNull": loudness["targetLufs"] = null; break;
            default:
                string[] parts = change.Split('.');
                Assert.Equal(2, parts.Length);
                Assert.True((parts[0] == "virtualBass" ? bass : loudness).Remove(parts[1]), change);
                break;
        }
    }
}

// Painel avançado com a seção Grave virtual e as linhas da normalização na seção Dinâmica (EFX-I17). Na
// coleção serial "MainForm UI", como DelayReverbPreferencesTests (EFX-I15): os testes de STA montam o painel
// avançado inteiro, três vezes no teste de idiomas, e rodar em paralelo disputaria a CPU com as demais
// classes de UI. Prazos, asserções e critérios seguem os mesmos das outras classes.
[Collection("MainForm UI")]
public sealed class VirtualBassLoudnessPanelUiTests
{
    private static VirtualBassPreferences CustomBass() => VirtualBassLoudnessPreferencesTests.CustomBass();

    private static LoudnessPreferences CustomLoudness() => VirtualBassLoudnessPreferencesTests.CustomLoudness();

    private static AdvancedEffectsPreferences With(VirtualBassPreferences? virtualBass, LoudnessPreferences? loudness) =>
        VirtualBassLoudnessPreferencesTests.With(virtualBass, loudness);

    [Fact]
    public Task PanelStartsOffLoadsAndCapturesTheSettings() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        var bass = Control<CheckBox>(panel, "EnableVirtualBass");
        var cutoff = Control<NumericUpDown>(panel, "VirtualBassCutoff");
        var harmonics = Control<NumericUpDown>(panel, "VirtualBassHarmonics");
        var removeLows = Control<CheckBox>(panel, "VirtualBassRemoveLows");
        var loudness = Control<CheckBox>(panel, "EnableLoudness");
        var target = Control<NumericUpDown>(panel, "LoudnessTarget");
        var maxBoost = Control<NumericUpDown>(panel, "LoudnessMaxBoost");
        var maxCut = Control<NumericUpDown>(panel, "LoudnessMaxCut");
        var speed = Control<NumericUpDown>(panel, "LoudnessSpeed");
        var ceiling = Control<NumericUpDown>(panel, "LoudnessCeiling");
        var release = Control<NumericUpDown>(panel, "LoudnessRelease");

        Assert.False(bass.Checked);
        Assert.Equal(100, cutoff.Value);
        Assert.Equal((decimal)VirtualBassSettings.MinimumCutoffHz, cutoff.Minimum);
        Assert.Equal((decimal)VirtualBassSettings.MaximumCutoffHz, cutoff.Maximum);
        Assert.Equal(0, harmonics.Value);
        Assert.Equal((decimal)VirtualBassSettings.MinimumHarmonicsDb, harmonics.Minimum);
        Assert.Equal((decimal)VirtualBassSettings.MaximumHarmonicsDb, harmonics.Maximum);
        Assert.False(removeLows.Checked);
        Assert.False(loudness.Checked);
        Assert.Equal(-16, target.Value);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MinimumTargetLufs, target.Minimum);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MaximumTargetLufs, target.Maximum);
        Assert.Equal(12, maxBoost.Value);
        Assert.Equal(0, maxBoost.Minimum);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MaximumGainChangeDb, maxBoost.Maximum);
        Assert.Equal(12, maxCut.Value);
        Assert.Equal(0, maxCut.Minimum);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MaximumGainChangeDb, maxCut.Maximum);
        Assert.Equal(3, speed.Value);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MinimumAdjustDbPerSecond, speed.Minimum);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MaximumAdjustDbPerSecond, speed.Maximum);
        Assert.Equal(-1, ceiling.Value);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MinimumCeilingDb, ceiling.Minimum);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MaximumCeilingDb, ceiling.Maximum);
        Assert.Equal(80, release.Value);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MinimumReleaseMs, release.Minimum);
        Assert.Equal((decimal)LoudnessNormalizerSettings.MaximumReleaseMs, release.Maximum);
        var initial = panel.CapturePreferences();
        Assert.True(initial.VirtualBassEffect.IsDefault);
        Assert.True(initial.LoudnessEffect.IsDefault);
        Assert.False(panel.HasEffects);

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        var effects = With(CustomBass(), CustomLoudness());
        panel.LoadPreferences(effects);
        Assert.Equal(0, changes);
        Assert.True(bass.Checked);
        Assert.Equal(80, cutoff.Value);
        Assert.Equal(6, harmonics.Value);
        Assert.True(removeLows.Checked);
        Assert.True(loudness.Checked);
        Assert.Equal(-14, target.Value);
        Assert.Equal(9, maxBoost.Value);
        Assert.Equal(6, maxCut.Value);
        Assert.Equal(2, speed.Value);
        Assert.Equal(-2, ceiling.Value);
        Assert.Equal(120, release.Value);
        Assert.True(effects.SameAs(panel.CapturePreferences()));

        bass.Checked = false;
        cutoff.Value = 60;
        removeLows.Checked = false;
        loudness.Checked = false;
        target.Value = -20;
        maxCut.Value = 3;
        ceiling.Value = -3;
        release.Value = 200;
        Assert.Equal(8, changes);
        var captured = panel.CapturePreferences();
        Assert.True(new VirtualBassPreferences(false, 60, 6, false).SameAs(captured.VirtualBassEffect));
        Assert.True(new LoudnessPreferences(false, -20, 9, 3, 2, -3, 200).SameAs(captured.LoudnessEffect));
        // Desligados, o virtual bass e a normalização ficam fora da cadeia, mas os ajustes continuam lembrados.
        Assert.False(captured.ToDsp().HasVirtualBass);
        Assert.False(captured.ToDsp().HasLoudness);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("EnableVirtualBass")]
    [InlineData("EnableLoudness")]
    public Task EachSwitchAloneMakesThePanelReportEffects(string key) => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        Control<CheckBox>(panel, key).Checked = true;

        Assert.True(panel.HasEffects);
        var dsp = panel.CapturePreferences().ToDsp();
        Assert.Equal(key == "EnableVirtualBass", dsp.HasVirtualBass);
        Assert.Equal(key == "EnableLoudness", dsp.HasLoudness);
        Assert.False(dsp.HasDelay);
        Assert.False(dsp.HasReverb);
        Assert.False(dsp.HasStereoImage);
        Assert.False(dsp.Equalizer.Enabled);
        Assert.False(dsp.Compressor.Enabled);
        Assert.False(dsp.Limiter.Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SecondaryControlsAloneDoNotTurnEffectsOn() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        Control<NumericUpDown>(panel, "VirtualBassCutoff").Value = 150;
        Control<NumericUpDown>(panel, "VirtualBassHarmonics").Value = 9;
        Control<CheckBox>(panel, "VirtualBassRemoveLows").Checked = true;
        Control<NumericUpDown>(panel, "LoudnessTarget").Value = -10;
        Control<NumericUpDown>(panel, "LoudnessMaxBoost").Value = 20;
        Control<NumericUpDown>(panel, "LoudnessSpeed").Value = 8;
        Control<NumericUpDown>(panel, "LoudnessCeiling").Value = -6;

        Assert.False(panel.HasEffects);
        var captured = panel.CapturePreferences();
        Assert.False(captured.VirtualBassEffect.IsDefault);
        Assert.False(captured.LoudnessEffect.IsDefault);
        Assert.False(captured.ToDsp().Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ImportingAPresetKeepsVirtualBassAndLoudness() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "fone.txt");
        File.WriteAllText(path, "Preamp: -3 dB\nFilter 1: ON PK Fc 250 Hz Gain -2 dB Q 1.5\n", new UTF8Encoding(false));
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) => true);
        using var host = Show(panel);
        panel.LoadPreferences(With(CustomBass(), CustomLoudness()));

        Control<Button>(panel, "ImportPreset").PerformClick();

        var captured = panel.CapturePreferences();
        Assert.Equal(-3, captured.PreampDb);
        Assert.Equal(new ParametricFilterSettings(ParametricFilterType.Peak, 250, -2, 1.5), Assert.Single(captured.Filters));
        Assert.True(CustomBass().SameAs(captured.VirtualBassEffect));
        Assert.True(CustomLoudness().SameAs(captured.LoudnessEffect));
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
                     "EnableVirtualBass", "VirtualBassCutoff", "VirtualBassHarmonics", "VirtualBassRemoveLows",
                     "EnableLoudness", "LoudnessTarget", "LoudnessMaxBoost", "LoudnessMaxCut", "LoudnessSpeed",
                     "LoudnessCeiling", "LoudnessRelease"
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
        Assert.NotEmpty(StudioStrings.Get("AdvancedPreview.VirtualBassNote"));
        Assert.NotEmpty(StudioStrings.Get("AdvancedPreview.LoudnessNote"));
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
