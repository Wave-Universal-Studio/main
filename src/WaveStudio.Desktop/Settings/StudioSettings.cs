using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Soundboard;

namespace WaveStudio.Desktop.Settings;

internal sealed record SelectionPreference(bool FollowDefault = true, string? EndpointId = null);
internal sealed record EndpointPreference([property: JsonRequired] string EndpointId, [property: JsonRequired] EndpointDirection Direction,
    double? VolumePercent = null, bool? Muted = null, double? Balance = null)
{
    [JsonIgnore]
    public EndpointRestoreValues Values => new(VolumePercent, Muted, Balance);

    public static EndpointPreference FromSnapshot(string endpointId, EndpointDirection direction, EndpointVolumeState state)
    {
        DeviceSelection.ValidatePreference(direction, endpointId);
        var preference = new EndpointPreference(endpointId, direction,
            state.VolumeError is null ? state.VolumePercent : null,
            state.MuteError is null ? state.Muted : null,
            state.BalanceError is null && state.Stereo is { BaseLevel: > 0 } stereo ? stereo.Balance : null);
        preference.Values.Validate();
        if (!preference.Values.HasValues)
            throw new InvalidOperationException(StudioStrings.Get("StudioSettings.OsControlesEstaoIndisponiveisAtualize"));
        return preference;
    }
}

internal sealed record StudioSettings
{
    public const int CurrentVersion = 8;
    public int SchemaVersion { get; init; } = CurrentVersion;
    [JsonRequired] public string Language { get; init; } = StudioLanguage.PortugueseBrazil;
    public SelectionPreference Playback { get; init; } = new();
    public SelectionPreference Capture { get; init; } = new();
    public WindowPlacement? Window { get; init; }
    public EndpointPreference[] Endpoints { get; init; } = [];
    [JsonRequired] public EqualizerPreferences Equalizer { get; init; } = new();
    [JsonRequired] public EqualizerPreviewPreferences EqualizerPreview { get; init; } = new();
    [JsonRequired] public AdvancedEffectsPreferences AdvancedEffects { get; init; } = new();
    // Esquema 6: cadeia de voz F7 do teste de microfone, em bypass e com todas as etapas desligadas por padrão.
    // Esquema 7: a mesma cadeia passa a gravar a redução de ruído (desligada por padrão), nunca o perfil.
    [JsonRequired] public MicrophoneVoiceChainPreferences MicrophoneVoiceChain { get; init; } = new();
    // Esquema 8: banco de pads do soundboard (só configuração e caminho do arquivo, nunca o PCM), vazio por padrão.
    [JsonRequired] public SoundboardPreferences Soundboard { get; init; } = new();
    // Aba Surround (F10-I12): campo opcional do esquema 8, ausente quando tudo está no padrão.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SurroundPreferences? Surround { get; init; }

    public StudioSettings WithEndpoint(EndpointPreference preference) => this with
    {
        Endpoints = Endpoints.Where(item => item.EndpointId != preference.EndpointId || item.Direction != preference.Direction)
            .Append(preference).ToArray()
    };
}

internal static partial class SettingsJson
{
    public const int MaximumBytes = 1024 * 1024;
    public static bool IsValidationError(Exception error) => error is JsonException or InvalidDataException or ArgumentException or NotSupportedException;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        Converters =
        {
            new JsonStringEnumConverter<EndpointDirection>(allowIntegerValues: false),
            new JsonStringEnumConverter<GraphicEqualizerMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<ParametricFilterType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<SoundboardPlaybackMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<VoiceEffectPreset>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };
    private static readonly JsonSerializerOptions LegacyWindowOptions = new(Options) { RespectRequiredConstructorParameters = false };

    public static StudioSettings Decode(byte[] bytes)
    {
        if (bytes.Length > MaximumBytes) throw new InvalidDataException(StudioStrings.Get("StudioSettings.ConfiguracaoExcedeOTamanhoPermitido"));
        ReadOnlyMemory<byte> payload = bytes;
        if (payload.Span.StartsWith(Encoding.UTF8.Preamble)) payload = payload[Encoding.UTF8.Preamble.Length..];
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 16 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.AConfiguracaoPrecisaInformarSchemaVersion"));
        if (number is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or StudioSettings.CurrentVersion)) throw new NotSupportedException(StudioStrings.Get("StudioSettings.VersaoDeConfiguracaoIncompativelArquivo"));
        CheckDuplicateProperties(root);
        // Desde a v5 os efeitos avançados são gravados completos; a v5 continua validada antes de migrar.
        // A imagem estéreo (F10-I8), a largura estéreo e os graves mono (F10-I10), o delay e o reverb
        // (EFX-I15), o virtual bass e a normalização de loudness (EFX-I17) e o limitador com antecipação
        // (EFX-I19) são campos opcionais só da versão atual: as anteriores nunca os gravaram.
        if (number >= 5) ValidateAdvancedEffectsShape(root, allowOptionalFields: number == StudioSettings.CurrentVersion);
        if (number < StudioSettings.CurrentVersion)
        {
            if (number < 3 && root.TryGetProperty("language", out _))
                throw new InvalidDataException(StudioStrings.Get("Language.InvalidPreference"));
            if (number == 1 && root.TryGetProperty("equalizer", out _)) throw new InvalidDataException(StudioStrings.Get("StudioSettings.CamposDeEQExigemA"));
            if (number < 4 && root.TryGetProperty("equalizerPreview", out _))
                throw new InvalidDataException(StudioStrings.Get("EqualizerPreferences.IncompatibleMode"));
            if (number < 5 && root.TryGetProperty("advancedEffects", out _))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
            if (number < 6 && root.TryGetProperty("microphoneVoiceChain", out _))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidMicrophoneVoiceChain"));
            // A v6 não grava a redução de ruído; um arquivo v6 que já a traga não é aceito.
            if (number == 6 && root.TryGetProperty("microphoneVoiceChain", out var voiceChain) &&
                voiceChain.ValueKind == JsonValueKind.Object && voiceChain.TryGetProperty("noiseSuppression", out _))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidMicrophoneVoiceChain"));
            // O efeito, o tom e as modulações de voz são campos opcionais só da versão atual: as anteriores nunca os gravaram.
            if (root.TryGetProperty("microphoneVoiceChain", out var olderChain) &&
                olderChain.ValueKind == JsonValueKind.Object &&
                (olderChain.TryGetProperty("effectPreset", out _) || olderChain.TryGetProperty("pitchSemitones", out _) ||
                 olderChain.TryGetProperty("chorusMix", out _) || olderChain.TryGetProperty("flangerMix", out _) ||
                 olderChain.TryGetProperty("phaserMix", out _)))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidMicrophoneVoiceChain"));
            // O banco de pads só existe desde a v8; um arquivo anterior que já o traga não é aceito.
            if (root.TryGetProperty("soundboard", out _))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidSoundboard"));
            // Os ajustes do surround são um campo opcional só da versão atual: as anteriores nunca os gravaram.
            if (root.TryGetProperty("surround", out _))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidSurround"));
            // Migra em memória. SettingsStore conserva o arquivo original até a primeira gravação válida.
            using var migrated = new MemoryStream();
            using (var writer = new Utf8JsonWriter(migrated))
            {
                writer.WriteStartObject();
                foreach (var property in root.EnumerateObject())
                {
                    if (property.Name == "schemaVersion") writer.WriteNumber("schemaVersion", StudioSettings.CurrentVersion);
                    else if (number == 1 && property.Name == "window" && property.Value.ValueKind == JsonValueKind.Object)
                    {
                        // Na v1, a omissão de X/Y significava zero. Preenche explicitamente esses valores padrão do formato anterior.
                        writer.WritePropertyName("window");
                        JsonSerializer.Serialize(writer, property.Value.Deserialize<WindowPlacement>(LegacyWindowOptions), Options);
                    }
                    else if (number == 6 && property.Name == "microphoneVoiceChain" &&
                             property.Value.ValueKind == JsonValueKind.Object)
                    {
                        // Copia a cadeia v6 como está e acrescenta a redução de ruído desligada.
                        // Os demais campos continuam obrigatórios e são validados na desserialização.
                        writer.WritePropertyName("microphoneVoiceChain");
                        writer.WriteStartObject();
                        foreach (var field in property.Value.EnumerateObject()) field.WriteTo(writer);
                        writer.WritePropertyName("noiseSuppression");
                        JsonSerializer.Serialize(writer, new MicrophoneNoiseSuppressionPreferences(), Options);
                        writer.WriteEndObject();
                    }
                    else property.WriteTo(writer);
                }
                if (number == 1)
                {
                    writer.WritePropertyName("equalizer");
                    JsonSerializer.Serialize(writer, new EqualizerPreferences(), Options);
                }
                if (number < 3) writer.WriteString("language", StudioLanguage.PortugueseBrazil);
                if (number < 4)
                {
                    writer.WritePropertyName("equalizerPreview");
                    JsonSerializer.Serialize(writer, new EqualizerPreviewPreferences(), Options);
                }
                if (number < 5)
                {
                    writer.WritePropertyName("advancedEffects");
                    JsonSerializer.Serialize(writer, new AdvancedEffectsPreferences(), Options);
                }
                if (number < 6)
                {
                    // A cadeia de voz entra desligada e em bypass; nada é reproduzido nem processado na migração.
                    writer.WritePropertyName("microphoneVoiceChain");
                    JsonSerializer.Serialize(writer, new MicrophoneVoiceChainPreferences(), Options);
                }
                // Todo arquivo anterior à v8 recebe o banco de pads vazio: nenhum arquivo de som é aberto
                // nem carregado na migração.
                writer.WritePropertyName("soundboard");
                JsonSerializer.Serialize(writer, new SoundboardPreferences(), Options);
                writer.WriteEndObject();
            }
            payload = migrated.ToArray();
        }

        var settings = JsonSerializer.Deserialize<StudioSettings>(payload.Span, Options)
            ?? throw new InvalidDataException(StudioStrings.Get("StudioSettings.ConfiguracaoVazia"));
        Validate(settings);
        return settings;
    }

    public static byte[] Encode(StudioSettings settings)
    {
        Validate(settings);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(settings, Options);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException(StudioStrings.Get("StudioSettings.ConfiguracaoExcedeOTamanhoPermitido"));
        return bytes;
    }

    public static void Validate(StudioSettings settings)
    {
        if (settings.SchemaVersion != StudioSettings.CurrentVersion) throw new InvalidDataException(StudioStrings.Get("StudioSettings.VersaoInvalidaParaGravacao"));
        if (settings.Equalizer is null) throw new InvalidDataException(StudioStrings.Get("StudioSettings.AjustesDoEqualizadorAusentes"));
        if (settings.Equalizer.Mode != GraphicEqualizerMode.Basic || settings.EqualizerPreview is null)
            throw new InvalidDataException(StudioStrings.Get("EqualizerPreferences.IncompatibleMode"));
        if (settings.AdvancedEffects is null) throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        if (settings.MicrophoneVoiceChain is null)
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidMicrophoneVoiceChain"));
        if (settings.Soundboard is null) throw SoundboardPadPreferences.Invalid();
        if (!StudioLanguage.IsValidPreference(settings.Language))
            throw new InvalidDataException(StudioStrings.Get("Language.InvalidPreference"));
        ValidateSelection(settings.Playback);
        ValidateSelection(settings.Capture);
        if (settings.Endpoints is null || settings.Endpoints.Length > 1000)
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.ListaDePreferenciasInvalida"));
        var keys = new HashSet<(EndpointDirection, string)>();
        foreach (var endpoint in settings.Endpoints)
        {
            if (endpoint is null) throw new InvalidDataException(StudioStrings.Get("StudioSettings.PreferenciaDeEndpointInvalida"));
            DeviceSelection.ValidatePreference(endpoint.Direction, endpoint.EndpointId);
            if (!keys.Add((endpoint.Direction, endpoint.EndpointId)))
                throw new InvalidDataException(StudioStrings.Get("StudioSettings.PreferenciasDuplicadasParaOMesmo"));
            endpoint.Values.Validate();
        }
        settings.Surround?.Validate();
        settings.Window?.Validate();
    }

    private static void ValidateAdvancedEffectsShape(JsonElement root, bool allowOptionalFields)
    {
        // A v5 grava todos os campos. Campos omitidos não devem assumir os defaults dos construtores DSP.
        if (!root.TryGetProperty("advancedEffects", out var effects) || effects.ValueKind != JsonValueKind.Object ||
            !effects.TryGetProperty("filters", out var filters) || filters.ValueKind != JsonValueKind.Array ||
            filters.GetArrayLength() > ParametricEqualizerSettings.MaxFilters ||
            filters.EnumerateArray().Any(filter => !HasFields(filter, "type", "frequencyHz", "gainDb", "q", "enabled")) ||
            !effects.TryGetProperty("compressor", out var compressor) ||
            !HasFields(compressor, "enabled", "thresholdDb", "ratio", "attackMs", "releaseMs") ||
            !effects.TryGetProperty("limiter", out var limiter) || !HasFields(limiter, "enabled", "ceilingDb", "releaseMs"))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        // A imagem estéreo pode faltar (equivale a tudo desligado), mas, quando presente, precisa ser um objeto
        // com todos os campos: um campo omitido não assume silenciosamente o padrão do construtor DSP.
        if (effects.TryGetProperty("stereoImage", out var stereoImage) && (!allowOptionalFields ||
                !HasFields(stereoImage, "swapChannels", "crossfeedLevel", "crossfeedCutoffHz", "mono", "crossfeedDelayMicroseconds")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        // Mesma regra para a largura estéreo e os graves mono (F10-I10).
        if (effects.TryGetProperty("stereoWidth", out var stereoWidth) && (!allowOptionalFields ||
                !HasFields(stereoWidth, "width", "invertLeftPolarity", "invertRightPolarity", "normalize")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        if (effects.TryGetProperty("stereoBassMono", out var stereoBassMono) && (!allowOptionalFields ||
                !HasFields(stereoBassMono, "enabled", "crossoverHz")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        // E para o delay e o reverb (EFX-I15): o damping é gravado como liga/desliga mais o corte, sem nulo.
        if (effects.TryGetProperty("delay", out var delay) && (!allowOptionalFields ||
                !HasFields(delay, "enabled", "delayMs", "feedback", "mix", "dampingEnabled", "dampingHz", "pingPong")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        if (effects.TryGetProperty("reverb", out var reverb) && (!allowOptionalFields ||
                !HasFields(reverb, "enabled", "preDelayMs", "roomSize", "decaySeconds", "dampingEnabled", "dampingHz",
                    "tailBalance", "mix")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        // E para o virtual bass e a normalização de loudness (EFX-I17).
        if (effects.TryGetProperty("virtualBass", out var virtualBass) && (!allowOptionalFields ||
                !HasFields(virtualBass, "enabled", "cutoffHz", "harmonicsDb", "removeOriginalLows")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        if (effects.TryGetProperty("loudness", out var loudness) && (!allowOptionalFields ||
                !HasFields(loudness, "enabled", "targetLufs", "maxBoostDb", "maxCutDb", "adjustDbPerSecond", "ceilingDb",
                    "releaseMs")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));
        // E para o limitador com antecipação (EFX-I19).
        if (effects.TryGetProperty("lookaheadCeiling", out var lookaheadCeiling) && (!allowOptionalFields ||
                !HasFields(lookaheadCeiling, "enabled", "ceilingDb", "releaseMs", "lookaheadMs", "truePeakDetection")))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidAdvancedEffects"));

        static bool HasFields(JsonElement element, params string[] fields) =>
            element.ValueKind == JsonValueKind.Object && fields.All(field => element.TryGetProperty(field, out _));
    }

    private static void ValidateSelection(SelectionPreference selection)
    {
        if (selection is null || selection.FollowDefault != (selection.EndpointId is null))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.SelecaoDeDispositivoInvalida"));
        if (selection.EndpointId is not null)
            DeviceSelection.ValidatePreference(EndpointDirection.Playback, selection.EndpointId);
    }

    private static void CheckDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException(StudioStrings.Get("StudioSettings.PropriedadesJSONDuplicadas"));
                CheckDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) CheckDuplicateProperties(item);
        }
    }
}
