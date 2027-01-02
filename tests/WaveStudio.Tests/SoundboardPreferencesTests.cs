using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Banco de pads do soundboard persistido nas preferências (esquema 8). Somente JSON e arquivos
// temporários: nenhum dispositivo é aberto, nenhum som é lido e nenhum PCM é reproduzido.
public sealed class SoundboardPreferencesTests
{
    private const string Applause = @"C:\Sons\Aplausos.wav";
    private const string Laughs = @"D:\Áudio da live\Risos 1.wav";

    [Fact]
    public void DefaultBankIsEmptyAndWrittenInFull()
    {
        var defaults = new StudioSettings().Soundboard;
        Assert.Equal(0, defaults.Count);
        Assert.Empty(defaults.Pads);

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!.AsObject();
        Assert.Equal(StudioSettings.CurrentVersion, root["schemaVersion"]!.GetValue<int>());
        var bank = root["soundboard"]!.AsObject();
        Assert.Equal(new[] { "pads" }, bank.Select(property => property.Key));
        Assert.Empty(bank["pads"]!.AsArray());

        var restored = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings())).Soundboard;
        Assert.True(defaults.SameAs(restored));
    }

    [Fact]
    public void CustomBankRoundTripsEveryFieldAndBuildsEnginePads()
    {
        var bank = Custom();
        Assert.False(bank.SameAs(new SoundboardPreferences()));

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = bank }))!.AsObject();
        var pads = root["soundboard"]!["pads"]!.AsArray();
        Assert.Equal(3, pads.Count);
        foreach (var pad in pads)
            Assert.Equal(new[] { "name", "color", "mode", "volumeDb", "exclusiveGroup", "filePath" },
                pad!.AsObject().Select(property => property.Key));
        Assert.Equal(new[] { "oneShot", "loop", "toggle" }, pads.Select(pad => pad!["mode"]!.GetValue<string>()));
        // Pad vazio e sem grupo gravam nulo explicitamente; nenhum PCM ou dado do som entra no arquivo.
        Assert.Null(pads[2]!["filePath"]);
        Assert.Null(pads[2]!["exclusiveGroup"]);
        Assert.Equal(Laughs, pads[1]!["filePath"]!.GetValue<string>());

        var restored = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).Soundboard;
        Assert.True(bank.SameAs(restored));
        var first = restored.Pads[0];
        Assert.Equal("Aplausos", first.Name);
        Assert.Equal("#FF8800", first.Color);
        Assert.Equal(SoundboardPlaybackMode.OneShot, first.Mode);
        Assert.Equal(-6, first.VolumeDb);
        Assert.Equal(3, first.ExclusiveGroup);
        Assert.Equal(Applause, first.FilePath);
        Assert.Equal("", restored.Pads[2].Name);
        Assert.Null(restored.Pads[2].FilePath);

        // O pad do motor recebe modo, volume e grupo das preferências; o som vem de quem leu o arquivo.
        var clip = new SoundboardClip([.1f, -.2f, .3f, -.4f], 48_000, 2);
        var enginePad = restored.Pads[1].ToPad(clip);
        Assert.Same(clip, enginePad.Clip);
        Assert.Equal(SoundboardPlaybackMode.Loop, enginePad.Mode);
        Assert.Equal(-60, enginePad.VolumeDb);
        Assert.Equal(64, enginePad.ExclusiveGroup);
        Assert.Null(restored.Pads[2].ToPad(clip).ExclusiveGroup);
        Assert.Throws<ArgumentNullException>(() => restored.Pads[0].ToPad(null!));
    }

    [Fact]
    public void BankCopiesItsPadsAndComparesEveryField()
    {
        var source = Custom().Pads;
        var bank = new SoundboardPreferences(source);
        source[0] = source[2];
        Assert.Equal("Aplausos", bank.Pads[0].Name);
        var exposed = bank.Pads;
        exposed[0] = exposed[2];
        Assert.Equal("Aplausos", bank.Pads[0].Name);

        var pad = Custom().Pads[0];
        Assert.True(pad.SameAs(new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, 3, Applause)));
        Assert.False(pad.SameAs(new("aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, 3, Applause)));
        Assert.False(pad.SameAs(new("Aplausos", "#FF8801", SoundboardPlaybackMode.OneShot, -6, 3, Applause)));
        Assert.False(pad.SameAs(new("Aplausos", "#FF8800", SoundboardPlaybackMode.Hold, -6, 3, Applause)));
        Assert.False(pad.SameAs(new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6.5, 3, Applause)));
        Assert.False(pad.SameAs(new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, null, Applause)));
        Assert.False(pad.SameAs(new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, 3, @"C:\Sons\Aplausos2.wav")));
        Assert.False(pad.SameAs(new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, 3, null)));
        // A ordem dos pads faz parte do banco.
        var reversed = new SoundboardPreferences(Enumerable.Reverse(Custom().Pads).ToArray());
        Assert.False(reversed.SameAs(Custom()));
    }

    [Fact]
    public void LimitsAreAcceptedAtTheirEdges()
    {
        var pads = Enumerable.Range(1, SoundboardPreferences.MaximumPads)
            .Select(index => new SoundboardPadPreferences(new string('x', SoundboardPadPreferences.MaximumNameLength), "#0A0B0C",
                SoundboardPlaybackMode.Hold, index % 2 == 0 ? 0 : SoundboardPad.MinimumVolumeDb,
                index == 1 ? 1 : SoundboardPad.MaximumExclusiveGroup, $@"C:\Sons\Pad {index}.wav"))
            .ToArray();
        var bank = new SoundboardPreferences(pads);
        var restored = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { Soundboard = bank })).Soundboard;
        Assert.Equal(SoundboardPreferences.MaximumPads, restored.Count);
        Assert.True(bank.SameAs(restored));
    }

    [Theory]
    [InlineData("nameControl")]
    [InlineData("nameSpaces")]
    [InlineData("nameLong")]
    [InlineData("nameNull")]
    [InlineData("colorLower")]
    [InlineData("colorShort")]
    [InlineData("colorNull")]
    [InlineData("modeUndefined")]
    [InlineData("volumeBoost")]
    [InlineData("volumeLow")]
    [InlineData("volumeNaN")]
    [InlineData("groupZero")]
    [InlineData("groupHigh")]
    [InlineData("pathEmpty")]
    [InlineData("pathRelative")]
    [InlineData("pathUnc")]
    [InlineData("pathDevice")]
    [InlineData("pathStream")]
    [InlineData("pathNotCanonical")]
    [InlineData("pathForwardSlashes")]
    [InlineData("pathDoubleSeparator")]
    [InlineData("pathTrailingDot")]
    [InlineData("pathTrailingSpace")]
    [InlineData("pathFolder")]
    [InlineData("pathWildcard")]
    [InlineData("pathControl")]
    [InlineData("pathLong")]
    public void PadConstructorRejectsInvalidValues(string invalid)
    {
        string name = "Pad", color = "#112233";
        var mode = SoundboardPlaybackMode.OneShot;
        double volume = -3;
        int? group = 2;
        string? path = Applause;
        switch (invalid)
        {
            case "nameControl": name = "Pad\u0007"; break;
            case "nameSpaces": name = " Pad"; break;
            case "nameLong": name = new string('x', SoundboardPadPreferences.MaximumNameLength + 1); break;
            case "nameNull": name = null!; break;
            case "colorLower": color = "#aabbcc"; break;
            case "colorShort": color = "#ABC"; break;
            case "colorNull": color = null!; break;
            case "modeUndefined": mode = (SoundboardPlaybackMode)99; break;
            case "volumeBoost": volume = .1; break;
            case "volumeLow": volume = SoundboardPad.MinimumVolumeDb - .1; break;
            case "volumeNaN": volume = double.NaN; break;
            case "groupZero": group = 0; break;
            case "groupHigh": group = SoundboardPad.MaximumExclusiveGroup + 1; break;
            case "pathEmpty": path = ""; break;
            case "pathRelative": path = @"Sons\Aplausos.wav"; break;
            case "pathUnc": path = @"\\servidor\sons\Aplausos.wav"; break;
            case "pathDevice": path = @"\\?\C:\Sons\Aplausos.wav"; break;
            case "pathStream": path = @"C:\Sons\Aplausos.wav:oculto"; break;
            case "pathNotCanonical": path = @"C:\Sons\..\Aplausos.wav"; break;
            case "pathForwardSlashes": path = "C:/Sons/Aplausos.wav"; break;
            case "pathDoubleSeparator": path = @"C:\Sons\\Aplausos.wav"; break;
            case "pathTrailingDot": path = @"C:\Sons\Aplausos.wav."; break;
            case "pathTrailingSpace": path = @"C:\Sons\Aplausos.wav "; break;
            case "pathFolder": path = @"C:\Sons\"; break;
            case "pathWildcard": path = @"C:\Sons\*.wav"; break;
            case "pathControl": path = "C:\\Sons\\Aplausos\u0001.wav"; break;
            case "pathLong": path = @"C:\" + new string('a', SoundboardPadPreferences.MaximumPathLength) + ".wav"; break;
        }

        Assert.Throws<InvalidDataException>(() => new SoundboardPadPreferences(name, color, mode, volume, group, path));
    }

    [Fact]
    public void BankConstructorRejectsNullTooManyOrNullPads()
    {
        Assert.Throws<InvalidDataException>(() => new SoundboardPreferences(null!));
        Assert.Throws<InvalidDataException>(() => new SoundboardPreferences([Custom().Pads[0], null!]));
        var tooMany = Enumerable.Repeat(Custom().Pads[0], SoundboardPreferences.MaximumPads + 1).ToArray();
        Assert.Throws<InvalidDataException>(() => new SoundboardPreferences(tooMany));
        Assert.Throws<InvalidDataException>(() => SettingsJson.Encode(new StudioSettings { Soundboard = null! }));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("missingPads")]
    [InlineData("nullPads")]
    [InlineData("nullPad")]
    [InlineData("tooMany")]
    [InlineData("unknownBankField")]
    [InlineData("computedCount")]
    [InlineData("unknownPadField")]
    [InlineData("missingName")]
    [InlineData("missingColor")]
    [InlineData("missingMode")]
    [InlineData("missingVolume")]
    [InlineData("missingGroup")]
    [InlineData("missingFilePath")]
    [InlineData("modeInteger")]
    [InlineData("modeUnknown")]
    [InlineData("volumeText")]
    [InlineData("volumeBoost")]
    [InlineData("groupFraction")]
    [InlineData("groupHigh")]
    [InlineData("colorLower")]
    [InlineData("pathRelative")]
    [InlineData("pathUnc")]
    [InlineData("pcmData")]
    public void CurrentSchemaRejectsMissingOrInvalidBank(string invalid)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = Custom() }))!.AsObject();
        var bank = root["soundboard"]!.AsObject();
        var pads = bank["pads"]!.AsArray();
        var pad = pads[0]!.AsObject();
        switch (invalid)
        {
            case "missing": root.Remove("soundboard"); break;
            case "null": root["soundboard"] = null; break;
            case "missingPads": bank.Remove("pads"); break;
            case "nullPads": bank["pads"] = null; break;
            case "nullPad": pads.Add(null); break;
            case "tooMany":
                while (pads.Count <= SoundboardPreferences.MaximumPads) pads.Add(pad.DeepClone());
                break;
            case "unknownBankField": bank["selected"] = 0; break;
            case "computedCount": bank["count"] = 3; break;
            case "unknownPadField": pad["icon"] = "não permitido"; break;
            case "missingName": pad.Remove("name"); break;
            case "missingColor": pad.Remove("color"); break;
            case "missingMode": pad.Remove("mode"); break;
            case "missingVolume": pad.Remove("volumeDb"); break;
            // Grupo e caminho podem ser nulos, mas precisam estar gravados.
            case "missingGroup": pad.Remove("exclusiveGroup"); break;
            case "missingFilePath": pad.Remove("filePath"); break;
            case "modeInteger": pad["mode"] = 0; break;
            case "modeUnknown": pad["mode"] = "burst"; break;
            case "volumeText": pad["volumeDb"] = "-6"; break;
            case "volumeBoost": pad["volumeDb"] = 3; break;
            case "groupFraction": pad["exclusiveGroup"] = 1.5; break;
            case "groupHigh": pad["exclusiveGroup"] = SoundboardPad.MaximumExclusiveGroup + 1; break;
            case "colorLower": pad["color"] = "#ff8800"; break;
            case "pathRelative": pad["filePath"] = "Aplausos.wav"; break;
            case "pathUnc": pad["filePath"] = @"\\servidor\sons\Aplausos.wav"; break;
            // O som nunca é gravado nas preferências.
            case "pcmData": pad["samples"] = new JsonArray(.1, .2); break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.ToString());
    }

    [Fact]
    public async Task VersionSevenMigratesWithAnEmptyBankAndBacksUpOnlyWhenSaved()
    {
        using var directory = new TemporarySettingsDirectory();
        var voiceChain = new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(true, 18));
        var json = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Language = "es-ES", MicrophoneVoiceChain = voiceChain }))!
            .AsObject();
        json["schemaVersion"] = 7;
        json.Remove("soundboard");
        byte[] versionSeven = Encoding.UTF8.GetBytes(json.ToJsonString());
        File.WriteAllBytes(directory.FilePath, versionSeven);

        var store = new SettingsStore(directory.FilePath);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, loaded.State);
        Assert.Equal(StudioSettings.CurrentVersion, loaded.Settings.SchemaVersion);
        Assert.Equal("es-ES", loaded.Settings.Language);
        Assert.True(voiceChain.SameAs(loaded.Settings.MicrophoneVoiceChain));
        Assert.Equal(0, loaded.Settings.Soundboard.Count);
        // A migração é só em memória: o arquivo v7 fica intacto e sem backup até a primeira gravação válida.
        Assert.Equal(versionSeven, File.ReadAllBytes(directory.FilePath));
        Assert.False(File.Exists(directory.FilePath + ".bak"));

        var bank = Custom();
        Assert.True((await store.SaveAsync(loaded.Settings with { Soundboard = bank }, TestContext.Current.CancellationToken)).Success);
        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        Assert.True(bank.SameAs(reopened.Settings.Soundboard));
        Assert.True(voiceChain.SameAs(reopened.Settings.MicrophoneVoiceChain));
        Assert.Equal("es-ES", reopened.Settings.Language);
        Assert.Equal(versionSeven, File.ReadAllBytes(directory.FilePath + ".bak"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void OlderSchemasCannotCarryTheBank(int version)
    {
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = Custom() }))!.AsObject();
        root["schemaVersion"] = version;
        if (version < 7) root["microphoneVoiceChain"]!.AsObject().Remove("noiseSuppression");
        if (version < 6) root.Remove("microphoneVoiceChain");
        if (version < 5) root.Remove("advancedEffects");
        if (version < 4) root.Remove("equalizerPreview");
        if (version < 3) root.Remove("language");
        if (version < 2) root.Remove("equalizer");
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));

        // Sem o campo novo, o mesmo arquivo antigo é aceito e recebe o banco vazio.
        root.Remove("soundboard");
        var migrated = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.Equal(StudioSettings.CurrentVersion, migrated.SchemaVersion);
        Assert.Equal(0, migrated.Soundboard.Count);
    }

    [Fact]
    public async Task SavingAndLoadingTheBankNeverTouchesTheSoundFiles()
    {
        using var directory = new TemporarySettingsDirectory();
        // Os sons ficam numa pasta própria, separada do arquivo de preferências e do seu lease.
        string sounds = Path.Combine(directory.Path, "sons");
        Directory.CreateDirectory(sounds);
        string existing = Path.Combine(sounds, "som do usuário.wav");
        byte[] userBytes = [0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4];
        File.WriteAllBytes(existing, userBytes);
        var writtenAt = File.GetLastWriteTimeUtc(existing);
        string missing = Path.Combine(sounds, "removido.wav");
        Assert.Equal(existing, Path.GetFullPath(existing));

        var bank = new SoundboardPreferences([
            new("Existente", "#00FF00", SoundboardPlaybackMode.OneShot, 0, null, existing),
            new("Ausente", "#FF0000", SoundboardPlaybackMode.Toggle, -12, 1, missing)]);
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.True((await store.SaveAsync(new StudioSettings { Soundboard = bank }, TestContext.Current.CancellationToken)).Success);
        var reopened = await new SettingsStore(directory.FilePath).LoadAsync(TestContext.Current.CancellationToken);

        // Um som ausente não invalida as preferências; quem carregar o pad trata a falha de leitura.
        Assert.Equal(SettingsFileState.Ready, reopened.State);
        Assert.True(bank.SameAs(reopened.Settings.Soundboard));
        Assert.False(File.Exists(missing));
        Assert.Equal(userBytes, File.ReadAllBytes(existing));
        Assert.Equal(writtenAt, File.GetLastWriteTimeUtc(existing));
        Assert.Equal(existing, Assert.Single(Directory.GetFiles(sounds)));
    }

    [Fact]
    public void GlobalKeysRoundTripAndAreWrittenOnlyWhenOn()
    {
        var bank = new SoundboardPreferences(Custom().Pads, globalKeys: true);
        Assert.False(bank.SameAs(Custom()));
        var json = SettingsJson.Encode(new StudioSettings { Soundboard = bank });
        Assert.True(JsonNode.Parse(json)!["soundboard"]!["globalKeys"]!.GetValue<bool>());
        Assert.True(bank.SameAs(SettingsJson.Decode(json).Soundboard));
        Assert.Null(JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = Custom() }))!["soundboard"]!["globalKeys"]);
    }

    [Fact]
    public void CutRoundTripsAndIsWrittenOnlyWhenUsed()
    {
        var cut = new SoundboardPadCut(250, 500, 10, SoundboardPadCut.MaximumFadeMs);
        var bank = new SoundboardPreferences([
            new("Cortado", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause, cut),
            new("Inteiro", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause, new(0, 0, 0, 0))]);
        Assert.Null(bank.Pads[1].Cut); // Corte zerado é o mesmo que som inteiro.
        Assert.False(bank.Pads[0].SameAs(new("Cortado", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause)));

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = bank }))!.AsObject();
        var pads = root["soundboard"]!["pads"]!.AsArray();
        Assert.Equal(new[] { "trimStartMs", "trimEndMs", "fadeInMs", "fadeOutMs" },
            pads[0]!["cut"]!.AsObject().Select(property => property.Key));
        Assert.False(pads[1]!.AsObject().ContainsKey("cut"));

        var restored = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).Soundboard;
        Assert.True(bank.SameAs(restored));
        Assert.Equal(cut, restored.Pads[0].Cut);
    }

    [Fact]
    public void ShortcutRoundTripsAndIsWrittenOnlyWhenChosen()
    {
        var bank = new SoundboardPreferences([
            new("A", "#102030", SoundboardPlaybackMode.OneShot, 0, null, null, shortcut: "NumPad7"),
            new("B", "#102030", SoundboardPlaybackMode.OneShot, 0, null, null),
            new("C", "#102030", SoundboardPlaybackMode.OneShot, 0, null, null, shortcut: SoundboardPadPreferences.NoKey)]);

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = bank }))!.AsObject();
        var pads = root["soundboard"]!["pads"]!.AsArray();
        Assert.Equal("NumPad7", (string?)pads[0]!["shortcut"]);
        Assert.False(pads[1]!.AsObject().ContainsKey("shortcut"));

        var restored = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).Soundboard;
        Assert.True(bank.SameAs(restored));
        Assert.False(bank.Pads[0].SameAs(new("A", "#102030", SoundboardPlaybackMode.OneShot, 0, null, null)));
    }

    [Fact]
    public void NormalizeRoundTripsAndIsWrittenOnlyWhenChosen()
    {
        var bank = new SoundboardPreferences([
            new("A", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause, normalize: true),
            new("B", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause)]);

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = bank }))!.AsObject();
        var pads = root["soundboard"]!["pads"]!.AsArray();
        Assert.True((bool?)pads[0]!["normalize"]);
        Assert.False(pads[1]!.AsObject().ContainsKey("normalize"));

        var restored = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).Soundboard;
        Assert.True(bank.SameAs(restored));
        Assert.True(restored.Pads[0].Normalize);
        Assert.False(bank.Pads[0].SameAs(new("A", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause)));

        pads[0]!["normalize"] = "sim";
        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.ToString());
    }

    [Fact]
    public void PitchAndSpeedRoundTripAndAreWrittenOnlyWhenChosen()
    {
        var bank = new SoundboardPreferences([
            new("A", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause, pitch: -12, speedPercent: 200),
            new("B", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause, speedPercent: 100)]);

        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = bank }))!.AsObject();
        var pads = root["soundboard"]!["pads"]!.AsArray();
        Assert.Equal(-12, (int?)pads[0]!["pitch"]);
        Assert.Equal(200, (int?)pads[0]!["speedPercent"]);
        Assert.False(pads[1]!.AsObject().ContainsKey("pitch"));
        Assert.False(pads[1]!.AsObject().ContainsKey("speedPercent"));

        var restored = SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())).Soundboard;
        Assert.True(bank.SameAs(restored));
        Assert.False(bank.Pads[0].SameAs(new("A", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause)));

        pads[0]!["speedPercent"] = 201;
        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.ToString());
        Assert.Throws<InvalidDataException>(() => new SoundboardPadPreferences("", "#102030",
            SoundboardPlaybackMode.OneShot, 0, null, null, pitch: 13));
        Assert.Throws<InvalidDataException>(() => new SoundboardPadPreferences("", "#102030",
            SoundboardPlaybackMode.OneShot, 0, null, null, speedPercent: 49));
    }

    [Theory]
    [InlineData("")]
    [InlineData("f1")]
    [InlineData("F13")]
    [InlineData("Escape")]
    [InlineData("Space")]
    public void ShortcutRejectsKeysOutsideTheList(string key) => Assert.Throws<InvalidDataException>(() =>
        new SoundboardPadPreferences("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, null, shortcut: key));

    [Fact]
    public void ChosenKeyWinsOverTheDefaultAndTheFirstPadWinsARepeat()
    {
        static SoundboardPadPreferences Pad(string? key) =>
            new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, null, shortcut: key);
        SoundboardPadPreferences[] pads = [Pad(null), Pad("F1"), Pad("F1"), Pad(SoundboardPadPreferences.NoKey), .. Enumerable.Repeat(Pad(null), 9)];

        Assert.Equal(1, SoundboardPreferences.PadForKey(pads, "F1"));
        Assert.Equal(-1, SoundboardPreferences.PadForKey(pads, "F2")); // O pad 2 trocou a sua.
        Assert.Equal(-1, SoundboardPreferences.PadForKey(pads, "F4")); // O pad 4 ficou sem tecla.
        Assert.Equal(4, SoundboardPreferences.PadForKey(pads, "F5"));
        // "Nenhuma" nunca aparece como tecla.
        Assert.Equal(new string?[] { null, "F1", null, null, "F5" },
            Enumerable.Range(0, 5).Select(index => SoundboardPreferences.KeyOf(pads, index)));
        Assert.Null(SoundboardPreferences.KeyOf(pads, 12)); // Pad 13 não tem padrão.
    }

    [Theory]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(0, SoundboardPadCut.MaximumTrimMs + 1, 0, 0)]
    [InlineData(0, 0, SoundboardPadCut.MaximumFadeMs + 1, 0)]
    [InlineData(0, 0, 0, -1)]
    public void CutRejectsValuesOutOfRange(int trimStart, int trimEnd, int fadeIn, int fadeOut) =>
        Assert.Throws<InvalidDataException>(() => new SoundboardPadCut(trimStart, trimEnd, fadeIn, fadeOut));

    [Theory]
    [InlineData("missingField")]
    [InlineData("unknownField")]
    [InlineData("fraction")]
    [InlineData("negative")]
    public void CurrentSchemaRejectsInvalidCut(string invalid)
    {
        var bank = new SoundboardPreferences([
            new("Cortado", "#102030", SoundboardPlaybackMode.OneShot, 0, null, Applause, new(1, 2, 3, 4))]);
        var root = JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Soundboard = bank }))!.AsObject();
        var cut = root["soundboard"]!["pads"]![0]!["cut"]!.AsObject();
        switch (invalid)
        {
            case "missingField": cut.Remove("fadeOutMs"); break;
            case "unknownField": cut["speed"] = 2; break;
            case "fraction": cut["fadeInMs"] = 1.5; break;
            case "negative": cut["trimStartMs"] = -1; break;
        }

        var error = Record.Exception(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.NotNull(error);
        Assert.True(SettingsJson.IsValidationError(error), error.ToString());
    }

    private static SoundboardPreferences Custom() => new([
        new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, 3, Applause),
        new("Risos ção", "#0055AA", SoundboardPlaybackMode.Loop, SoundboardPad.MinimumVolumeDb,
            SoundboardPad.MaximumExclusiveGroup, Laughs),
        new("", "#000000", SoundboardPlaybackMode.Toggle, 0, null, null)]);
}
