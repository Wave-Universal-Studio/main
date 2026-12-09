namespace WaveStudio.Desktop.Settings;

// Resultado da leitura de um backup escolhido pelo usuário (CFG-I1). Só Read traz preferências; em qualquer
// outro estado nada foi alterado e o arquivo lido continua intacto.
internal enum SettingsBackupReadStatus { Read, Missing, TooLarge, Unreadable, Invalid, Unsupported }

internal sealed record SettingsBackupReadResult(SettingsBackupReadStatus Status, StudioSettings? Settings)
{
    public string Message => Status switch
    {
        SettingsBackupReadStatus.Read => StudioStrings.Get("SettingsBackup.Read"),
        SettingsBackupReadStatus.Missing => StudioStrings.Get("SettingsBackup.Missing"),
        SettingsBackupReadStatus.TooLarge => StudioStrings.Get("SettingsBackup.TooLarge"),
        SettingsBackupReadStatus.Unreadable => StudioStrings.Get("SettingsBackup.Unreadable"),
        SettingsBackupReadStatus.Invalid => StudioStrings.Get("SettingsBackup.Invalid"),
        SettingsBackupReadStatus.Unsupported => StudioStrings.Get("SettingsBackup.Unsupported"),
        _ => throw new InvalidOperationException()
    };
}

// Backup e restauração explícitos das preferências (CFG-I1, item 8). O backup usa exatamente o formato
// versionado do settings.json (mesma validação, limite de 1 MiB e migração de esquemas anteriores), então
// também é possível restaurar uma cópia antiga ou o backup automático (.bak). Nenhuma operação daqui abre
// dispositivo, reproduz ou captura áudio, altera níveis do Windows ou lê os arquivos de som do soundboard:
// o backup guarda só caminhos e identificadores, como as próprias preferências.
internal sealed partial class SettingsStore
{
    public string LockPath => FilePath + ".lock";

    /// <summary>
    /// Grava as preferências informadas, validadas, em um arquivo escolhido pelo usuário. Grava primeiro um
    /// temporário exclusivo na mesma pasta e só então o move sobre o destino; uma falha deixa o destino como
    /// estava. Não cria pastas e recusa o arquivo de preferências em uso e os arquivos de apoio dele.
    /// </summary>
    public async Task<SettingsSaveResult> ExportBackupAsync(StudioSettings settings, string path, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(path);
        byte[] encoded;
        try { encoded = SettingsJson.Encode(settings); }
        catch (Exception error) when (SettingsJson.IsValidationError(error))
        {
            return new(false, StudioStrings.Get("SettingsStore.PreferenciasInvalidasAConfiguracaoValida") + error.Message);
        }
        if (!TryResolveBackupPath(path, out string target)) return new(false, StudioStrings.Get("SettingsBackup.InvalidPath"));
        if (IsStoreFile(target)) return new(false, StudioStrings.Get("SettingsBackup.ProtectedPath"));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(() => WriteBackup(encoded, target, "SettingsBackup.Exported", "SettingsBackup.ExportFailed", token), token).ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Lê e valida um backup sem alterar nada: nem o arquivo lido, nem as preferências em uso. Arquivo ausente,
    /// maior que 1 MiB, ilegível, inválido ou de versão incompatível é recusado por inteiro.
    /// </summary>
    public static Task<SettingsBackupReadResult> ReadBackupAsync(string path, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Task.Run(() => ReadBackup(path, token), token);
    }

    /// <summary>
    /// Substitui as preferências salvas pelas de um backup já lido e validado. Segue as mesmas proteções da
    /// gravação (trava, conflito com outra instância, gravação atômica); se o arquivo atual era válido, ele vira
    /// o backup automático (.bak), e se era inválido fica arquivado, como na redefinição explícita.
    /// </summary>
    public Task<SettingsSaveResult> RestoreBackupAsync(StudioSettings settings, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return WriteAsync(settings, recovery: true, useBackup: false, token);
    }

    internal static SettingsBackupReadResult ReadBackup(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryResolveBackupPath(path, out string source)) return new(SettingsBackupReadStatus.Unreadable, null);
        try
        {
            byte[]? bytes = ReadOptional(source);
            token.ThrowIfCancellationRequested();
            return bytes is null
                ? new(SettingsBackupReadStatus.Missing, null)
                : new(SettingsBackupReadStatus.Read, SettingsJson.Decode(bytes));
        }
        catch (SettingsFileTooLargeException) { return new(SettingsBackupReadStatus.TooLarge, null); }
        catch (NotSupportedException) { return new(SettingsBackupReadStatus.Unsupported, null); }
        catch (Exception error) when (IsInvalid(error)) { return new(SettingsBackupReadStatus.Invalid, null); }
        catch (Exception error) when (IsStorageError(error)) { return new(SettingsBackupReadStatus.Unreadable, null); }
    }

    // Usada pelo backup completo e pelo perfil portátil; só as mensagens de sucesso e de falha mudam.
    private SettingsSaveResult WriteBackup(byte[] encoded, string target, string exportedKey, string failedKey, CancellationToken token)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(target)!,
            Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            token.ThrowIfCancellationRequested();
            writer.WriteNew(temporary, encoded, token);
            token.ThrowIfCancellationRequested();
            // Move com substituição (e não File.Replace) para funcionar também em pendrives FAT/exFAT.
            File.Move(temporary, target, overwrite: true);
            return new(true, StudioStrings.Get(exportedKey));
        }
        catch (Exception error) when (IsStorageError(error))
        {
            return new(false, StudioStrings.Get(failedKey) + error.GetType().Name);
        }
        finally
        {
            // O temporário tem nome exclusivo desta operação; depois de movido, a exclusão não encontra nada.
            try { File.Delete(temporary); }
            catch (Exception error) when (IsStorageError(error)) { /* O órfão pode ser removido pelo usuário. */ }
        }
    }

    private static bool TryResolveBackupPath(string path, out string resolved)
    {
        resolved = "";
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string full = Path.GetFullPath(path);
            if (string.IsNullOrEmpty(Path.GetFileName(full)) || Path.GetDirectoryName(full) is null) return false;
            resolved = full;
            return true;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException
            or System.Security.SecurityException)
        {
            return false;
        }
    }

    // O arquivo em uso e tudo o que o armazenamento cria ao lado dele (.bak, .lock, temporários e arquivos
    // inválidos preservados) começam com o nome do arquivo seguido de ponto. A comparação ignora maiúsculas,
    // como o sistema de arquivos do Windows.
    private bool IsStoreFile(string target)
    {
        if (string.Equals(target, FilePath, StringComparison.OrdinalIgnoreCase)) return true;
        return string.Equals(Path.GetDirectoryName(target), Path.GetDirectoryName(FilePath), StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(target).StartsWith(Path.GetFileName(FilePath) + ".", StringComparison.OrdinalIgnoreCase);
    }
}
