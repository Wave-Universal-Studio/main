using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Preferências persistidas da cadeia de voz F7 (esquema 6; redução de ruído desde o esquema 7).
// Somente JSON e arquivos temporários:
// nenhum dispositivo é aberto e nenhum PCM é captado ou reproduzido.
public sealed class MicrophoneVoiceChainPreferencesTests
{
    [Fact]
    public void DefaultsAreBypassedOffAndWrittenInFull()
    {
        var defaults = new StudioSettings().MicrophoneVoiceChain;
        Assert.True(defaults.Bypass);
        Assert.False(defaults.IsActive);
        Assert.False(defaults.ToDsp().IsActive);
        Assert.False(defaults.DeEsser.Enabled);
        Assert.False(defaults.AutomaticGain.Enabled);
        Assert.False(defaults.Dynamics.Bypass);
        Assert.Equal(0, defaults.Dynamics.BoostDb);
        Assert.False(defaults.Dynamics.Gate.Enabled);
        Assert.False(defaults.Dynamics.Compressor.Enabled);
        Assert.False(defaults.Dynamics.Saturation.Enabled);
        Assert.False(defaults.NoiseSuppression.Enabled);
        Assert.Equal(12, defaults.NoiseSuppression.MaximumReductionDb);
        Assert.False(defaults.ToDsp().NoiseSuppression.Enabled);

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, root["schemaVersion"]!.GetValue<int>());
        var chain = root["microphoneVoiceChain"]!.AsObject();
        Assert.Equal(new[] { "bypass", "deEsser", "automaticGain", "dynamics", "noiseSuppression" },
            chain.Select(property => property.Key));
        // Só a escolha da redução é gravada; nenhum dado do perfil de ruído entra no arquivo.
        Assert.Equal(new[] { "enabled", "maximumReductionDb" },
            chain["noiseSuppression"]!.AsObject().Select(property => property.Key));
        Assert.Equal(7, chain["deEsser"]!.AsObject().Count);
        Assert.Equal(8, chain["automaticGain"]!.AsObject().Count);
        var dynamics = chain["dynamics"]!.AsObject();
        Assert.Equal(7, dynamics.Count);
        Assert.Equal(7, dynamics["gate"]!.AsObject().Count);
        Assert.Equal(7, dynamics["compressor"]!.AsObject().Count);
        Assert.Equal(6, dynamics["saturation"]!.AsObject().Count);

        var restored = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings())).MicrophoneVoiceChain;
        Assert.True(defaults.SameAs(restored));
    }

    [Fact]
    public void CustomChainRoundTripsAndBuildsTheSameDspSettings()
    {
        var custom = Custom();
        Assert.True(custom.IsActive);
        Assert.False(custom.SameAs(new MicrophoneVoiceChainPreferences()));

        var restored = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = custom })).MicrophoneVoiceChain;
        Assert.True(custom.SameAs(restored));
        var dsp = restored.ToDsp();
        Assert.True(dsp.IsActive);
        Assert.False(dsp.Bypass);
        Assert.Equal(7_000, dsp.DeEsser.FrequencyHz);
        Assert.Equal(3, dsp.DeEsser.Q);
        Assert.Equal(-20, dsp.AutomaticGain.TargetDb);
        Assert.Equal(400, dsp.AutomaticGain.BoostMs);
        Assert.Equal(3, dsp.Dynamics.BoostDb);
        Assert.Equal(-2, dsp.Dynamics.CeilingDb);
        Assert.Equal(60, dsp.Dynamics.LimiterReleaseMs);
        Assert.Equal(40, dsp.Dynamics.Gate.RangeDb);
        Assert.Equal(2, dsp.Dynamics.Compressor.MakeupDb);
        Assert.Equal(.4, dsp.Dynamics.Saturation.Mix);
        Assert.True(dsp.NoiseSuppression.Enabled);
        Assert.Equal(18, dsp.NoiseSuppression.MaximumReductionDb);
        // Sem perfil em memória a cadeia descarta só a redução; as demais etapas continuam.
        Assert.False(dsp.WithoutNoiseSuppression().NoiseSuppression.Enabled);
        Assert.True(dsp.WithoutNoiseSuppression().IsActive);

        // Com o bypass da cadeia as etapas guardam seus valores, mas nada é processado.
        var bypassed = new MicrophoneVoiceChainPreferences(true, custom.DeEsser, custom.AutomaticGain, custom.Dynamics,
            custom.NoiseSuppression);
        Assert.False(bypassed.IsActive);
        Assert.False(bypassed.SameAs(custom));
        var reopened = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = bypassed })).MicrophoneVoiceChain;
        Assert.True(bypassed.SameAs(reopened));
        Assert.False(reopened.ToDsp().IsActive);
        Assert.True(reopened.DeEsser.SameAs(custom.DeEsser));
        Assert.True(reopened.NoiseSuppression.SameAs(custom.NoiseSuppression));

        // Mudar apenas a redução de ruído é uma alteração das preferências.
        var otherNoise = new MicrophoneVoiceChainPreferences(false, custom.DeEsser, custom.AutomaticGain, custom.Dynamics,
            new MicrophoneNoiseSuppressionPreferences(true, 6));
        Assert.False(otherNoise.SameAs(custom));
    }

    [Fact]
    public async Task VersionSixMigratesWithNoiseReductionOffKeepingTheChainAndBacksUpOnlyWhenSaved()
    {
        using var directory = new TemporarySettingsDirectory();
        var chain = Custom();
        var json = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Language = "en-US", MicrophoneVoiceChain = chain }))!
            .AsObject();
        json["schemaVersion"] = 6;
        json["microphoneVoiceChain"]!.AsObject().Remove("noiseSuppression");
        json.Remove("soundboard");
        byte[] versionSix = Encoding.UTF8.GetBytes(json.ToJsonString());
        File.WriteAllBytes(directory.FilePath, versionSix);

        var store = new SettingsStore(directory.FilePath);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, loaded.State);
        Assert.Equal(StudioSettings.CurrentVersion, loaded.Settings.SchemaVersion);
        Assert.Equal("en-US", loaded.Settings.Language);
        var migrated = loaded.Settings.MicrophoneVoiceChain;
        // A cadeia v6 é preservada inteira e só ganha a redução de ruído desligada.
        Assert.Equal(chain.Bypass, migrated.Bypass);
        Assert.True(chain.DeEsser.SameAs(migrated.DeEsser));
        Assert.True(chain.AutomaticGain.SameAs(migrated.AutomaticGain));
        Assert.True(chain.Dynamics.SameAs(migrated.Dynamics));
        Assert.True(new MicrophoneNoiseSuppressionPreferences().SameAs(migrated.NoiseSuppression));
        Assert.False(migrated.ToDsp().NoiseSuppression.Enabled);
        Assert.Equal(versionSix, File.ReadAllBytes(directory.FilePath));
        Assert.False(File.Exists(directory.FilePath + ".bak"));

        Assert.True((await store.SaveAsync(loaded.Settings with { MicrophoneVoiceChain = chain },
            TestContext.Current.CancellationToken)).Success);
        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        Assert.True(chain.SameAs(reopened.Settings.MicrophoneVoiceChain));
        Assert.Equal(versionSix, File.ReadAllBytes(directory.FilePath + ".bak"));
    }

    [Theory]
    [InlineData("carriesNoiseSuppression")]
    [InlineData("missingChain")]
    [InlineData("nullChain")]
    [InlineData("missingDeEsser")]
    public void VersionSixRejectsNoiseReductionOrAnIncompleteChain(string invalid)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = Custom() }))!.AsObject();
        root["schemaVersion"] = 6;
        root.Remove("soundboard");
        var chain = root["microphoneVoiceChain"]!.AsObject();
        if (invalid != "carriesNoiseSuppression") chain.Remove("noiseSuppression");
        switch (invalid)
        {
            case "missingChain": root.Remove("microphoneVoiceChain"); break;
            case "nullChain": root["microphoneVoiceChain"] = null; break;
            case "missingDeEsser": chain.Remove("deEsser"); break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error));
    }

    [Fact]
    public async Task VersionFiveMigratesWithBypassedChainAndBacksUpOnlyWhenSaved()
    {
        using var directory = new TemporarySettingsDirectory();
        var advanced = new AdvancedEffectsPreferences(new(true, [new(ParametricFilterType.Notch, 440)], -2),
            new(true, -26, 4, 15, 180), new(true, -3, 100));
        var json = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Language = "es-ES", AdvancedEffects = advanced }))!.AsObject();
        json["schemaVersion"] = 5;
        json.Remove("microphoneVoiceChain");
        json.Remove("soundboard");
        byte[] versionFive = Encoding.UTF8.GetBytes(json.ToJsonString());
        File.WriteAllBytes(directory.FilePath, versionFive);

        var store = new SettingsStore(directory.FilePath);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, loaded.State);
        Assert.Equal(StudioSettings.CurrentVersion, loaded.Settings.SchemaVersion);
        Assert.Equal("es-ES", loaded.Settings.Language);
        Assert.True(advanced.SameAs(loaded.Settings.AdvancedEffects));
        Assert.True(new MicrophoneVoiceChainPreferences().SameAs(loaded.Settings.MicrophoneVoiceChain));
        Assert.False(loaded.Settings.MicrophoneVoiceChain.IsActive);
        Assert.Equal(versionFive, File.ReadAllBytes(directory.FilePath));
        Assert.False(File.Exists(directory.FilePath + ".bak"));

        var custom = Custom();
        Assert.True((await store.SaveAsync(loaded.Settings with { MicrophoneVoiceChain = custom },
            TestContext.Current.CancellationToken)).Success);
        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        Assert.True(custom.SameAs(reopened.Settings.MicrophoneVoiceChain));
        Assert.True(advanced.SameAs(reopened.Settings.AdvancedEffects));
        Assert.Equal("es-ES", reopened.Settings.Language);
        Assert.Equal(versionFive, File.ReadAllBytes(directory.FilePath + ".bak"));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("missingBypass")]
    [InlineData("bypassType")]
    [InlineData("missingDeEsserField")]
    [InlineData("missingGateField")]
    [InlineData("nullDynamics")]
    [InlineData("unknown")]
    [InlineData("computed")]
    [InlineData("deEsserRange")]
    [InlineData("automaticGainTarget")]
    [InlineData("limiterRelease")]
    [InlineData("saturationMix")]
    [InlineData("missingNoiseSuppression")]
    [InlineData("nullNoiseSuppression")]
    [InlineData("missingNoiseField")]
    [InlineData("noiseRange")]
    [InlineData("noiseProfileData")]
    public void CurrentSchemaRejectsMissingOrInvalidVoiceChain(string invalid)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = Custom() }))!.AsObject();
        var chain = root["microphoneVoiceChain"]!.AsObject();
        switch (invalid)
        {
            case "missing": root.Remove("microphoneVoiceChain"); break;
            case "null": root["microphoneVoiceChain"] = null; break;
            case "missingBypass": chain.Remove("bypass"); break;
            case "bypassType": chain["bypass"] = "false"; break;
            case "missingDeEsserField": chain["deEsser"]!.AsObject().Remove("releaseMs"); break;
            case "missingGateField": chain["dynamics"]!["gate"]!.AsObject().Remove("hysteresisDb"); break;
            case "nullDynamics": chain["dynamics"] = null; break;
            case "unknown": chain["noiseProfile"] = "não permitido"; break;
            case "computed": chain["isActive"] = true; break;
            case "deEsserRange": chain["deEsser"]!["frequencyHz"] = 100; break;
            case "automaticGainTarget": chain["automaticGain"]!["targetDb"] = 0; break;
            case "limiterRelease": chain["dynamics"]!["limiterReleaseMs"] = 0; break;
            case "saturationMix": chain["dynamics"]!["saturation"]!["mix"] = 2; break;
            case "missingNoiseSuppression": chain.Remove("noiseSuppression"); break;
            case "nullNoiseSuppression": chain["noiseSuppression"] = null; break;
            case "missingNoiseField": chain["noiseSuppression"]!.AsObject().Remove("maximumReductionDb"); break;
            case "noiseRange": chain["noiseSuppression"]!["maximumReductionDb"] = 30; break;
            // O perfil de ruído nunca é gravado: nenhum campo extra é aceito na etapa.
            case "noiseProfileData": chain["noiseSuppression"]!["profile"] = "não permitido"; break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void OlderSchemasCannotCarryTheVoiceChain(int version)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!.AsObject();
        root["schemaVersion"] = version;
        root.Remove("soundboard");
        if (version < 5) root.Remove("advancedEffects");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        // Sem o campo novo, o mesmo arquivo antigo é aceito e recebe a cadeia desligada.
        root.Remove("microphoneVoiceChain");
        var migrated = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(StudioSettings.CurrentVersion, migrated.SchemaVersion);
        Assert.True(new MicrophoneVoiceChainPreferences().SameAs(migrated.MicrophoneVoiceChain));
    }

    [Theory]
    [InlineData("missingAdvancedEffects")]
    [InlineData("missingCompressorField")]
    public void VersionFiveStillRequiresCompleteAdvancedEffects(string invalid)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!.AsObject();
        root["schemaVersion"] = 5;
        root.Remove("microphoneVoiceChain");
        root.Remove("soundboard");
        if (invalid == "missingAdvancedEffects") root.Remove("advancedEffects");
        else root["advancedEffects"]!["compressor"]!.AsObject().Remove("attackMs");

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.IsType<InvalidDataException>(error);
    }

    [Theory]
    [InlineData(VoiceEffectPreset.Robot, "robot")]
    [InlineData(VoiceEffectPreset.Radio, "radio")]
    [InlineData(VoiceEffectPreset.Telephone, "telephone")]
    [InlineData(VoiceEffectPreset.Megaphone, "megaphone")]
    public void VoiceEffectIsWrittenOnlyWhenChosenAndRoundTrips(VoiceEffectPreset preset, string written)
    {
        var chosen = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), preset);
        Assert.False(chosen.SameAs(new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new())));

        byte[] bytes = SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = chosen });
        Assert.Equal(written, JsonNode.Parse(bytes)!["microphoneVoiceChain"]!["effectPreset"]!.GetValue<string>());
        var restored = SettingsJson.Decode(bytes).MicrophoneVoiceChain;
        Assert.True(chosen.SameAs(restored));
        Assert.Equal(preset, restored.ToDsp().Effect);

        var profile = SettingsJson.DecodePortable(SettingsJson.EncodePortable(
            PortableProfile.From(new StudioSettings { MicrophoneVoiceChain = chosen })));
        Assert.True(chosen.SameAs(profile.MicrophoneVoiceChain));

        // Sem efeito, o arquivo continua exatamente com os campos anteriores.
        var none = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), VoiceEffectPreset.Off);
        Assert.Null(none.EffectPreset);
        var chain = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = none }))!
            ["microphoneVoiceChain"]!.AsObject();
        Assert.False(chain.ContainsKey("effectPreset"));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("number")]
    [InlineData("olderSchema")]
    public void InvalidVoiceEffectIsRejected(string invalid)
    {
        var chosen = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), VoiceEffectPreset.Robot);
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = chosen }))!.AsObject();
        var chain = root["microphoneVoiceChain"]!.AsObject();
        switch (invalid)
        {
            case "unknown": chain["effectPreset"] = "alien"; break;
            case "number": chain["effectPreset"] = 1; break;
            case "olderSchema": root["schemaVersion"] = 7; root.Remove("soundboard"); break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error));
    }

    [Theory]
    [InlineData(-12)]
    [InlineData(-.5)]
    [InlineData(7)]
    public void VoicePitchIsWrittenOnlyWhenNotZeroAndRoundTrips(double semitones)
    {
        var chosen = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), pitchSemitones: semitones);
        Assert.False(chosen.SameAs(new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new())));

        byte[] bytes = SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = chosen });
        Assert.Equal(semitones, JsonNode.Parse(bytes)!["microphoneVoiceChain"]!["pitchSemitones"]!.GetValue<double>());
        var restored = SettingsJson.Decode(bytes).MicrophoneVoiceChain;
        Assert.True(chosen.SameAs(restored));
        Assert.Equal(semitones, restored.ToDsp().Pitch.Semitones);

        var profile = SettingsJson.DecodePortable(SettingsJson.EncodePortable(
            PortableProfile.From(new StudioSettings { MicrophoneVoiceChain = chosen })));
        Assert.True(chosen.SameAs(profile.MicrophoneVoiceChain));

        var none = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), pitchSemitones: 0);
        Assert.Null(none.PitchSemitones);
        var chain = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = none }))!
            ["microphoneVoiceChain"]!.AsObject();
        Assert.False(chain.ContainsKey("pitchSemitones"));
    }

    [Theory]
    [InlineData("outOfRange")]
    [InlineData("text")]
    [InlineData("olderSchema")]
    public void InvalidVoicePitchIsRejected(string invalid)
    {
        var chosen = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), pitchSemitones: 3);
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = chosen }))!.AsObject();
        var chain = root["microphoneVoiceChain"]!.AsObject();
        switch (invalid)
        {
            case "outOfRange": chain["pitchSemitones"] = 24; break;
            case "text": chain["pitchSemitones"] = "3"; break;
            case "olderSchema": root["schemaVersion"] = 7; root.Remove("soundboard"); break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error));
    }

    [Theory]
    [InlineData("chorusMix")]
    [InlineData("flangerMix")]
    [InlineData("phaserMix")]
    public void VoiceModulationIsWrittenOnlyWhenNotZeroAndRoundTrips(string field)
    {
        MicrophoneVoiceChainPreferences With(double mix) => new(false, new(), new(), new(), new(),
            chorusMix: field == "chorusMix" ? mix : 0, flangerMix: field == "flangerMix" ? mix : 0,
            phaserMix: field == "phaserMix" ? mix : 0);
        var chosen = With(.35);
        Assert.False(chosen.SameAs(With(0)));

        byte[] bytes = SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = chosen });
        Assert.Equal(.35, JsonNode.Parse(bytes)!["microphoneVoiceChain"]![field]!.GetValue<double>());
        Assert.True(chosen.SameAs(SettingsJson.Decode(bytes).MicrophoneVoiceChain));

        var profile = SettingsJson.DecodePortable(SettingsJson.EncodePortable(
            PortableProfile.From(new StudioSettings { MicrophoneVoiceChain = chosen })));
        Assert.True(chosen.SameAs(profile.MicrophoneVoiceChain));

        var chain = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = With(0) }))!
            ["microphoneVoiceChain"]!.AsObject();
        Assert.False(chain.ContainsKey(field));
    }

    [Theory]
    [InlineData("chorusMix", "outOfRange")]
    [InlineData("flangerMix", "text")]
    [InlineData("chorusMix", "olderSchema")]
    [InlineData("flangerMix", "olderSchema")]
    [InlineData("phaserMix", "olderSchema")]
    public void InvalidVoiceModulationIsRejected(string field, string invalid)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!.AsObject();
        var chain = root["microphoneVoiceChain"]!.AsObject();
        switch (invalid)
        {
            case "outOfRange": chain[field] = 1.5; break;
            case "text": chain[field] = "0.5"; break;
            case "olderSchema": chain[field] = .5; root["schemaVersion"] = 7; root.Remove("soundboard"); break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error));
    }

    private static MicrophoneVoiceChainPreferences Custom() => new(false,
        new MicrophoneDeEsserPreferences(true, 7_000, 3, -30, 9, 1.5, 80),
        new MicrophoneAutomaticGainPreferences(true, -20, -55, 10, 15, -2, 30, 400),
        new MicrophoneDynamicsPreferences(false, 3, -2, 60,
            new MicrophoneGatePreferences(true, -50, 4, 120, 150, 5, 40),
            new MicrophoneCompressorPreferences(true, -22, 4, 8, 120, 4, 2),
            new MicrophoneSaturationPreferences(true, 8, -1, -2, .5, .4)),
        new MicrophoneNoiseSuppressionPreferences(true, 18));
}
