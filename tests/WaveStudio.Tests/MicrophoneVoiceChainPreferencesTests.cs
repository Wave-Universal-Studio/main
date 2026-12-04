using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Preferências persistidas da cadeia de voz F7 (esquema 6). Somente JSON e arquivos temporários:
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

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, root["schemaVersion"]!.GetValue<int>());
        var chain = root["microphoneVoiceChain"]!.AsObject();
        Assert.Equal(new[] { "bypass", "deEsser", "automaticGain", "dynamics" }, chain.Select(property => property.Key));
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

        // Com o bypass da cadeia as etapas guardam seus valores, mas nada é processado.
        var bypassed = new MicrophoneVoiceChainPreferences(true, custom.DeEsser, custom.AutomaticGain, custom.Dynamics);
        Assert.False(bypassed.IsActive);
        Assert.False(bypassed.SameAs(custom));
        var reopened = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { MicrophoneVoiceChain = bypassed })).MicrophoneVoiceChain;
        Assert.True(bypassed.SameAs(reopened));
        Assert.False(reopened.ToDsp().IsActive);
        Assert.True(reopened.DeEsser.SameAs(custom.DeEsser));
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
        if (invalid == "missingAdvancedEffects") root.Remove("advancedEffects");
        else root["advancedEffects"]!["compressor"]!.AsObject().Remove("attackMs");

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.IsType<InvalidDataException>(error);
    }

    private static MicrophoneVoiceChainPreferences Custom() => new(false,
        new MicrophoneDeEsserPreferences(true, 7_000, 3, -30, 9, 1.5, 80),
        new MicrophoneAutomaticGainPreferences(true, -20, -55, 10, 15, -2, 30, 400),
        new MicrophoneDynamicsPreferences(false, 3, -2, 60,
            new MicrophoneGatePreferences(true, -50, 4, 120, 150, 5, 40),
            new MicrophoneCompressorPreferences(true, -22, 4, 8, 120, 4, 2),
            new MicrophoneSaturationPreferences(true, 8, -1, -2, .5, .4)));
}
