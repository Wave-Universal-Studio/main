using System.Globalization;
using WaveStudio.Audio;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// CFG-I2: botões Exportar backup e Restaurar backup em Configurações. Os seletores de arquivo e a confirmação
// modal são substituídos por delegados; todos os arquivos são sintéticos e ficam na pasta temporária exclusiva
// de cada teste. Os dispositivos salvos não existem nesta máquina, então nenhum nível do Windows é tocado.
[Collection("MainForm UI")]
public sealed class PreferencesBackupUiTests
{
    private sealed class Dialogs
    {
        public string? ExportPath;
        public string? RestorePath;
        public bool Confirm;
        public readonly List<string> Confirmations = [];
        public int ExportChoices;
        public int RestoreChoices;

        public PreferencesBackupDialogs Create() => new(
            () => { ExportChoices++; return ExportPath; },
            () => { RestoreChoices++; return RestorePath; },
            message => { Confirmations.Add(message); return Confirm; });
    }

    private sealed class BackupWindow(MainForm form) : IAsyncDisposable
    {
        public MainForm Form { get; } = form;
        public Label Status { get; } = PreferencesUiTests.Descendants(form).OfType<Label>().Single(label =>
            label.AccessibleName?.StartsWith(StudioStrings.Get("MainForm.Preferences.EstadoDoArmazenamentoDePreferencias"), StringComparison.Ordinal) == true);
        public Button Export { get; } = ButtonWith(form, "SettingsBackup.ExportButton");
        public Button Restore { get; } = ButtonWith(form, "SettingsBackup.RestoreButton");

        public static async Task<BackupWindow> OpenAsync(string settingsPath, Dialogs dialogs, List<string> warnings)
        {
            var form = new MainForm(new SettingsStore(settingsPath), warnings.Add, backupDialogs: dialogs.Create())
                { ShowInTaskbar = false, Opacity = 0 };
            var window = new BackupWindow(form);
            form.Show();
            // O botão só recebe o clique com a aba de Configurações visível.
            var tabs = PreferencesUiTests.Descendants(form).OfType<TabControl>().First();
            tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == StudioStrings.Get("Settings.Tab"));
            await PreferencesUiTests.PumpUntilAsync(() => window.Status.Text.Length > 0 && form.StartupTask.IsCompleted);
            form.StartupTask.GetAwaiter().GetResult();
            return window;
        }

        public async Task ClickAndWaitAsync(Button button, string finalStatus)
        {
            Assert.True(button.Enabled);
            button.PerformClick();
            // Restaurar volta a ficar disponível só quando a operação termina (o armazenamento destes testes é gravável).
            await PreferencesUiTests.PumpUntilAsync(() => Status.Text == finalStatus && Restore.Enabled);
        }

        public async ValueTask DisposeAsync()
        {
            Form.Close();
            await PreferencesUiTests.PumpUntilAsync(() => Form.IsDisposed);
        }
    }

    private static Button ButtonWith(Control form, string key) =>
        PreferencesUiTests.Descendants(form).OfType<Button>().Single(button => button.Text == StudioStrings.Get(key));

    private static string OtherLanguage => CultureInfo.CurrentUICulture.Name == "en-US" ? "es-ES" : "en-US";

    private static StudioSettings Current => new()
    {
        Playback = new(false, "absent-current-output"), Capture = new(),
        Endpoints = [new("absent-current-output", EndpointDirection.Playback, 25, true, 50)]
    };

    private static StudioSettings Backup => new()
    {
        Language = OtherLanguage,
        Playback = new(), Capture = new(false, "absent-backup-capture"),
        Endpoints =
        [
            new("absent-backup-output", EndpointDirection.Playback, 40, false, -20),
            new("absent-backup-capture", EndpointDirection.Capture, 60, true)
        ]
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ExportWritesTheLoadedPreferencesToTheChosenFileWithoutChangingTheStore() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        File.WriteAllBytes(directory.FilePath, SettingsJson.Encode(Current));
        string folder = Directory.CreateDirectory(Path.Combine(directory.Path, "exportado")).FullName;
        var dialogs = new Dialogs { ExportPath = Path.Combine(folder, "backup.json") };
        var warnings = new List<string>();
        await using (var window = await BackupWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            await window.ClickAndWaitAsync(window.Export, StudioStrings.Get("SettingsBackup.Exported"));
            Assert.Equal(1, dialogs.ExportChoices);
            Assert.Empty(dialogs.Confirmations);
            Assert.True(window.Export.Enabled);
        }
        var read = await SettingsStore.ReadBackupAsync(dialogs.ExportPath, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        var exported = read.Settings;
        Assert.NotNull(exported);
        Assert.Equal(Current.Playback, exported.Playback);
        Assert.Equal(Current.Capture, exported.Capture);
        Assert.Equal(Current.Endpoints, exported.Endpoints);
        var stored = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(Current.Playback, stored.Settings.Playback);
        Assert.Equal(Current.Endpoints, stored.Settings.Endpoints);
        Assert.Equal(dialogs.ExportPath, Assert.Single(Directory.GetFiles(folder)));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ExportCancelledOrOntoTheStoreFilesChangesNothing() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        byte[] original = SettingsJson.Encode(Current);
        File.WriteAllBytes(directory.FilePath, original);
        var dialogs = new Dialogs();
        var warnings = new List<string>();
        await using (var window = await BackupWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            await window.ClickAndWaitAsync(window.Export, StudioStrings.Get("SettingsBackup.NoFileChosen"));
            dialogs.ExportPath = directory.FilePath;
            await window.ClickAndWaitAsync(window.Export, StudioStrings.Get("SettingsBackup.ProtectedPath"));
            dialogs.ExportPath = directory.FilePath + ".bak";
            await window.ClickAndWaitAsync(window.Export, StudioStrings.Get("SettingsBackup.ProtectedPath"));
            Assert.Equal(3, dialogs.ExportChoices);
            Assert.Equal(original, File.ReadAllBytes(directory.FilePath));
            Assert.False(File.Exists(directory.FilePath + ".bak"));
        }
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ConfirmedRestoreReplacesTheStoreKeepsThePreviousAsBackupAndAppliesInMemory() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        File.WriteAllBytes(directory.FilePath, SettingsJson.Encode(Current));
        string source = Path.Combine(directory.Path, "backup.json");
        byte[] backupBytes = SettingsJson.Encode(Backup);
        File.WriteAllBytes(source, backupBytes);
        var dialogs = new Dialogs { RestorePath = source, Confirm = true };
        var warnings = new List<string>();
        await using (var window = await BackupWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            var followCapture = PreferencesUiTests.Descendants(window.Form).OfType<CheckBox>()
                .Single(check => check.Text == StudioStrings.Get("MainForm.SeguirPadraoMultimidiaDeCaptura"));
            Assert.True(followCapture.Checked);

            await window.ClickAndWaitAsync(window.Restore, StudioStrings.Get("SettingsStore.PreferenciasSalvasLocalmente"));

            string summary = Assert.Single(dialogs.Confirmations);
            Assert.Equal(StudioStrings.Format("SettingsBackup.RestoreConfirm", "backup.json", Environment.NewLine,
                StudioStrings.Get("MainForm.Preferences.SeguirPadraoMultimidia"), "absent-backup-capture", 2, 0), summary);
            // Aplicado em memória: a captura deixa de seguir o padrão e o idioma fica para a próxima abertura.
            Assert.False(followCapture.Checked);
            string nextOpening = StudioStrings.Format("Language.NextOpening", CultureInfo.GetCultureInfo(OtherLanguage).NativeName);
            Assert.Contains(PreferencesUiTests.Descendants(window.Form).OfType<Label>(), label => label.Text.Contains(nextOpening, StringComparison.Ordinal));
            var previous = SettingsJson.Decode(File.ReadAllBytes(directory.FilePath + ".bak"));
            Assert.Equal(Current.Playback, previous.Playback);
            Assert.Equal(Current.Endpoints, previous.Endpoints);
        }
        var stored = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(Backup.Language, stored.Settings.Language);
        Assert.Equal(Backup.Playback, stored.Settings.Playback);
        Assert.Equal(Backup.Capture, stored.Settings.Capture);
        Assert.Equal(Backup.Endpoints, stored.Settings.Endpoints);
        Assert.Equal(backupBytes, File.ReadAllBytes(source));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Theory]
    [InlineData("cancelar")]
    [InlineData("seletor")]
    [InlineData("invalido")]
    [InlineData("futuro")]
    [InlineData("ausente")]
    [Trait("Category", "WindowsIntegration")]
    public Task RestoreWithoutConfirmationOrWithARejectedFileChangesNothing(string scenario) => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        byte[] original = SettingsJson.Encode(Current);
        File.WriteAllBytes(directory.FilePath, original);
        string source = Path.Combine(directory.Path, "backup.json");
        switch (scenario)
        {
            case "invalido": File.WriteAllText(source, "{ não é json"); break;
            case "futuro": File.WriteAllText(source, "{\"schemaVersion\":99,\"future\":true}"); break;
            case "ausente": break;
            default: File.WriteAllBytes(source, SettingsJson.Encode(Backup)); break;
        }
        byte[]? sourceBytes = File.Exists(source) ? File.ReadAllBytes(source) : null;
        var dialogs = new Dialogs { RestorePath = scenario == "seletor" ? null : source, Confirm = false };
        string expected = scenario switch
        {
            "cancelar" => StudioStrings.Get("SettingsBackup.RestoreCancelled"),
            "seletor" => StudioStrings.Get("SettingsBackup.NoFileChosen"),
            "invalido" => StudioStrings.Get("SettingsBackup.Invalid"),
            "futuro" => StudioStrings.Get("SettingsBackup.Unsupported"),
            _ => StudioStrings.Get("SettingsBackup.Missing")
        };
        var warnings = new List<string>();
        await using (var window = await BackupWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            var followCapture = PreferencesUiTests.Descendants(window.Form).OfType<CheckBox>()
                .Single(check => check.Text == StudioStrings.Get("MainForm.SeguirPadraoMultimidiaDeCaptura"));
            await window.ClickAndWaitAsync(window.Restore, expected);
            Assert.Equal(1, dialogs.RestoreChoices);
            if (scenario == "cancelar") Assert.Single(dialogs.Confirmations);
            else Assert.Empty(dialogs.Confirmations);
            Assert.Equal(original, File.ReadAllBytes(directory.FilePath));
            Assert.False(File.Exists(directory.FilePath + ".bak"));
            Assert.True(followCapture.Checked);
            Assert.True(window.Export.Enabled);
        }
        Assert.Equal(sourceBytes, File.Exists(source) ? File.ReadAllBytes(source) : null);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ProtectedFilesDisableExportAndRestoreOverACorruptFileArchivesTheOriginal() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        File.WriteAllText(directory.FilePath, "{\"schemaVersion\":99,\"future\":true}");
        var dialogs = new Dialogs { ExportPath = Path.Combine(directory.Path, "nunca.json") };
        var warnings = new List<string>();
        await using (var window = await BackupWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            // Versão futura: nem exportar (seriam só padrões desta abertura) nem restaurar por cima.
            Assert.False(window.Export.Enabled);
            Assert.False(window.Restore.Enabled);
        }

        File.WriteAllText(directory.FilePath, "corrupt original");
        byte[] corrupt = File.ReadAllBytes(directory.FilePath);
        string source = Path.Combine(directory.Path, "backup.json");
        File.WriteAllBytes(source, SettingsJson.Encode(Backup));
        dialogs.RestorePath = source;
        dialogs.Confirm = true;
        await using (var window = await BackupWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            Assert.False(window.Export.Enabled);
            Assert.True(window.Restore.Enabled);
            window.Restore.PerformClick();
            await PreferencesUiTests.PumpUntilAsync(() => window.Status.Text.StartsWith(
                StudioStrings.Get("SettingsStore.PreferenciasRecuperadasOOriginalInvalido"), StringComparison.Ordinal) && window.Restore.Enabled);
            Assert.True(window.Export.Enabled);
        }
        Assert.Equal(0, dialogs.ExportChoices);
        string archived = Assert.Single(Directory.GetFiles(directory.Path, "settings.json.corrupt-*.json"));
        Assert.Equal(corrupt, File.ReadAllBytes(archived));
        var stored = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.Equal(Backup.Capture, stored.Settings.Capture);
        Assert.Equal(Backup.Endpoints, stored.Settings.Endpoints);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });
}
