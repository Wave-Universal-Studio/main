using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

// Seletores de arquivo e confirmação da exportação e da importação do perfil portátil (CFG-I4). Existem como
// delegados para os testes substituírem os diálogos modais; nulo em um seletor significa que o usuário cancelou.
internal sealed record PortableProfileDialogs(
    Func<string?> ChooseExportPath,
    Func<string?> ChooseImportPath,
    Func<string, bool> ConfirmImport);

// UI do perfil portátil (CFG-I4, item 8), sobre o núcleo do CFG-I3. Exportar grava só equalizadores, efeitos
// avançados e cadeia de voz das preferências em memória num arquivo escolhido pelo usuário, sem alterar as
// preferências em uso. Importar lê e valida o arquivo antes de pedir confirmação; só depois de confirmado grava
// as preferências atuais com essas partes substituídas, pelo mesmo núcleo da restauração do backup (CFG-I2), e
// aplica em memória o que foi gravado. Idioma, janela, seleções, níveis salvos e soundboard não mudam. Nada
// daqui abre dispositivo, reproduz ou captura áudio, altera níveis do Windows ou lê os sons do soundboard.
internal sealed partial class MainForm
{
    private readonly PortableProfileDialogs portableDialogs;
    private readonly Button exportPortable = new() { AutoSize = true, Text = StudioStrings.Get("PortableProfile.ExportButton"), Enabled = false };
    private readonly Button importPortable = new() { AutoSize = true, Text = StudioStrings.Get("PortableProfile.ImportButton"), Enabled = false };

    private void AddPortableProfileControls(FlowLayoutPanel layout)
    {
        exportPortable.AccessibleDescription = StudioStrings.Get("PortableProfile.ExportHint");
        importPortable.AccessibleDescription = StudioStrings.Get("PortableProfile.ImportHint");
        layout.Controls.Add(exportPortable);
        layout.Controls.Add(importPortable);
        exportPortable.Click += (_, _) => RunPreferenceAction(ExportPortableProfileAsync);
        importPortable.Click += (_, _) => RunPreferenceAction(ImportPortableProfileAsync);
    }

    // As duas ações exigem as preferências carregadas de um arquivo gravável. Exportar com o arquivo protegido
    // levaria só os padrões desta abertura; importar mescla o perfil nas preferências em memória, então sobre um
    // arquivo inválido gravaria padrões no lugar dele. Para esse caso existem a redefinição e a restauração.
    private void ShowPortableProfileAvailability()
    {
        bool available = settingsLoaded && store.CanSave && !stopping && !preferenceOperation;
        exportPortable.Enabled = available;
        importPortable.Enabled = available;
    }

    private async Task ExportPortableProfileAsync()
    {
        if (stopping || preferenceOperation || !settingsLoaded || !store.CanSave) return;
        // Leva ao perfil também os ajustes de equalizador, efeitos e voz que ainda aguardavam o salvamento.
        FlushEqualizerPreferences();
        string? path = portableDialogs.ChooseExportPath();
        if (stopping) return;
        if (path is null)
        {
            ShowStorageStatus(StudioStrings.Get("SettingsBackup.NoFileChosen"));
            return;
        }
        var snapshot = settings;
        preferenceOperation = true;
        string message = StudioStrings.Get("PortableProfile.Exporting");
        ShowStorageStatus(message);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            message = (await store.ExportPortableProfileAsync(snapshot, path, timeout.Token)).Message;
        }
        catch (OperationCanceledException)
        {
            message = StudioStrings.Get("MainForm.Preferences.AOperacaoDeArmazenamentoAinda");
        }
        finally
        {
            preferenceOperation = false;
            if (!stopping && !IsDisposed) ShowStorageStatus(message);
        }
    }

    private async Task ImportPortableProfileAsync()
    {
        if (stopping || preferenceOperation || !settingsLoaded || !store.CanSave) return;
        string? path = portableDialogs.ChooseImportPath();
        if (stopping) return;
        if (path is null)
        {
            ShowStorageStatus(StudioStrings.Get("SettingsBackup.NoFileChosen"));
            return;
        }
        PortableProfileReadResult read;
        preferenceOperation = true;
        ShowStorageStatus(StudioStrings.Get("PortableProfile.Reading"));
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            read = await SettingsStore.ReadPortableProfileAsync(path, timeout.Token);
        }
        catch (OperationCanceledException)
        {
            read = new(SettingsBackupReadStatus.Unreadable, null);
        }
        finally
        {
            preferenceOperation = false;
        }
        if (stopping || IsDisposed) return;
        if (read is not { Status: SettingsBackupReadStatus.Read, Profile: { } profile })
        {
            ShowStorageStatus(read.Message);
            return;
        }
        ShowStorageStatus(read.Message);
        if (!portableDialogs.ConfirmImport(ImportSummary(path, profile)))
        {
            if (!stopping && !IsDisposed) ShowStorageStatus(StudioStrings.Get("PortableProfile.ImportCancelled"));
            return;
        }
        if (stopping || IsDisposed || !store.CanSave) return;
        // O delegado só é chamado pelo núcleo depois de levar ao estado em memória os ajustes pendentes e de
        // esperar as gravações em andamento, então o perfil é mesclado nas preferências mais recentes.
        await ReplaceStoredPreferencesAsync(token => store.ImportPortableProfileAsync(settings, profile, token));
    }

    private static string ImportSummary(string path, PortableProfile profile) =>
        StudioStrings.Format("PortableProfile.ImportConfirm", Path.GetFileName(path), Environment.NewLine,
            profile.Equalizer.Profiles.Count);

    private PortableProfileDialogs DefaultPortableDialogs() => new(ChoosePortableExportFile, ChoosePortableImportFile, message =>
        MessageBox.Show(this, message, StudioStrings.Get("PortableProfile.ImportTitle"), MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);

    private string? ChoosePortableExportFile()
    {
        using var dialog = new SaveFileDialog
        {
            Title = StudioStrings.Get("PortableProfile.ExportDialogTitle"),
            Filter = StudioStrings.Get("PortableProfile.FileFilter"),
            DefaultExt = "json", AddExtension = true, OverwritePrompt = true, RestoreDirectory = true,
            FileName = StudioStrings.Get("PortableProfile.DefaultFileName") + "-"
                + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".json"
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private string? ChoosePortableImportFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = StudioStrings.Get("PortableProfile.ImportDialogTitle"),
            Filter = StudioStrings.Get("PortableProfile.FileFilter"),
            CheckFileExists = true, Multiselect = false, RestoreDirectory = true
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }
}
