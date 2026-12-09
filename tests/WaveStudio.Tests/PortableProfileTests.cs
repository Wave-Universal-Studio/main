using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// CFG-I3: perfil portátil sem dados da máquina (só equalizadores, efeitos avançados e cadeia de voz). Todos os
// arquivos são sintéticos e ficam na pasta temporária exclusiva de cada teste; nenhum dispositivo, nível do
// Windows ou arquivo de som é aberto.
public sealed class PortableProfileTests
{
    // Criado uma vez: Create gera GUIDs aleatórios para os perfis de equalizador, e as comparações precisam
    // das mesmas identificações em todas as leituras de Sample.
    private static readonly StudioSettings Sample = CreateSample();

    private static StudioSettings CreateSample()
    {
        var gains = new double[GraphicEqualizerSettings.AdvancedFrequencies.Count];
        gains[20] = -5;
        var advanced = new EqualizerPreferences(new(true, gains, -3), []).Create("Voz 31");
        return new()
        {
            Language = "en-US",
            Playback = new(false, "missing-output"), Capture = new(false, "fifine-mic-id"), Window = new(30, 50, 800, 600, true),
            Endpoints = [new("missing-output", EndpointDirection.Playback, 35.5, true, -40),
                new("fifine-mic-id", EndpointDirection.Capture, null, false)],
            Equalizer = EqualizerProfileSettingsTests.Named(),
            EqualizerPreview = new(GraphicEqualizerMode.Advanced, advanced),
            AdvancedEffects = new(new(true, [new(ParametricFilterType.Notch, 440)], -2),
                new(true, -26, 4, 15, 180), new(true, -3, 100)),
            MicrophoneVoiceChain = new(false, new(new MicrophoneDeEsserSettings(true)), new(), new(), new(true, 18)),
            Soundboard = new([new("Aplausos", "#FF8800", SoundboardPlaybackMode.OneShot, -6, 3, @"C:\Sons\Aplausos.wav")])
        };
    }

    private static StudioSettings Other => new()
    {
        Language = "es-ES", Window = new(10, 20, 900, 700),
        Endpoints = [new("other-output", EndpointDirection.Playback, 80, false)],
        Soundboard = new([new("Risadas", "#00FF00", SoundboardPlaybackMode.Loop, -3, null, @"D:\Efeitos\Risadas.wav")])
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StudioSettings OtherWithSampleSound
    {
        get
        {
            var sample = Sample;
            return Other with
            {
                Equalizer = sample.Equalizer, EqualizerPreview = sample.EqualizerPreview,
                AdvancedEffects = sample.AdvancedEffects, MicrophoneVoiceChain = sample.MicrophoneVoiceChain
            };
        }
    }

    [Fact]
    public async Task ExportWritesOnlyEqualizersEffectsAndVoiceWithoutMachineData()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        Assert.Equal(SettingsFileState.Missing, (await store.LoadAsync(Token)).State);
        string target = Path.Combine(directory.Path, "meu-perfil.json");

        var exported = await store.ExportPortableProfileAsync(Sample, target, Token);

        Assert.True(exported.Success, exported.Message);
        Assert.Equal(StudioStrings.Get("PortableProfile.Exported"), exported.Message);
        byte[] bytes = File.ReadAllBytes(target);
        Assert.Equal(SettingsJson.EncodePortable(PortableProfile.From(Sample)), bytes);
        var root = JsonNode.Parse(bytes)!.AsObject();
        string[] expectedKeys = ["format", "formatVersion", "equalizer", "equalizerPreview", "advancedEffects", "microphoneVoiceChain"];
        Assert.Equal(expectedKeys, root.Select(property => property.Key).ToArray());
        Assert.Equal(PortableProfile.FormatName, (string?)root["format"]);
        Assert.Equal(PortableProfile.CurrentFormatVersion, (int)root["formatVersion"]!);
        // Nenhum identificador de dispositivo, caminho de som, idioma ou janela deste computador vai para o arquivo.
        string text = Encoding.UTF8.GetString(bytes);
        foreach (string machine in new[] { "missing-output", "fifine-mic-id", "Aplausos", "endpointId", "filePath",
                     "language", "en-US", "window", "soundboard", "playback", "capture", "schemaVersion" })
            Assert.DoesNotContain(machine, text, StringComparison.OrdinalIgnoreCase);
        // Exportar não cria nem altera o arquivo em uso, o backup automático ou a trava.
        Assert.False(File.Exists(directory.FilePath));
        Assert.False(File.Exists(store.BackupPath));
        Assert.False(File.Exists(store.LockPath));
        Assert.Equal(SettingsFileState.Missing, store.State);
        Assert.Equal(target, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    [Fact]
    public async Task ReadReturnsTheSameSoundSettingsAndApplyKeepsEverythingElseFromTheCurrentSettings()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string target = Path.Combine(directory.Path, "perfil.json");
        Assert.True((await store.ExportPortableProfileAsync(Sample, target, Token)).Success);
        byte[] original = File.ReadAllBytes(target);

        var read = await SettingsStore.ReadPortableProfileAsync(target, Token);

        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        Assert.Equal(StudioStrings.Get("PortableProfile.Read"), read.Message);
        Assert.NotNull(read.Profile);
        var sample = Sample;
        Assert.True(sample.Equalizer.SameAs(read.Profile.Equalizer));
        Assert.True(sample.EqualizerPreview.SameAs(read.Profile.EqualizerPreview));
        Assert.True(sample.AdvancedEffects.SameAs(read.Profile.AdvancedEffects));
        Assert.True(sample.MicrophoneVoiceChain.SameAs(read.Profile.MicrophoneVoiceChain));
        Assert.Equal(original, File.ReadAllBytes(target));

        var other = Other;
        var applied = read.Profile.ApplyTo(other);

        Assert.Equal(SettingsJson.Encode(OtherWithSampleSound), SettingsJson.Encode(applied));
        Assert.Equal("es-ES", applied.Language);
        Assert.Equal(other.Window, applied.Window);
        Assert.Equal(other.Endpoints, applied.Endpoints);
        Assert.Equal(other.Playback, applied.Playback);
        Assert.Equal(other.Capture, applied.Capture);
        Assert.True(other.Soundboard.SameAs(applied.Soundboard));
    }

    [Fact]
    public void DefaultProfileRoundTripsAndResetsOnlyTheSoundSettings()
    {
        var neutral = SettingsJson.DecodePortable(SettingsJson.EncodePortable(PortableProfile.From(new StudioSettings())));
        var sample = Sample;

        var applied = neutral.ApplyTo(sample);

        var defaults = new StudioSettings();
        Assert.True(defaults.Equalizer.SameAs(applied.Equalizer));
        Assert.True(defaults.EqualizerPreview.SameAs(applied.EqualizerPreview));
        Assert.True(defaults.AdvancedEffects.SameAs(applied.AdvancedEffects));
        Assert.True(defaults.MicrophoneVoiceChain.SameAs(applied.MicrophoneVoiceChain));
        Assert.Equal(sample.Endpoints, applied.Endpoints);
        Assert.Equal(sample.Window, applied.Window);
        Assert.Equal("en-US", applied.Language);
        Assert.True(sample.Soundboard.SameAs(applied.Soundboard));
    }

    [Fact]
    public async Task ImportKeepsMachineDataReplacesSoundSettingsAndKeepsThePreviousFileAsAutomaticBackup()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        Assert.True((await store.SaveAsync(Other, Token)).Success);
        byte[] previous = File.ReadAllBytes(directory.FilePath);
        string target = Path.Combine(directory.Path, "perfil.json");
        Assert.True((await store.ExportPortableProfileAsync(Sample, target, Token)).Success);
        var read = await SettingsStore.ReadPortableProfileAsync(target, Token);
        Assert.NotNull(read.Profile);

        var imported = await store.ImportPortableProfileAsync(Other, read.Profile, Token);

        Assert.True(imported.Success, imported.Message);
        Assert.Equal(SettingsJson.Encode(OtherWithSampleSound), File.ReadAllBytes(directory.FilePath));
        Assert.Equal(previous, File.ReadAllBytes(store.BackupPath));
        var reloaded = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(SettingsFileState.Ready, reloaded.State);
        Assert.Equal("es-ES", reloaded.Settings.Language);
        Assert.Equal(Other.Endpoints, reloaded.Settings.Endpoints);
        Assert.True(Sample.MicrophoneVoiceChain.SameAs(reloaded.Settings.MicrophoneVoiceChain));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public async Task ImportIsRefusedBeforeLoadingAndOnConflictWithAnotherInstance()
    {
        using var directory = new TemporarySettingsDirectory();
        var profile = PortableProfile.From(Sample);
        var unloaded = new SettingsStore(directory.FilePath);
        var refused = await unloaded.ImportPortableProfileAsync(Other, profile, Token);
        Assert.False(refused.Success);
        Assert.Equal(StudioStrings.Get("SettingsStore.GravacaoProtegidaOArquivoExistente"), refused.Message);
        Assert.False(File.Exists(directory.FilePath));

        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        Assert.True((await store.SaveAsync(Other, Token)).Success);
        var concurrent = new SettingsStore(directory.FilePath);
        await concurrent.LoadAsync(Token);
        Assert.True((await concurrent.SaveAsync(Other with { Language = "pt-BR" }, Token)).Success);
        byte[] current = File.ReadAllBytes(directory.FilePath);

        var conflict = await store.ImportPortableProfileAsync(Other, profile, Token);

        Assert.False(conflict.Success);
        Assert.Equal(StudioStrings.Get("SettingsStore.AConfiguracaoFoiModificadaPor"), conflict.Message);
        Assert.Equal(SettingsFileState.Conflict, store.State);
        Assert.Equal(current, File.ReadAllBytes(directory.FilePath));
    }

    [Theory]
    [InlineData("settings.json")]
    [InlineData("SETTINGS.JSON")]
    [InlineData("settings.json.bak")]
    [InlineData("settings.json.lock")]
    public async Task ExportRefusesTheStoreFileAndItsSupportFiles(string name)
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        Assert.True((await store.SaveAsync(Other, Token)).Success);
        byte[] saved = File.ReadAllBytes(directory.FilePath);
        string target = Path.Combine(directory.Path, name);
        bool existed = File.Exists(target);
        byte[]? before = existed ? File.ReadAllBytes(target) : null;

        var result = await store.ExportPortableProfileAsync(Sample, target, Token);

        Assert.False(result.Success);
        Assert.Equal(StudioStrings.Get("SettingsBackup.ProtectedPath"), result.Message);
        Assert.Equal(saved, File.ReadAllBytes(directory.FilePath));
        if (existed) Assert.Equal(before, File.ReadAllBytes(target));
        else Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task ExportRefusesAnEmptyPathAndInvalidSoundSettings()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string target = Path.Combine(directory.Path, "perfil.json");

        var empty = await store.ExportPortableProfileAsync(Sample, "  ", Token);
        // O equalizador principal só aceita o modo básico; o avançado de 31 bandas fica na prévia.
        var invalid = await store.ExportPortableProfileAsync(Sample with { Equalizer = Sample.EqualizerPreview.Advanced }, target, Token);

        Assert.False(empty.Success);
        Assert.Equal(StudioStrings.Get("SettingsBackup.InvalidPath"), empty.Message);
        Assert.False(invalid.Success);
        Assert.StartsWith(StudioStrings.Get("SettingsStore.PreferenciasInvalidasAConfiguracaoValida"), invalid.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Theory]
    [InlineData("invalid json", false)]
    [InlineData("{}", false)]
    [InlineData("[]", false)]
    [InlineData("{\"schemaVersion\":8}", false)]
    [InlineData("{\"format\":\"waveStudioPortableProfile\",\"format\":\"waveStudioPortableProfile\",\"formatVersion\":1}", false)]
    [InlineData("{\"format\":\"outroFormato\",\"formatVersion\":1}", false)]
    [InlineData("{\"format\":\"WAVESTUDIOPORTABLEPROFILE\",\"formatVersion\":1}", false)]
    [InlineData("{\"format\":\"waveStudioPortableProfile\",\"formatVersion\":\"1\"}", false)]
    [InlineData("{\"format\":\"waveStudioPortableProfile\",\"formatVersion\":1}", false)]
    [InlineData("{\"format\":\"waveStudioPortableProfile\",\"formatVersion\":2,\"future\":true}", true)]
    [InlineData("{\"format\":\"waveStudioPortableProfile\",\"formatVersion\":0}", true)]
    public async Task ReadRefusesInvalidOrIncompatibleFilesWithoutChangingThem(string json, bool unsupported)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "perfil.json");
        byte[] original = Encoding.UTF8.GetBytes(json);
        File.WriteAllBytes(path, original);

        var read = await SettingsStore.ReadPortableProfileAsync(path, Token);

        Assert.Equal(unsupported ? SettingsBackupReadStatus.Unsupported : SettingsBackupReadStatus.Invalid, read.Status);
        Assert.Null(read.Profile);
        Assert.Equal(StudioStrings.Get(unsupported ? "PortableProfile.Unsupported" : "PortableProfile.Invalid"), read.Message);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("endpoints", false)]
    [InlineData("language", false)]
    [InlineData("soundboard", false)]
    [InlineData("missingVoiceChain", false)]
    [InlineData("missingLimiterRelease", false)]
    [InlineData("nullEqualizer", false)]
    [InlineData("advancedMainEqualizer", false)]
    [InlineData("futureVersion", true)]
    public async Task ReadRefusesAlteredProfilesWithMachineDataMissingFieldsOrAnotherVersion(string change, bool unsupported)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "perfil.json");
        var node = JsonNode.Parse(SettingsJson.EncodePortable(PortableProfile.From(Sample)))!.AsObject();
        switch (change)
        {
            // Campos do backup completo não fazem parte do perfil portátil e são recusados, não ignorados.
            case "endpoints": node["endpoints"] = new JsonArray(); break;
            case "language": node["language"] = "en-US"; break;
            case "soundboard": node["soundboard"] = new JsonObject { ["pads"] = new JsonArray() }; break;
            case "missingVoiceChain": Assert.True(node.Remove("microphoneVoiceChain")); break;
            case "missingLimiterRelease": Assert.True(node["advancedEffects"]!["limiter"]!.AsObject().Remove("releaseMs")); break;
            case "nullEqualizer": node["equalizer"] = null; break;
            case "advancedMainEqualizer": node["equalizer"] = node["equalizerPreview"]!["advanced"]!.DeepClone(); break;
            case "futureVersion": node["formatVersion"] = PortableProfile.CurrentFormatVersion + 1; break;
            default: throw new ArgumentOutOfRangeException(nameof(change));
        }
        byte[] original = Encoding.UTF8.GetBytes(node.ToJsonString());
        File.WriteAllBytes(path, original);

        var read = await SettingsStore.ReadPortableProfileAsync(path, Token);

        Assert.Equal(unsupported ? SettingsBackupReadStatus.Unsupported : SettingsBackupReadStatus.Invalid, read.Status);
        Assert.Null(read.Profile);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task FullBackupAndPortableProfileAreNotInterchangeable()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string backup = Path.Combine(directory.Path, "backup.json");
        string profile = Path.Combine(directory.Path, "perfil.json");
        Assert.True((await store.ExportBackupAsync(Sample, backup, Token)).Success);
        Assert.True((await store.ExportPortableProfileAsync(Sample, profile, Token)).Success);

        var backupAsProfile = await SettingsStore.ReadPortableProfileAsync(backup, Token);
        var profileAsBackup = await SettingsStore.ReadBackupAsync(profile, Token);

        Assert.Equal(SettingsBackupReadStatus.Invalid, backupAsProfile.Status);
        Assert.Null(backupAsProfile.Profile);
        Assert.Equal(SettingsBackupReadStatus.Invalid, profileAsBackup.Status);
        Assert.Null(profileAsBackup.Settings);
    }

    [Fact]
    public async Task ReadReportsMissingAndTooLargeFiles()
    {
        using var directory = new TemporarySettingsDirectory();
        string large = Path.Combine(directory.Path, "grande.json");
        File.WriteAllBytes(large, new byte[SettingsJson.MaximumBytes + 1]);

        var missing = await SettingsStore.ReadPortableProfileAsync(Path.Combine(directory.Path, "ausente.json"), Token);
        var tooLarge = await SettingsStore.ReadPortableProfileAsync(large, Token);
        var empty = await SettingsStore.ReadPortableProfileAsync("", Token);

        Assert.Equal(SettingsBackupReadStatus.Missing, missing.Status);
        Assert.Equal(StudioStrings.Get("PortableProfile.Missing"), missing.Message);
        Assert.Equal(SettingsBackupReadStatus.TooLarge, tooLarge.Status);
        Assert.Equal(StudioStrings.Get("PortableProfile.TooLarge"), tooLarge.Message);
        Assert.Equal(SettingsBackupReadStatus.Unreadable, empty.Status);
        Assert.Equal(StudioStrings.Get("PortableProfile.Unreadable"), empty.Message);
        Assert.Null(missing.Profile);
        Assert.Null(tooLarge.Profile);
        Assert.Null(empty.Profile);
        Assert.Equal(SettingsJson.MaximumBytes + 1, new FileInfo(large).Length);
    }
}
