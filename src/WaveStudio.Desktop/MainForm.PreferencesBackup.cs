using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

// Seletores de arquivo e confirmação da exportação e da restauração de backup (CFG-I2). Existem como delegados
// para os testes substituírem os diálogos modais; nulo em um seletor significa que o usuário cancelou.
internal sealed record PreferencesBackupDialogs(
    Func<string?> ChooseExportPath,
    Func<string?> ChooseRestorePath,
    Func<string, bool> ConfirmRestore);

// UI do backup e da restauração explícitos das preferências (CFG-I2, item 8), sobre o armazenamento do CFG-I1.
// Exportar grava as preferências em memória num arquivo escolhido pelo usuário, sem alterar as preferências em
// uso. Restaurar lê e valida o arquivo antes de pedir confirmação; só depois de confirmado substitui as
// preferências salvas, pelas mesmas proteções da recuperação e da redefinição, e aplica em memória o que foi
// gravado (seleções, equalizadores, efeitos e cadeia de voz; o idioma vale na próxima abertura). Nada daqui
// abre dispositivo, reproduz ou captura áudio, altera níveis do Windows ou lê os sons do soundboard.
internal sealed partial class MainForm
{
    private readonly PreferencesBackupDialogs backupDialogs;
    private readonly Button exportBackup = new() { AutoSize = true, Text = StudioStrings.Get("SettingsBackup.ExportButton"), Enabled = false };
    private readonly Button restoreBackup = new() { AutoSize = true, Text = StudioStrings.Get("SettingsBackup.RestoreButton"), Enabled = false };

    private void AddBackupControls(FlowLayoutPanel layout)
    {
        exportBackup.AccessibleDescription = StudioStrings.Get("SettingsBackup.ExportHint");
        restoreBackup.AccessibleDescription = StudioStrings.Get("SettingsBackup.RestoreHint");
        layout.Controls.Add(exportBackup);
        layout.Controls.Add(restoreBackup);
        exportBackup.Click += (_, _) => RunPreferenceAction(ExportPreferencesBackupAsync);
        restoreBackup.Click += (_, _) => RunPreferenceAction(RestorePreferencesBackupAsync);
    }

    // Exportar só faz sentido com as preferências carregadas de um arquivo gravável: com o arquivo protegido, o
    // que está em memória são padrões desta abertura, não as preferências do usuário. Restaurar segue a regra da
    // redefinição explícita, que também pode substituir um arquivo inválido ou ausente.
    private void ShowBackupAvailability()
    {
        exportBackup.Enabled = settingsLoaded && store.CanSave && !stopping && !preferenceOperation;
        restoreBackup.Enabled = settingsLoaded && store.CanReset && !stopping && !preferenceOperation;
    }

    private async Task ExportPreferencesBackupAsync()
    {
        if (stopping || preferenceOperation || !settingsLoaded || !store.CanSave) return;
        // Leva ao backup também os ajustes de equalizador, efeitos e voz que ainda aguardavam o salvamento.
        FlushEqualizerPreferences();
        string? path = backupDialogs.ChooseExportPath();
        if (stopping) return;
        if (path is null)
        {
            ShowStorageStatus(StudioStrings.Get("SettingsBackup.NoFileChosen"));
            return;
        }
        var snapshot = settings;
        preferenceOperation = true;
        string message = StudioStrings.Get("SettingsBackup.Exporting");
        ShowStorageStatus(message);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            message = (await store.ExportBackupAsync(snapshot, path, timeout.Token)).Message;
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

    private async Task RestorePreferencesBackupAsync()
    {
        if (stopping || preferenceOperation || !settingsLoaded || !store.CanReset) return;
        string? path = backupDialogs.ChooseRestorePath();
        if (stopping) return;
        if (path is null)
        {
            ShowStorageStatus(StudioStrings.Get("SettingsBackup.NoFileChosen"));
            return;
        }
        SettingsBackupReadResult read;
        preferenceOperation = true;
        ShowStorageStatus(StudioStrings.Get("SettingsBackup.Reading"));
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            read = await SettingsStore.ReadBackupAsync(path, timeout.Token);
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
        if (read is not { Status: SettingsBackupReadStatus.Read, Settings: { } restored })
        {
            ShowStorageStatus(read.Message);
            return;
        }
        ShowStorageStatus(read.Message);
        if (!backupDialogs.ConfirmRestore(RestoreSummary(path, restored)))
        {
            if (!stopping && !IsDisposed) ShowStorageStatus(StudioStrings.Get("SettingsBackup.RestoreCancelled"));
            return;
        }
        if (stopping || IsDisposed || !store.CanReset) return;
        await ReplaceStoredPreferencesAsync(token => store.RestoreBackupAsync(restored, token));
    }

    private static string RestoreSummary(string path, StudioSettings restored) =>
        StudioStrings.Format("SettingsBackup.RestoreConfirm", Path.GetFileName(path), Environment.NewLine,
            SelectionText(restored.Playback), SelectionText(restored.Capture), restored.Endpoints.Length,
            restored.Soundboard.Pads.Count(pad => pad.FilePath is not null));

    private PreferencesBackupDialogs DefaultBackupDialogs() => new(ChooseExportFile, ChooseRestoreFile, message =>
        MessageBox.Show(this, message, StudioStrings.Get("SettingsBackup.RestoreTitle"), MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);

    private string? ChooseExportFile()
    {
        using var dialog = new SaveFileDialog
        {
            Title = StudioStrings.Get("SettingsBackup.ExportDialogTitle"),
            Filter = StudioStrings.Get("SettingsBackup.FileFilter"),
            DefaultExt = "json", AddExtension = true, OverwritePrompt = true, RestoreDirectory = true,
            FileName = StudioStrings.Get("SettingsBackup.DefaultFileName") + "-"
                + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".json"
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private string? ChooseRestoreFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = StudioStrings.Get("SettingsBackup.RestoreDialogTitle"),
            Filter = StudioStrings.Get("SettingsBackup.FileFilter"),
            CheckFileExists = true, Multiselect = false, RestoreDirectory = true
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }
}
