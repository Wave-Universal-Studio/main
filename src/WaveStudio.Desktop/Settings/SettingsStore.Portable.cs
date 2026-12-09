namespace WaveStudio.Desktop.Settings;

// Resultado da leitura de um perfil portátil escolhido pelo usuário (CFG-I3). Só Read traz o perfil; em
// qualquer outro estado nada foi alterado e o arquivo lido continua intacto.
internal sealed record PortableProfileReadResult(SettingsBackupReadStatus Status, PortableProfile? Profile)
{
    public string Message => Status switch
    {
        SettingsBackupReadStatus.Read => StudioStrings.Get("PortableProfile.Read"),
        SettingsBackupReadStatus.Missing => StudioStrings.Get("PortableProfile.Missing"),
        SettingsBackupReadStatus.TooLarge => StudioStrings.Get("PortableProfile.TooLarge"),
        SettingsBackupReadStatus.Unreadable => StudioStrings.Get("PortableProfile.Unreadable"),
        SettingsBackupReadStatus.Invalid => StudioStrings.Get("PortableProfile.Invalid"),
        SettingsBackupReadStatus.Unsupported => StudioStrings.Get("PortableProfile.Unsupported"),
        _ => throw new InvalidOperationException()
    };
}

// Exportação e importação do perfil portátil (CFG-I3, item 8), sem UI. Usa as mesmas proteções do backup
// completo (CFG-I1): destino escolhido pelo usuário gravado por temporário exclusivo e movido, arquivos do
// armazenamento recusados, leitura fail-closed sem alterar nada e importação pela gravação protegida, com o
// arquivo anterior guardado como backup automático (.bak). Nada daqui abre dispositivo, reproduz, captura,
// altera níveis do Windows ou lê arquivos de som.
internal sealed partial class SettingsStore
{
    /// <summary>
    /// Grava em um arquivo escolhido pelo usuário só as partes portáteis das preferências informadas
    /// (equalizadores, efeitos avançados e cadeia de voz), sem idioma, janela, dispositivos nem soundboard.
    /// </summary>
    public async Task<SettingsSaveResult> ExportPortableProfileAsync(StudioSettings settings, string path, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(path);
        byte[] encoded;
        try { encoded = SettingsJson.EncodePortable(PortableProfile.From(settings)); }
        catch (Exception error) when (SettingsJson.IsValidationError(error))
        {
            return new(false, StudioStrings.Get("SettingsStore.PreferenciasInvalidasAConfiguracaoValida") + error.Message);
        }
        if (!TryResolveBackupPath(path, out string target)) return new(false, StudioStrings.Get("SettingsBackup.InvalidPath"));
        if (IsStoreFile(target)) return new(false, StudioStrings.Get("SettingsBackup.ProtectedPath"));
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => WriteBackup(encoded, target, "PortableProfile.Exported", "PortableProfile.ExportFailed", token),
                token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Lê e valida um perfil portátil sem alterar nada. Arquivo ausente, maior que 1 MiB, ilegível, inválido
    /// (inclusive um backup completo, que não é um perfil portátil) ou de versão incompatível é recusado por inteiro.
    /// </summary>
    public static Task<PortableProfileReadResult> ReadPortableProfileAsync(string path, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Task.Run(() => ReadPortableProfile(path, token), token);
    }

    /// <summary>
    /// Grava as preferências atuais com as partes portáteis substituídas pelas do perfil já lido. Idioma, janela,
    /// seleções, níveis salvos e soundboard ficam como estão em <paramref name="current"/>. Segue as mesmas
    /// proteções da restauração do backup: trava, conflito com outra instância, gravação atômica e .bak do anterior.
    /// </summary>
    public Task<SettingsSaveResult> ImportPortableProfileAsync(StudioSettings current, PortableProfile profile, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(profile);
        return WriteAsync(profile.ApplyTo(current), recovery: true, useBackup: false, token);
    }

    internal static PortableProfileReadResult ReadPortableProfile(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!TryResolveBackupPath(path, out string source)) return new(SettingsBackupReadStatus.Unreadable, null);
        try
        {
            byte[]? bytes = ReadOptional(source);
            token.ThrowIfCancellationRequested();
            return bytes is null
                ? new(SettingsBackupReadStatus.Missing, null)
                : new(SettingsBackupReadStatus.Read, SettingsJson.DecodePortable(bytes));
        }
        catch (SettingsFileTooLargeException) { return new(SettingsBackupReadStatus.TooLarge, null); }
        catch (NotSupportedException) { return new(SettingsBackupReadStatus.Unsupported, null); }
        catch (Exception error) when (IsInvalid(error)) { return new(SettingsBackupReadStatus.Invalid, null); }
        catch (Exception error) when (IsStorageError(error)) { return new(SettingsBackupReadStatus.Unreadable, null); }
    }
}
