using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

// Perfil portátil (CFG-I3, item 8): só os ajustes de som que fazem sentido em outro computador — equalizador
// gráfico com os perfis nomeados, equalizador da prévia, efeitos avançados e cadeia de voz. Ao contrário do
// backup completo, não leva idioma, posição da janela, seleções de reprodução e captura, níveis salvos de
// dispositivos nem o banco do soundboard: nenhum identificador de dispositivo nem caminho de arquivo deste
// computador entra no arquivo. As identificações dos perfis de equalizador são GUIDs aleatórios criados pelo
// próprio Wave Studio, não dados da máquina.
internal sealed record PortableProfile
{
    public const string FormatName = "waveStudioPortableProfile";
    public const int CurrentFormatVersion = 1;
    [JsonRequired] public string Format { get; init; } = FormatName;
    [JsonRequired] public int FormatVersion { get; init; } = CurrentFormatVersion;
    [JsonRequired] public EqualizerPreferences Equalizer { get; init; } = new();
    [JsonRequired] public EqualizerPreviewPreferences EqualizerPreview { get; init; } = new();
    [JsonRequired] public AdvancedEffectsPreferences AdvancedEffects { get; init; } = new();
    [JsonRequired] public MicrophoneVoiceChainPreferences MicrophoneVoiceChain { get; init; } = new();

    /// <summary>Copia das preferências só as partes portáteis. Os objetos copiados são imutáveis.</summary>
    public static PortableProfile From(StudioSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new()
        {
            Equalizer = settings.Equalizer,
            EqualizerPreview = settings.EqualizerPreview,
            AdvancedEffects = settings.AdvancedEffects,
            MicrophoneVoiceChain = settings.MicrophoneVoiceChain
        };
    }

    /// <summary>
    /// Devolve as preferências informadas com as partes portáteis substituídas pelas deste perfil. Idioma,
    /// janela, seleções, níveis salvos e soundboard continuam exatamente como estavam.
    /// </summary>
    public StudioSettings ApplyTo(StudioSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with
        {
            Equalizer = Equalizer,
            EqualizerPreview = EqualizerPreview,
            AdvancedEffects = AdvancedEffects,
            MicrophoneVoiceChain = MicrophoneVoiceChain
        };
    }
}

internal static partial class SettingsJson
{
    public static byte[] EncodePortable(PortableProfile profile)
    {
        ValidatePortable(profile);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(profile, Options);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException(StudioStrings.Get("StudioSettings.ConfiguracaoExcedeOTamanhoPermitido"));
        return bytes;
    }

    /// <summary>
    /// Lê um perfil portátil com as mesmas proteções das preferências: limite de 1 MiB, profundidade máxima,
    /// propriedades duplicadas ou desconhecidas recusadas e todos os campos dos efeitos obrigatórios. Um arquivo
    /// que não se identifica como perfil portátil (inclusive um backup completo) é inválido; uma versão de
    /// formato diferente da atual é incompatível.
    /// </summary>
    public static PortableProfile DecodePortable(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException(StudioStrings.Get("StudioSettings.ConfiguracaoExcedeOTamanhoPermitido"));
        ReadOnlyMemory<byte> payload = bytes;
        if (payload.Span.StartsWith(Encoding.UTF8.Preamble)) payload = payload[Encoding.UTF8.Preamble.Length..];
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 16 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException(StudioStrings.Get("PortableProfile.InvalidFormat"));
        // Duplicadas primeiro: com nomes repetidos não há como saber qual formato ou versão vale.
        CheckDuplicateProperties(root);
        if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String ||
            format.GetString() != PortableProfile.FormatName ||
            !root.TryGetProperty("formatVersion", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out int number))
            throw new InvalidDataException(StudioStrings.Get("PortableProfile.InvalidFormat"));
        if (number != PortableProfile.CurrentFormatVersion)
            throw new NotSupportedException(StudioStrings.Get("PortableProfile.UnsupportedVersion"));
        // A imagem estéreo (F10-I8), a largura estéreo e os graves mono (F10-I10), o delay e o reverb (EFX-I15),
        // o virtual bass e a normalização de loudness (EFX-I17) e o limitador com antecipação (EFX-I19) são
        // opcionais no formato 1: perfis exportados antes deles continuam válidos.
        ValidateAdvancedEffectsShape(root, allowOptionalFields: true);
        var profile = JsonSerializer.Deserialize<PortableProfile>(payload.Span, Options)
            ?? throw new InvalidDataException(StudioStrings.Get("StudioSettings.ConfiguracaoVazia"));
        ValidatePortable(profile);
        return profile;
    }

    private static void ValidatePortable(PortableProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Format != PortableProfile.FormatName || profile.FormatVersion != PortableProfile.CurrentFormatVersion)
            throw new InvalidDataException(StudioStrings.Get("PortableProfile.InvalidFormat"));
        if (profile.Equalizer is null) throw new InvalidDataException(StudioStrings.Get("StudioSettings.AjustesDoEqualizadorAusentes"));
        if (profile.Equalizer.Mode != GraphicEqualizerMode.Basic || profile.EqualizerPreview is null)
            throw new InvalidDataException(StudioStrings.Get("EqualizerPreferences.IncompatibleMode"));
        if (profile.AdvancedEffects is null) throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        if (profile.MicrophoneVoiceChain is null)
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidMicrophoneVoiceChain"));
    }
}
