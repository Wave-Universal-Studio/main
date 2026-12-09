using System.Globalization;
using WaveStudio.Audio;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// CFG-I4: botões Exportar perfil portátil e Importar perfil portátil em Configurações. Os seletores de arquivo e
// a confirmação modal são substituídos por delegados; todos os arquivos são sintéticos e ficam na pasta temporária
// exclusiva de cada teste. Os dispositivos salvos não existem nesta máquina, então nenhum nível do Windows é tocado.
[Collection("MainForm UI")]
public sealed class PortableProfileUiTests
{
    private sealed class Dialogs
    {
        public string? ExportPath;
        public string? ImportPath;
        public bool Confirm;
        public readonly List<string> Confirmations = [];
        public int ExportChoices;
        public int ImportChoices;

        public PortableProfileDialogs Create() => new(
            () => { ExportChoices++; return ExportPath; },
            () => { ImportChoices++; return ImportPath; },
            message => { Confirmations.Add(message); return Confirm; });
    }

    private sealed class ProfileWindow(MainForm form) : IAsyncDisposable
    {
        public MainForm Form { get; } = form;
        public Label Status { get; } = PreferencesUiTests.Descendants(form).OfType<Label>().Single(label =>
            label.AccessibleName?.StartsWith(StudioStrings.Get("MainForm.Preferences.EstadoDoArmazenamentoDePreferencias"), StringComparison.Ordinal) == true);
        public Button Export { get; } = ButtonWith(form, "PortableProfile.ExportButton");
        public Button Import { get; } = ButtonWith(form, "PortableProfile.ImportButton");
        public Button Restore { get; } = ButtonWith(form, "SettingsBackup.RestoreButton");
        public EqualizerPreviewPanel Equalizer { get; } =
            PreferencesUiTests.Descendants(form).OfType<MicrophoneTestPanel>().Single().Equalizer;

        public static async Task<ProfileWindow> OpenAsync(string settingsPath, Dialogs dialogs, List<string> warnings)
        {
            var form = new MainForm(new SettingsStore(settingsPath), warnings.Add, portableDialogs: dialogs.Create())
                { ShowInTaskbar = false, Opacity = 0 };
            var window = new ProfileWindow(form);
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
            // Importar volta a ficar disponível só quando a operação termina (o armazenamento destes testes é gravável).
            await PreferencesUiTests.PumpUntilAsync(() => Status.Text == finalStatus && Import.Enabled);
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

    // Criado uma vez: Create gera um GUID aleatório para o perfil nomeado, e as comparações precisam dele.
    private static readonly EqualizerPreferences NamedEqualizer = EqualizerProfileSettingsTests.Named();

    // Preferências em uso, com idioma, seleções e níveis salvos que o perfil portátil não pode alterar.
    private static StudioSettings Current => new()
    {
        Language = OtherLanguage,
        Playback = new(false, "absent-current-output"), Capture = new(),
        Endpoints = [new("absent-current-output", EndpointDirection.Playback, 25, true, 50)]
    };

    private static byte[] ProfileBytes() =>
        SettingsJson.EncodePortable(PortableProfile.From(new StudioSettings { Equalizer = NamedEqualizer }));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ExportWritesOnlyThePortablePartsWithoutChangingTheStore() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        byte[] original = SettingsJson.Encode(Current with { Equalizer = NamedEqualizer });
        File.WriteAllBytes(directory.FilePath, original);
        string folder = Directory.CreateDirectory(Path.Combine(directory.Path, "exportado")).FullName;
        var dialogs = new Dialogs { ExportPath = Path.Combine(folder, "perfil.json") };
        var warnings = new List<string>();
        await using (var window = await ProfileWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            await window.ClickAndWaitAsync(window.Export, StudioStrings.Get("PortableProfile.Exported"));
            Assert.Equal(1, dialogs.ExportChoices);
            Assert.Empty(dialogs.Confirmations);
            Assert.True(window.Export.Enabled);
            Assert.Equal(original, File.ReadAllBytes(directory.FilePath));
        }
        var read = await SettingsStore.ReadPortableProfileAsync(dialogs.ExportPath, Token);
        Assert.Equal(SettingsBackupReadStatus.Read, read.Status);
        Assert.NotNull(read.Profile);
        Assert.True(NamedEqualizer.SameAs(read.Profile.Equalizer));
        // Nenhum dado da máquina: nem identificadores de dispositivos nem o idioma escolhido.
        string text = File.ReadAllText(dialogs.ExportPath);
        Assert.DoesNotContain("absent-current-output", text, StringComparison.Ordinal);
        Assert.DoesNotContain(OtherLanguage, text, StringComparison.Ordinal);
        Assert.Equal(dialogs.ExportPath, Assert.Single(Directory.GetFiles(folder)));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ConfirmedImportReplacesOnlyThePortablePartsAndAppliesInMemory() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        File.WriteAllBytes(directory.FilePath, SettingsJson.Encode(Current));
        string source = Path.Combine(directory.Path, "perfil.json");
        byte[] profileBytes = ProfileBytes();
        File.WriteAllBytes(source, profileBytes);
        var dialogs = new Dialogs { ImportPath = source, Confirm = true };
        var warnings = new List<string>();
        await using (var window = await ProfileWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            var followCapture = PreferencesUiTests.Descendants(window.Form).OfType<CheckBox>()
                .Single(check => check.Text == StudioStrings.Get("MainForm.SeguirPadraoMultimidiaDeCaptura"));
            Assert.True(followCapture.Checked);
            Assert.False(NamedEqualizer.SameAs(window.Equalizer.Preferences));

            await window.ClickAndWaitAsync(window.Import, StudioStrings.Get("SettingsStore.PreferenciasSalvasLocalmente"));

            string summary = Assert.Single(dialogs.Confirmations);
            Assert.Equal(StudioStrings.Format("PortableProfile.ImportConfirm", "perfil.json", Environment.NewLine, 1), summary);
            // Aplicado em memória: o equalizador mostra o perfil importado e as seleções continuam as mesmas.
            Assert.True(NamedEqualizer.SameAs(window.Equalizer.Preferences));
            Assert.True(followCapture.Checked);
            var previous = SettingsJson.Decode(File.ReadAllBytes(directory.FilePath + ".bak"));
            Assert.True(new EqualizerPreferences().SameAs(previous.Equalizer));
            Assert.Equal(Current.Playback, previous.Playback);
        }
        // Depois de fechar (que leva ao arquivo o estado da tela), o equalizador importado continua gravado.
        var stored = await new SettingsStore(directory.FilePath).LoadAsync(Token);
        Assert.True(NamedEqualizer.SameAs(stored.Settings.Equalizer));
        Assert.Equal(Current.Language, stored.Settings.Language);
        Assert.Equal(Current.Playback, stored.Settings.Playback);
        Assert.Equal(Current.Capture, stored.Settings.Capture);
        Assert.Equal(Current.Endpoints, stored.Settings.Endpoints);
        Assert.Equal(profileBytes, File.ReadAllBytes(source));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Theory]
    [InlineData("cancelar")]
    [InlineData("seletor")]
    [InlineData("backup")]
    [InlineData("futuro")]
    [InlineData("ausente")]
    [Trait("Category", "WindowsIntegration")]
    public Task ImportWithoutConfirmationOrWithARejectedFileChangesNothing(string scenario) => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        byte[] original = SettingsJson.Encode(Current);
        File.WriteAllBytes(directory.FilePath, original);
        string source = Path.Combine(directory.Path, "perfil.json");
        switch (scenario)
        {
            // Um backup completo não é um perfil portátil.
            case "backup": File.WriteAllBytes(source, SettingsJson.Encode(Current with { Equalizer = NamedEqualizer })); break;
            case "futuro": File.WriteAllText(source, "{\"format\":\"waveStudioPortableProfile\",\"formatVersion\":2}"); break;
            case "ausente": break;
            default: File.WriteAllBytes(source, ProfileBytes()); break;
        }
        byte[]? sourceBytes = File.Exists(source) ? File.ReadAllBytes(source) : null;
        var dialogs = new Dialogs { ImportPath = scenario == "seletor" ? null : source, Confirm = false };
        string expected = scenario switch
        {
            "cancelar" => StudioStrings.Get("PortableProfile.ImportCancelled"),
            "seletor" => StudioStrings.Get("SettingsBackup.NoFileChosen"),
            "backup" => StudioStrings.Get("PortableProfile.Invalid"),
            "futuro" => StudioStrings.Get("PortableProfile.Unsupported"),
            _ => StudioStrings.Get("PortableProfile.Missing")
        };
        var warnings = new List<string>();
        await using (var window = await ProfileWindow.OpenAsync(directory.FilePath, dialogs, warnings))
        {
            await window.ClickAndWaitAsync(window.Import, expected);
            Assert.Equal(1, dialogs.ImportChoices);
            if (scenario == "cancelar") Assert.Single(dialogs.Confirmations);
            else Assert.Empty(dialogs.Confirmations);
            Assert.Equal(original, File.ReadAllBytes(directory.FilePath));
            Assert.False(File.Exists(directory.FilePath + ".bak"));
            Assert.False(NamedEqualizer.SameAs(window.Equalizer.Preferences));
            Assert.True(window.Export.Enabled);
        }
        Assert.Equal(sourceBytes, File.Exists(source) ? File.ReadAllBytes(source) : null);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task ProtectedOrCorruptFilesDisableExportAndImport() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        var dialogs = new Dialogs { ExportPath = Path.Combine(directory.Path, "nunca.json"), ImportPath = Path.Combine(directory.Path, "nunca-lido.json") };
        var warnings = new List<string>();
        foreach (string content in new[] { "{\"schemaVersion\":99,\"future\":true}", "corrupt original" })
        {
            File.WriteAllText(directory.FilePath, content);
            byte[] before = File.ReadAllBytes(directory.FilePath);
            await using (var window = await ProfileWindow.OpenAsync(directory.FilePath, dialogs, warnings))
            {
                // Sem preferências carregadas de um arquivo gravável, o perfil não teria em que ser mesclado.
                Assert.False(window.Export.Enabled);
                Assert.False(window.Import.Enabled);
                // A restauração de um backup completo continua sendo o caminho para substituir um arquivo inválido.
                Assert.Equal(content.StartsWith("corrupt", StringComparison.Ordinal), window.Restore.Enabled);
            }
            Assert.Equal(before, File.ReadAllBytes(directory.FilePath));
        }
        Assert.Equal(0, dialogs.ExportChoices);
        Assert.Equal(0, dialogs.ImportChoices);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        Assert.Empty(warnings);
    });
}
