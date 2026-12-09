using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// CFG-I1: backup e restauração explícitos das preferências. Todos os arquivos são sintéticos e ficam na pasta
// temporária exclusiva de cada teste; nenhum dispositivo, nível do Windows ou arquivo de som é usado.
public sealed class SettingsBackupTests
{
    private sealed class FailingWriter : ISettingsWriter
    {
        private readonly SettingsWriter inner = new();
        public bool FailWrite;
        public void WriteNew(string path, byte[] bytes, CancellationToken token)
        {
            if (FailWrite) throw new IOException("falha simulada");
            inner.WriteNew(path, bytes, token);
        }
        public void Commit(string temporary, string target, bool replacing, string? backup) =>
            inner.Commit(temporary, target, replacing, backup);
    }

    private static StudioSettings Sample => new()
    {
        Language = "en-US",
        Playback = new(false, "missing-output"), Capture = new(), Window = new(30, 50, 800, 600, true),
        Endpoints = [new("missing-output", EndpointDirection.Playback, 35.5, true, -40), new("mic", EndpointDirection.Capture, null, false)]
    };

    private static StudioSettings Other => new() { Language = "es-ES", Window = new(10, 20, 900, 700) };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExportWritesTheVersionedFormatAndReadReturnsEquivalentSettingsWithoutTouchingTheStore()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        Assert.Equal(SettingsFileState.Missing, (await store.LoadAsync(Token)).State);
        string target = Path.Combine(directory.Path, "meu-backup.json");

        var exported = await store.ExportBackupAsync(Sample, target, Token);

        Assert.True(exported.Success, exported.Message);
        Assert.Equal(StudioStrings.Get("SettingsBackup.Exported"), exported.Message);
        Assert.Equal(SettingsJson.Encode(Sample), File.ReadAllBytes(target));
        // Exportar não cria nem altera o arquivo em uso, o backup automático ou a trava.
        Assert.False(File.Exists(directory.FilePath));
        Assert.False(File.Exists(store.BackupPath));
        Assert.False(File.Exists(store.LockPath));
        Assert.Equal(SettingsFileState.Missing, store.State);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));

        var read = await SettingsStore.ReadBackupAsync(target, Token);

        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        Assert.Equal(StudioStrings.Get("SettingsBackup.Read"), read.Message);
        Assert.NotNull(read.Settings);
        Assert.Equal(SettingsJson.Encode(Sample), SettingsJson.Encode(read.Settings));
        Assert.Equal(Sample.Endpoints, read.Settings.Endpoints);
        Assert.Equal(Sample.Window, read.Settings.Window);
        Assert.Equal("en-US", read.Settings.Language);
        Assert.Equal(SettingsJson.Encode(Sample), File.ReadAllBytes(target));
    }

    [Fact]
    public async Task ExportReplacesAnExistingFileAtomicallyAndLeavesNoTemporary()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string target = Path.Combine(directory.Path, "backup.json");
        File.WriteAllText(target, "conteúdo anterior");

        Assert.True((await store.ExportBackupAsync(Other, target, Token)).Success);

        Assert.Equal(SettingsJson.Encode(Other), File.ReadAllBytes(target));
        Assert.Equal(target, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    [Fact]
    public async Task ExportFailureKeepsTheExistingTargetAndRemovesTheTemporary()
    {
        using var directory = new TemporarySettingsDirectory();
        var writer = new FailingWriter { FailWrite = true };
        var store = new SettingsStore(directory.FilePath, writer);
        await store.LoadAsync(Token);
        string target = Path.Combine(directory.Path, "backup.json");
        File.WriteAllText(target, "conteúdo anterior");

        var result = await store.ExportBackupAsync(Sample, target, Token);

        Assert.False(result.Success);
        Assert.StartsWith(StudioStrings.Get("SettingsBackup.ExportFailed"), result.Message, StringComparison.Ordinal);
        Assert.EndsWith(nameof(IOException), result.Message, StringComparison.Ordinal);
        Assert.Equal("conteúdo anterior", File.ReadAllText(target));
        Assert.Equal(target, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    [Fact]
    public async Task ExportToAMissingFolderFailsWithoutCreatingIt()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string folder = Path.Combine(directory.Path, "nao-existe");

        var result = await store.ExportBackupAsync(Sample, Path.Combine(folder, "backup.json"), Token);

        Assert.False(result.Success);
        Assert.StartsWith(StudioStrings.Get("SettingsBackup.ExportFailed"), result.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(folder));
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    [Theory]
    [InlineData("settings.json")]
    [InlineData("SETTINGS.JSON")]
    [InlineData("settings.json.bak")]
    [InlineData("settings.json.lock")]
    [InlineData("settings.json.0123456789abcdef0123456789abcdef.tmp")]
    [InlineData("settings.json.corrupt-0123456789abcdef0123456789abcdef.json")]
    public async Task ExportRefusesTheStoreFileAndItsSupportFiles(string name)
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        Assert.True((await store.SaveAsync(Sample, Token)).Success);
        byte[] saved = File.ReadAllBytes(directory.FilePath);
        string target = Path.Combine(directory.Path, name);
        bool existed = File.Exists(target);
        byte[]? before = existed ? File.ReadAllBytes(target) : null;

        var result = await store.ExportBackupAsync(Other, target, Token);

        Assert.False(result.Success);
        Assert.Equal(StudioStrings.Get("SettingsBackup.ProtectedPath"), result.Message);
        Assert.Equal(saved, File.ReadAllBytes(directory.FilePath));
        if (existed) Assert.Equal(before, File.ReadAllBytes(target));
        else Assert.False(File.Exists(target));
        Assert.Equal(SettingsFileState.Ready, store.State);
    }

    [Fact]
    public async Task ExportAcceptsOtherNamesInTheSettingsFolder()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        // Só o nome do arquivo em uso seguido de ponto é reservado; nomes parecidos continuam livres.
        string target = Path.Combine(directory.Path, "settings-backup.json");

        Assert.True((await store.ExportBackupAsync(Sample, target, Token)).Success);
        Assert.Equal(SettingsJson.Encode(Sample), File.ReadAllBytes(target));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("pasta/")]
    public async Task ExportRefusesPathsWithoutAFileName(string path)
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string resolved = path.EndsWith('/') ? Path.Combine(directory.Path, path) : path;

        var result = await store.ExportBackupAsync(Sample, resolved, Token);

        Assert.False(result.Success);
        Assert.Equal(StudioStrings.Get("SettingsBackup.InvalidPath"), result.Message);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Fact]
    public async Task ExportValidatesSettingsBeforeWriting()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        string target = Path.Combine(directory.Path, "backup.json");

        var result = await store.ExportBackupAsync(Sample with { SchemaVersion = StudioSettings.CurrentVersion - 1 }, target, Token);

        Assert.False(result.Success);
        Assert.StartsWith(StudioStrings.Get("SettingsStore.PreferenciasInvalidasAConfiguracaoValida"), result.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task ReadReportsMissingFileAndDirectoryAndEmptyPath()
    {
        using var directory = new TemporarySettingsDirectory();

        var missing = await SettingsStore.ReadBackupAsync(Path.Combine(directory.Path, "ausente.json"), Token);
        var folder = await SettingsStore.ReadBackupAsync(directory.Path, Token);
        var empty = await SettingsStore.ReadBackupAsync("", Token);

        Assert.Equal(SettingsBackupReadStatus.Missing, missing.Status);
        Assert.Equal(StudioStrings.Get("SettingsBackup.Missing"), missing.Message);
        Assert.Equal(SettingsBackupReadStatus.Unreadable, folder.Status);
        Assert.Equal(SettingsBackupReadStatus.Unreadable, empty.Status);
        Assert.Equal(StudioStrings.Get("SettingsBackup.Unreadable"), empty.Message);
        Assert.Null(missing.Settings);
        Assert.Null(folder.Settings);
        Assert.Null(empty.Settings);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Theory]
    [InlineData("invalid json", SettingsBackupReadStatus.Invalid)]
    [InlineData("{}", SettingsBackupReadStatus.Invalid)]
    [InlineData("[]", SettingsBackupReadStatus.Invalid)]
    [InlineData("{\"schemaVersion\":1,\"schemaVersion\":1}", SettingsBackupReadStatus.Invalid)]
    [InlineData("{\"schemaVersion\":1,\"sessions\":[{\"pid\":42}]}", SettingsBackupReadStatus.Invalid)]
    [InlineData("{\"schemaVersion\":1,\"endpoints\":[{\"endpointId\":\"x\",\"direction\":\"Playback\",\"volumePercent\":101}]}", SettingsBackupReadStatus.Invalid)]
    [InlineData("{\"schemaVersion\":0}", SettingsBackupReadStatus.Unsupported)]
    [InlineData("{\"schemaVersion\":99,\"future\":true}", SettingsBackupReadStatus.Unsupported)]
    public async Task ReadRefusesInvalidOrIncompatibleFilesWithoutChangingThem(string json, SettingsBackupReadStatus expected)
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "backup.json");
        byte[] original = Encoding.UTF8.GetBytes(json);
        File.WriteAllBytes(path, original);

        var read = await SettingsStore.ReadBackupAsync(path, Token);

        Assert.Equal(expected, read.Status);
        Assert.Null(read.Settings);
        Assert.Equal(StudioStrings.Get(expected == SettingsBackupReadStatus.Invalid
            ? "SettingsBackup.Invalid" : "SettingsBackup.Unsupported"), read.Message);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task ReadRefusesFilesLargerThanTheSettingsLimit()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "backup.json");
        File.WriteAllBytes(path, new byte[SettingsJson.MaximumBytes + 1]);

        var read = await SettingsStore.ReadBackupAsync(path, Token);

        Assert.Equal(SettingsBackupReadStatus.TooLarge, read.Status);
        Assert.Equal(StudioStrings.Get("SettingsBackup.TooLarge"), read.Message);
        Assert.Null(read.Settings);
        Assert.Equal(SettingsJson.MaximumBytes + 1, new FileInfo(path).Length);
    }

    [Fact]
    public async Task ReadMigratesABackupFromThePreviousSchemaWithAnEmptySoundboard()
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "backup-v7.json");
        // Monta um arquivo da versão 7 a partir do formato atual: mesma estrutura, sem o banco de pads.
        var node = JsonNode.Parse(SettingsJson.Encode(Sample))!.AsObject();
        Assert.True(node.Remove("soundboard"));
        node["schemaVersion"] = StudioSettings.CurrentVersion - 1;
        byte[] original = Encoding.UTF8.GetBytes(node.ToJsonString());
        File.WriteAllBytes(path, original);

        var read = await SettingsStore.ReadBackupAsync(path, Token);

        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        Assert.NotNull(read.Settings);
        Assert.Equal(StudioSettings.CurrentVersion, read.Settings.SchemaVersion);
        Assert.Empty(read.Settings.Soundboard.Pads);
        Assert.Equal(Sample.Endpoints, read.Settings.Endpoints);
        Assert.Equal(SettingsJson.Encode(Sample), SettingsJson.Encode(read.Settings));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task RestoreReplacesSavedSettingsAndKeepsThePreviousOnesAsAutomaticBackup()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        Assert.True((await store.SaveAsync(Other, Token)).Success);
        byte[] previous = File.ReadAllBytes(directory.FilePath);
        string backup = Path.Combine(directory.Path, "backup.json");
        Assert.True((await store.ExportBackupAsync(Sample, backup, Token)).Success);
        var read = await SettingsStore.ReadBackupAsync(backup, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);

        var restored = await store.RestoreBackupAsync(read.Settings!, Token);

        Assert.True(restored.Success, restored.Message);
        Assert.Equal(SettingsJson.Encode(Sample), File.ReadAllBytes(directory.FilePath));
        Assert.Equal(previous, File.ReadAllBytes(store.BackupPath));
        var reloaded = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(SettingsFileState.Ready, reloaded.State);
        Assert.Equal(Sample.Endpoints, reloaded.Settings.Endpoints);
        Assert.Equal("en-US", reloaded.Settings.Language);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        // Uma gravação normal depois da restauração continua permitida pela mesma instância.
        Assert.True((await store.SaveAsync(Other, Token)).Success);
    }

    [Fact]
    public async Task RestoreOverACorruptFileArchivesTheOriginal()
    {
        using var directory = new TemporarySettingsDirectory();
        byte[] corrupt = Encoding.UTF8.GetBytes("{ corrompido");
        File.WriteAllBytes(directory.FilePath, corrupt);
        var store = new SettingsStore(directory.FilePath);
        Assert.Equal(SettingsFileState.Corrupt, (await store.LoadAsync(Token)).State);

        var restored = await store.RestoreBackupAsync(Sample, Token);

        Assert.True(restored.Success, restored.Message);
        Assert.Equal(SettingsJson.Encode(Sample), File.ReadAllBytes(directory.FilePath));
        Assert.Equal(corrupt, File.ReadAllBytes(Assert.Single(Directory.GetFiles(directory.Path, "*.corrupt-*.json"))));
        Assert.False(File.Exists(store.BackupPath));
        Assert.Equal(SettingsFileState.Ready, store.State);
    }

    [Fact]
    public async Task RestoreIsRefusedBeforeLoadingAndForIncompatibleFiles()
    {
        using var directory = new TemporarySettingsDirectory();
        var unloaded = new SettingsStore(directory.FilePath);
        var refused = await unloaded.RestoreBackupAsync(Sample, Token);
        Assert.False(refused.Success);
        Assert.Equal(StudioStrings.Get("SettingsStore.GravacaoProtegidaOArquivoExistente"), refused.Message);
        Assert.False(File.Exists(directory.FilePath));

        byte[] future = Encoding.UTF8.GetBytes("{\"schemaVersion\":99,\"future\":true}");
        File.WriteAllBytes(directory.FilePath, future);
        var store = new SettingsStore(directory.FilePath);
        Assert.Equal(SettingsFileState.Unsupported, (await store.LoadAsync(Token)).State);
        Assert.False((await store.RestoreBackupAsync(Sample, Token)).Success);
        Assert.Equal(future, File.ReadAllBytes(directory.FilePath));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.corrupt-*.json"));
    }

    [Fact]
    public async Task RestoreDetectsAChangeMadeByAnotherInstance()
    {
        using var directory = new TemporarySettingsDirectory();
        var store = new SettingsStore(directory.FilePath);
        await store.LoadAsync(Token);
        Assert.True((await store.SaveAsync(Other, Token)).Success);
        var concurrent = new SettingsStore(directory.FilePath);
        await concurrent.LoadAsync(Token);
        Assert.True((await concurrent.SaveAsync(Other with { Language = "pt-BR" }, Token)).Success);
        byte[] current = File.ReadAllBytes(directory.FilePath);

        var restored = await store.RestoreBackupAsync(Sample, Token);

        Assert.False(restored.Success);
        Assert.Equal(StudioStrings.Get("SettingsStore.AConfiguracaoFoiModificadaPor"), restored.Message);
        Assert.Equal(SettingsFileState.Conflict, store.State);
        Assert.Equal(current, File.ReadAllBytes(directory.FilePath));
    }
}
