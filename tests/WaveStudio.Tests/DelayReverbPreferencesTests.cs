using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Controles e persistência do delay e do reverb (EFX-I15): campos opcionais `delay` e `reverb` dentro de
// `advancedEffects` no esquema atual e no perfil portátil 1, gravados só quando diferem do padrão, e a seção
// Ambiente do painel avançado. Arquivos sintéticos em pasta temporária exclusiva; nenhum dispositivo, rota
// ou áudio é usado.
// Esta classe só lê e grava preferências (sem formulário nem STA) e roda em paralelo; os testes do painel
// ficam em DelayReverbPanelUiTests, na coleção serial "MainForm UI" (CI-T15, mesma separação da EFX-I17).
// No Debug lento do CI 49065192354 (prazo global de 330 s estourado, 0 falhas) a coleção serial somou
// 142 s e esta classe inteira somou 23,1 s (57 casos) nela. Nenhum caso, asserção ou prazo muda: só sai do
// caminho crítico serial o que não monta UI.
public sealed class DelayReverbPreferencesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] DelayFields =
        ["enabled", "delayMs", "feedback", "mix", "dampingEnabled", "dampingHz", "pingPong"];

    private static readonly string[] ReverbFields =
        ["enabled", "preDelayMs", "roomSize", "decaySeconds", "dampingEnabled", "dampingHz", "tailBalance", "mix"];

    internal static PlaybackDelayPreferences CustomDelay() => new(true, 420, .5, .4, true, 3000, true);

    internal static PlaybackReverbPreferences CustomReverb() => new(true, 20, 1.5, 3, true, 6000, .7, .35);

    internal static AdvancedEffectsPreferences With(PlaybackDelayPreferences? delay, PlaybackReverbPreferences? reverb) =>
        new(new(true, [new(ParametricFilterType.Peak, 1000, 3)], -2), new(true, -24, 4, 15, 180), new(true, -2, 90),
            null, null, null, delay, reverb);

    private static AdvancedEffectsPreferences Only(PlaybackDelayPreferences? delay, PlaybackReverbPreferences? reverb) =>
        new(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off, null, null, null, delay, reverb);

    [Fact]
    public void DefaultsAreOffAndAreNotWritten()
    {
        var preferences = new AdvancedEffectsPreferences();
        var delay = preferences.DelayEffect;
        var reverb = preferences.ReverbEffect;
        Assert.True(delay.IsDefault);
        Assert.True(reverb.IsDefault);
        Assert.False(delay.IsActive);
        Assert.False(reverb.IsActive);
        Assert.False(delay.Enabled);
        Assert.Equal(PlaybackDelaySettings.Off.DelayMs, delay.DelayMs);
        Assert.Equal(PlaybackDelaySettings.Off.Feedback, delay.Feedback);
        Assert.Equal(PlaybackDelaySettings.Off.Mix, delay.Mix);
        Assert.False(delay.DampingEnabled);
        Assert.Equal(PlaybackDelayPreferences.DefaultDampingHz, delay.DampingHz);
        Assert.False(delay.PingPong);
        Assert.False(reverb.Enabled);
        Assert.Equal(PlaybackReverbSettings.Off.PreDelayMs, reverb.PreDelayMs);
        Assert.Equal(PlaybackReverbSettings.Off.RoomSize, reverb.RoomSize);
        Assert.Equal(PlaybackReverbSettings.Off.DecaySeconds, reverb.DecaySeconds);
        Assert.False(reverb.DampingEnabled);
        Assert.Equal(PlaybackReverbPreferences.DefaultDampingHz, reverb.DampingHz);
        Assert.Equal(PlaybackReverbSettings.Off.TailBalance, reverb.TailBalance);
        Assert.Equal(PlaybackReverbSettings.Off.Mix, reverb.Mix);
        Assert.Null(preferences.Delay);
        Assert.Null(preferences.Reverb);
        Assert.Null(preferences.ToDsp().Delay);
        Assert.Null(preferences.ToDsp().Reverb);
        Assert.False(preferences.ToDsp().Enabled);
        Assert.False(preferences.HasEffects);

        byte[] bytes = SettingsJson.Encode(new StudioSettings());
        var root = JsonNode.Parse(bytes)!.AsObject();
        var advanced = root["advancedEffects"]!.AsObject();
        Assert.False(advanced.ContainsKey("delay"));
        Assert.False(advanced.ContainsKey("reverb"));
        // Objetos explícitos iguais ao padrão são aceitos e voltam a ser omitidos na próxima gravação.
        advanced["delay"] = new JsonObject
        {
            ["enabled"] = false, ["delayMs"] = 350, ["feedback"] = .35, ["mix"] = .3, ["dampingEnabled"] = false,
            ["dampingHz"] = 4000, ["pingPong"] = false
        };
        advanced["reverb"] = new JsonObject
        {
            ["enabled"] = false, ["preDelayMs"] = 10, ["roomSize"] = 1, ["decaySeconds"] = 1.5, ["dampingEnabled"] = false,
            ["dampingHz"] = 4000, ["tailBalance"] = .5, ["mix"] = .25
        };
        var decoded = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.True(decoded.AdvancedEffects.DelayEffect.IsDefault);
        Assert.True(decoded.AdvancedEffects.ReverbEffect.IsDefault);
        Assert.Equal(bytes, SettingsJson.Encode(decoded));
    }

    [Fact]
    public async Task CustomSettingsAreSavedWithAllFieldsAndReachTheEffectsChain()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        var effects = With(CustomDelay(), CustomReverb());

        Assert.True((await store.SaveAsync(new StudioSettings { AdvancedEffects = effects }, Token)).Success);

        var root = JsonNode.Parse(File.ReadAllBytes(directory.FilePath))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, (int)root["schemaVersion"]!);
        var advanced = root["advancedEffects"]!.AsObject();
        Assert.Null(advanced["stereoImage"]);
        Assert.Null(advanced["stereoWidth"]);
        Assert.Null(advanced["stereoBassMono"]);
        var delay = advanced["delay"]!.AsObject();
        Assert.Equal(DelayFields, delay.Select(property => property.Key).ToArray());
        Assert.True((bool)delay["enabled"]!);
        Assert.Equal(420, (double)delay["delayMs"]!);
        Assert.Equal(.5, (double)delay["feedback"]!);
        Assert.Equal(.4, (double)delay["mix"]!);
        Assert.True((bool)delay["dampingEnabled"]!);
        Assert.Equal(3000, (double)delay["dampingHz"]!);
        Assert.True((bool)delay["pingPong"]!);
        var reverb = advanced["reverb"]!.AsObject();
        Assert.Equal(ReverbFields, reverb.Select(property => property.Key).ToArray());
        Assert.True((bool)reverb["enabled"]!);
        Assert.Equal(20, (double)reverb["preDelayMs"]!);
        Assert.Equal(1.5, (double)reverb["roomSize"]!);
        Assert.Equal(3, (double)reverb["decaySeconds"]!);
        Assert.True((bool)reverb["dampingEnabled"]!);
        Assert.Equal(6000, (double)reverb["dampingHz"]!);
        Assert.Equal(.7, (double)reverb["tailBalance"]!);
        Assert.Equal(.35, (double)reverb["mix"]!);

        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        var loaded = reopened.Settings.AdvancedEffects;
        Assert.True(effects.SameAs(loaded));
        Assert.True(CustomDelay().SameAs(loaded.DelayEffect));
        Assert.True(CustomReverb().SameAs(loaded.ReverbEffect));
        Assert.True(loaded.HasEffects);
        var dsp = loaded.ToDsp();
        Assert.True(dsp.HasDelay);
        Assert.True(dsp.HasReverb);
        Assert.False(dsp.HasStereoImage);
        Assert.False(dsp.HasStereoWidth);
        Assert.False(dsp.HasStereoBassMono);
        var delaySettings = Assert.IsType<PlaybackDelaySettings>(dsp.Delay);
        Assert.True(delaySettings.Enabled);
        Assert.Equal(420, delaySettings.DelayMs);
        Assert.Equal(.5, delaySettings.Feedback);
        Assert.Equal(.4, delaySettings.Mix);
        Assert.Equal<double?>(3000, delaySettings.DampingHz);
        Assert.True(delaySettings.PingPong);
        var reverbSettings = Assert.IsType<PlaybackReverbSettings>(dsp.Reverb);
        Assert.True(reverbSettings.Enabled);
        Assert.Equal(20, reverbSettings.PreDelayMs);
        Assert.Equal(1.5, reverbSettings.RoomSize);
        Assert.Equal(3, reverbSettings.DecaySeconds);
        Assert.Equal<double?>(6000, reverbSettings.DampingHz);
        Assert.Equal(.7, reverbSettings.TailBalance);
        Assert.Equal(.35, reverbSettings.Mix);

        // Cada campo sozinho muda SameAs, para a preferência ser gravada.
        Assert.False(effects.SameAs(With(new(false, 420, .5, .4, true, 3000, true), CustomReverb())));
        Assert.False(effects.SameAs(With(new(true, 430, .5, .4, true, 3000, true), CustomReverb())));
        Assert.False(effects.SameAs(With(new(true, 420, .55, .4, true, 3000, true), CustomReverb())));
        Assert.False(effects.SameAs(With(new(true, 420, .5, .45, true, 3000, true), CustomReverb())));
        Assert.False(effects.SameAs(With(new(true, 420, .5, .4, false, 3000, true), CustomReverb())));
        Assert.False(effects.SameAs(With(new(true, 420, .5, .4, true, 3100, true), CustomReverb())));
        Assert.False(effects.SameAs(With(new(true, 420, .5, .4, true, 3000, false), CustomReverb())));
        Assert.False(effects.SameAs(With(CustomDelay(), new(false, 20, 1.5, 3, true, 6000, .7, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 21, 1.5, 3, true, 6000, .7, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 20, 1.55, 3, true, 6000, .7, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 20, 1.5, 3.1, true, 6000, .7, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 20, 1.5, 3, false, 6000, .7, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 20, 1.5, 3, true, 6100, .7, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 20, 1.5, 3, true, 6000, .75, .35))));
        Assert.False(effects.SameAs(With(CustomDelay(), new(true, 20, 1.5, 3, true, 6000, .7, .4))));
        Assert.False(effects.SameAs(With(null, null)));
    }

    [Fact]
    public void InactiveSettingsAreRememberedButStayOutOfTheChain()
    {
        // Delay ligado com mix zero não age; reverb desligado guarda os ajustes, inclusive o damping.
        var delay = new PlaybackDelayPreferences(true, 800, .7, 0, true, 2000, true);
        var reverb = new PlaybackReverbPreferences(false, 40, .5, 8, true, 1500, .2, .6);
        var effects = Only(delay, reverb);

        Assert.False(delay.IsActive);
        Assert.False(delay.IsDefault);
        Assert.False(reverb.IsActive);
        Assert.False(reverb.IsDefault);
        Assert.Null(effects.ToDsp().Delay);
        Assert.Null(effects.ToDsp().Reverb);
        Assert.False(effects.ToDsp().Enabled);
        Assert.False(effects.HasEffects);
        var decoded = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { AdvancedEffects = effects }));
        Assert.True(delay.SameAs(decoded.AdvancedEffects.DelayEffect));
        Assert.True(reverb.SameAs(decoded.AdvancedEffects.ReverbEffect));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachStageAloneTurnsTheEffectsOn(bool delayOnly)
    {
        var effects = delayOnly
            ? Only(new(true, 350, .35, .3, false, 4000, false), null)
            : Only(null, new(true, 10, 1, 1.5, false, 4000, .5, .25));
        Assert.True(effects.HasEffects);
        var dsp = effects.ToDsp();
        Assert.True(dsp.Enabled);
        Assert.Equal(delayOnly, dsp.HasDelay);
        Assert.Equal(!delayOnly, dsp.HasReverb);
        Assert.False(dsp.HasStereoImage);
        Assert.False(dsp.Equalizer.Enabled);
        Assert.False(dsp.Compressor.Enabled);
        Assert.False(dsp.Limiter.Enabled);
    }

    [Fact]
    public void DampingReachesTheChainOnlyWhenEnabledButItsCutoffIsAlwaysRemembered()
    {
        var off = Only(new(true, 350, .35, .3, false, 2500, false), new(true, 10, 1, 1.5, false, 7000, .5, .25));
        Assert.Null(Assert.IsType<PlaybackDelaySettings>(off.ToDsp().Delay).DampingHz);
        Assert.Null(Assert.IsType<PlaybackReverbSettings>(off.ToDsp().Reverb).DampingHz);
        Assert.Equal(2500, off.DelayEffect.DampingHz);
        Assert.Equal(7000, off.ReverbEffect.DampingHz);

        var on = Only(new(true, 350, .35, .3, true, 2500, false), new(true, 10, 1, 1.5, true, 7000, .5, .25));
        Assert.Equal<double?>(2500, Assert.IsType<PlaybackDelaySettings>(on.ToDsp().Delay).DampingHz);
        Assert.Equal<double?>(7000, Assert.IsType<PlaybackReverbSettings>(on.ToDsp().Reverb).DampingHz);
        Assert.False(off.SameAs(on));

        // O corte é validado mesmo com o damping desligado: um arquivo nunca guarda um corte que a DSP recusaria.
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelayPreferences(true, 350, .35, .3, false, 400, false));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PlaybackReverbPreferences(true, 10, 1, 1.5, false, 10001, .5, .25));
    }

    [Theory]
    [InlineData("delay.enabled")]
    [InlineData("delay.delayMs")]
    [InlineData("delay.feedback")]
    [InlineData("delay.mix")]
    [InlineData("delay.dampingEnabled")]
    [InlineData("delay.dampingHz")]
    [InlineData("delay.pingPong")]
    [InlineData("reverb.enabled")]
    [InlineData("reverb.preDelayMs")]
    [InlineData("reverb.roomSize")]
    [InlineData("reverb.decaySeconds")]
    [InlineData("reverb.dampingEnabled")]
    [InlineData("reverb.dampingHz")]
    [InlineData("reverb.tailBalance")]
    [InlineData("reverb.mix")]
    [InlineData("delayNull")]
    [InlineData("reverbNull")]
    [InlineData("delayArray")]
    [InlineData("reverbArray")]
    [InlineData("delayTooLong")]
    [InlineData("delayTooShort")]
    [InlineData("feedbackTooHigh")]
    [InlineData("delayMixTooHigh")]
    [InlineData("disabledDelayDampingTooLow")]
    [InlineData("preDelayTooLong")]
    [InlineData("roomSizeTooSmall")]
    [InlineData("decayTooLong")]
    [InlineData("disabledReverbDampingTooHigh")]
    [InlineData("tailBalanceTooHigh")]
    [InlineData("negativeReverbMix")]
    [InlineData("delayUnknownField")]
    [InlineData("reverbUnknownField")]
    [InlineData("pingPongAsText")]
    [InlineData("dampingHzNull")]
    public void IncompleteOrInvalidSettingsAreRejected(string change)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings
        {
            AdvancedEffects = With(CustomDelay(), CustomReverb())
        }))!.AsObject();
        Change(root["advancedEffects"]!.AsObject(), change);

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.GetType().Name);
    }

    [Theory]
    [InlineData(5, "delay")]
    [InlineData(6, "delay")]
    [InlineData(7, "delay")]
    [InlineData(5, "reverb")]
    [InlineData(6, "reverb")]
    [InlineData(7, "reverb")]
    public void OlderSchemasCannotCarryTheNewFields(int version, string field)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings
        {
            AdvancedEffects = With(CustomDelay(), CustomReverb())
        }))!.AsObject();
        root["schemaVersion"] = version;
        root.Remove("soundboard");
        if (version < 7) root["microphoneVoiceChain"]!.AsObject().Remove("noiseSuppression");
        if (version < 6) root.Remove("microphoneVoiceChain");
        var effects = root["advancedEffects"]!.AsObject();
        // Só o campo em teste fica no arquivo antigo.
        effects.Remove(field == "delay" ? "reverb" : "delay");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        // Sem o campo novo, o mesmo arquivo antigo é aceito e o delay e o reverb ficam no padrão.
        effects.Remove(field);
        var migrated = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(StudioSettings.CurrentVersion, migrated.SchemaVersion);
        Assert.True(migrated.AdvancedEffects.DelayEffect.IsDefault);
        Assert.True(migrated.AdvancedEffects.ReverbEffect.IsDefault);
        Assert.Null(migrated.AdvancedEffects.ToDsp().Delay);
        Assert.Null(migrated.AdvancedEffects.ToDsp().Reverb);
    }

    [Fact]
    public async Task PortableProfileCarriesTheSettingsAndStillReadsProfilesWithoutThem()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string withSettings = Path.Combine(directory.Path, "com-ambiente.json");
        string without = Path.Combine(directory.Path, "sem-ambiente.json");
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings
        {
            AdvancedEffects = With(CustomDelay(), CustomReverb())
        }, withSettings, Token)).Success);
        Assert.True((await store.ExportPortableProfileAsync(new StudioSettings(), without, Token)).Success);
        var exported = JsonNode.Parse(File.ReadAllBytes(withSettings))!["advancedEffects"]!.AsObject();
        Assert.True(exported.ContainsKey("delay"));
        Assert.True(exported.ContainsKey("reverb"));
        var plain = JsonNode.Parse(File.ReadAllBytes(without))!["advancedEffects"]!.AsObject();
        Assert.False(plain.ContainsKey("delay"));
        Assert.False(plain.ContainsKey("reverb"));

        var read = await SettingsStore.ReadPortableProfileAsync(withSettings, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        var profile = Assert.IsType<PortableProfile>(read.Profile);
        Assert.True(CustomDelay().SameAs(profile.AdvancedEffects.DelayEffect));
        Assert.True(CustomReverb().SameAs(profile.AdvancedEffects.ReverbEffect));
        var applied = profile.ApplyTo(new StudioSettings()).AdvancedEffects;
        Assert.True(CustomDelay().SameAs(applied.DelayEffect));
        Assert.True(CustomReverb().SameAs(applied.ReverbEffect));

        var old = await SettingsStore.ReadPortableProfileAsync(without, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, old.Status);
        var oldEffects = Assert.IsType<PortableProfile>(old.Profile).AdvancedEffects;
        Assert.True(oldEffects.DelayEffect.IsDefault);
        Assert.True(oldEffects.ReverbEffect.IsDefault);
    }

    [Theory]
    [InlineData("delay.pingPong")]
    [InlineData("reverb.tailBalance")]
    [InlineData("delayNull")]
    [InlineData("decayTooLong")]
    public async Task PortableProfileRejectsInvalidSettingsWithoutChangingTheFile(string change)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "perfil.json");
        var node = JsonNode.Parse(SettingsJson.EncodePortable(PortableProfile.From(
            new StudioSettings { AdvancedEffects = With(CustomDelay(), CustomReverb()) })))!.AsObject();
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
        var delay = effects["delay"]!.AsObject();
        var reverb = effects["reverb"]!.AsObject();
        switch (change)
        {
            case "delayNull": effects["delay"] = null; break;
            case "reverbNull": effects["reverb"] = null; break;
            case "delayArray": effects["delay"] = new JsonArray(); break;
            case "reverbArray": effects["reverb"] = new JsonArray(); break;
            case "delayTooLong": delay["delayMs"] = 2001; break;
            case "delayTooShort": delay["delayMs"] = .5; break;
            case "feedbackTooHigh": delay["feedback"] = .95; break;
            case "delayMixTooHigh": delay["mix"] = 1.1; break;
            case "disabledDelayDampingTooLow":
                delay["dampingEnabled"] = false;
                delay["dampingHz"] = 400;
                break;
            case "preDelayTooLong": reverb["preDelayMs"] = 101; break;
            case "roomSizeTooSmall": reverb["roomSize"] = .4; break;
            case "decayTooLong": reverb["decaySeconds"] = 11; break;
            case "disabledReverbDampingTooHigh":
                reverb["dampingEnabled"] = false;
                reverb["dampingHz"] = 12000;
                break;
            case "tailBalanceTooHigh": reverb["tailBalance"] = 1.1; break;
            case "negativeReverbMix": reverb["mix"] = -.1; break;
            case "delayUnknownField": delay["sync"] = true; break;
            case "reverbUnknownField": reverb["hrtf"] = true; break;
            case "pingPongAsText": delay["pingPong"] = "true"; break;
            case "dampingHzNull": reverb["dampingHz"] = null; break;
            default:
                string[] parts = change.Split('.');
                Assert.Equal(2, parts.Length);
                Assert.True((parts[0] == "delay" ? delay : reverb).Remove(parts[1]), change);
                break;
        }
    }
}

// Painel avançado com a seção Ambiente (EFX-I15). Na coleção serial "MainForm UI": os testes de STA montam o
// painel avançado inteiro, três vezes no teste de idiomas, e rodar em paralelo disputaria a CPU com as demais
// classes de UI. Prazos, asserções e critérios seguem os mesmos das outras classes.
[Collection("MainForm UI")]
public sealed class DelayReverbPanelUiTests
{
    private static PlaybackDelayPreferences CustomDelay() => DelayReverbPreferencesTests.CustomDelay();

    private static PlaybackReverbPreferences CustomReverb() => DelayReverbPreferencesTests.CustomReverb();

    private static AdvancedEffectsPreferences With(PlaybackDelayPreferences? delay, PlaybackReverbPreferences? reverb) =>
        DelayReverbPreferencesTests.With(delay, reverb);

    [Fact]
    public Task PanelStartsOffLoadsAndCapturesTheSettings() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        var delay = Control<CheckBox>(panel, "EnableDelay");
        var delayTime = Control<NumericUpDown>(panel, "DelayTime");
        var feedback = Control<NumericUpDown>(panel, "DelayFeedback");
        var delayMix = Control<NumericUpDown>(panel, "DelayMix");
        var delayDamping = Control<CheckBox>(panel, "DelayDamping");
        var delayDampingFrequency = Control<NumericUpDown>(panel, "DelayDampingFrequency");
        var pingPong = Control<CheckBox>(panel, "DelayPingPong");
        var reverb = Control<CheckBox>(panel, "EnableReverb");
        var preDelay = Control<NumericUpDown>(panel, "ReverbPreDelay");
        var roomSize = Control<NumericUpDown>(panel, "ReverbRoomSize");
        var decay = Control<NumericUpDown>(panel, "ReverbDecay");
        var reverbDamping = Control<CheckBox>(panel, "ReverbDamping");
        var reverbDampingFrequency = Control<NumericUpDown>(panel, "ReverbDampingFrequency");
        var tailBalance = Control<NumericUpDown>(panel, "ReverbTailBalance");
        var reverbMix = Control<NumericUpDown>(panel, "ReverbMix");

        Assert.False(delay.Checked);
        Assert.Equal(350, delayTime.Value);
        Assert.Equal((decimal)PlaybackDelaySettings.MinimumDelayMs, delayTime.Minimum);
        Assert.Equal((decimal)PlaybackDelaySettings.MaximumDelayMs, delayTime.Maximum);
        Assert.Equal(.35m, feedback.Value);
        Assert.Equal((decimal)PlaybackDelaySettings.MaximumFeedback, feedback.Maximum);
        Assert.Equal(.3m, delayMix.Value);
        Assert.False(delayDamping.Checked);
        Assert.Equal(4000, delayDampingFrequency.Value);
        Assert.Equal((decimal)PlaybackDelaySettings.MinimumDampingHz, delayDampingFrequency.Minimum);
        Assert.Equal((decimal)PlaybackDelaySettings.MaximumDampingHz, delayDampingFrequency.Maximum);
        Assert.False(pingPong.Checked);
        Assert.False(reverb.Checked);
        Assert.Equal(10, preDelay.Value);
        Assert.Equal((decimal)PlaybackReverbSettings.MaximumPreDelayMs, preDelay.Maximum);
        Assert.Equal(1, roomSize.Value);
        Assert.Equal((decimal)PlaybackEarlyReflectionsSettings.MinimumRoomSize, roomSize.Minimum);
        Assert.Equal((decimal)PlaybackEarlyReflectionsSettings.MaximumRoomSize, roomSize.Maximum);
        Assert.Equal(1.5m, decay.Value);
        Assert.Equal((decimal)PlaybackReverbTailSettings.MinimumDecaySeconds, decay.Minimum);
        Assert.Equal((decimal)PlaybackReverbTailSettings.MaximumDecaySeconds, decay.Maximum);
        Assert.False(reverbDamping.Checked);
        Assert.Equal(4000, reverbDampingFrequency.Value);
        Assert.Equal(.5m, tailBalance.Value);
        Assert.Equal(.25m, reverbMix.Value);
        var initial = panel.CapturePreferences();
        Assert.True(initial.DelayEffect.IsDefault);
        Assert.True(initial.ReverbEffect.IsDefault);
        Assert.False(panel.HasEffects);

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        var effects = With(CustomDelay(), CustomReverb());
        panel.LoadPreferences(effects);
        Assert.Equal(0, changes);
        Assert.True(delay.Checked);
        Assert.Equal(420, delayTime.Value);
        Assert.Equal(.5m, feedback.Value);
        Assert.Equal(.4m, delayMix.Value);
        Assert.True(delayDamping.Checked);
        Assert.Equal(3000, delayDampingFrequency.Value);
        Assert.True(pingPong.Checked);
        Assert.True(reverb.Checked);
        Assert.Equal(20, preDelay.Value);
        Assert.Equal(1.5m, roomSize.Value);
        Assert.Equal(3, decay.Value);
        Assert.True(reverbDamping.Checked);
        Assert.Equal(6000, reverbDampingFrequency.Value);
        Assert.Equal(.7m, tailBalance.Value);
        Assert.Equal(.35m, reverbMix.Value);
        Assert.True(effects.SameAs(panel.CapturePreferences()));

        delay.Checked = false;
        delayTime.Value = 500;
        delayDamping.Checked = false;
        pingPong.Checked = false;
        reverb.Checked = false;
        decay.Value = 2;
        reverbDamping.Checked = false;
        reverbMix.Value = .5m;
        Assert.Equal(8, changes);
        var captured = panel.CapturePreferences();
        Assert.True(new PlaybackDelayPreferences(false, 500, .5, .4, false, 3000, false).SameAs(captured.DelayEffect));
        Assert.True(new PlaybackReverbPreferences(false, 20, 1.5, 2, false, 6000, .7, .5).SameAs(captured.ReverbEffect));
        // Desligados, o delay e o reverb ficam fora da cadeia, mas os ajustes continuam lembrados.
        Assert.False(captured.ToDsp().HasDelay);
        Assert.False(captured.ToDsp().HasReverb);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("EnableDelay")]
    [InlineData("EnableReverb")]
    public Task EachSwitchAloneMakesThePanelReportEffects(string key) => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        Control<CheckBox>(panel, key).Checked = true;

        Assert.True(panel.HasEffects);
        var dsp = panel.CapturePreferences().ToDsp();
        Assert.Equal(key == "EnableDelay", dsp.HasDelay);
        Assert.Equal(key == "EnableReverb", dsp.HasReverb);
        Assert.False(dsp.HasStereoImage);
        Assert.False(dsp.HasStereoWidth);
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
        Control<NumericUpDown>(panel, "DelayTime").Value = 800;
        Control<NumericUpDown>(panel, "DelayMix").Value = .6m;
        Control<CheckBox>(panel, "DelayDamping").Checked = true;
        Control<CheckBox>(panel, "DelayPingPong").Checked = true;
        Control<NumericUpDown>(panel, "ReverbDecay").Value = 4;
        Control<CheckBox>(panel, "ReverbDamping").Checked = true;
        Control<NumericUpDown>(panel, "ReverbTailBalance").Value = .2m;

        Assert.False(panel.HasEffects);
        var captured = panel.CapturePreferences();
        Assert.False(captured.DelayEffect.IsDefault);
        Assert.False(captured.ReverbEffect.IsDefault);
        Assert.False(captured.ToDsp().Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ImportingAPresetKeepsDelayAndReverb() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "fone.txt");
        File.WriteAllText(path, "Preamp: -3 dB\nFilter 1: ON PK Fc 250 Hz Gain -2 dB Q 1.5\n", new UTF8Encoding(false));
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) => true);
        using var host = Show(panel);
        panel.LoadPreferences(With(CustomDelay(), CustomReverb()));

        Control<Button>(panel, "ImportPreset").PerformClick();

        var captured = panel.CapturePreferences();
        Assert.Equal(-3, captured.PreampDb);
        Assert.Equal(new ParametricFilterSettings(ParametricFilterType.Peak, 250, -2, 1.5), Assert.Single(captured.Filters));
        Assert.True(CustomDelay().SameAs(captured.DelayEffect));
        Assert.True(CustomReverb().SameAs(captured.ReverbEffect));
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
                     "EnableDelay", "DelayTime", "DelayFeedback", "DelayMix", "DelayDamping", "DelayDampingFrequency",
                     "DelayPingPong", "EnableReverb", "ReverbPreDelay", "ReverbRoomSize", "ReverbDecay", "ReverbDamping",
                     "ReverbDampingFrequency", "ReverbTailBalance", "ReverbMix"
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
        Assert.NotEmpty(StudioStrings.Get("AdvancedPreview.AmbienceNote"));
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
