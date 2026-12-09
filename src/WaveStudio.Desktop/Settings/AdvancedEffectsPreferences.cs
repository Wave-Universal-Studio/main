using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

internal sealed class AdvancedEffectsPreferences
{
    private readonly PreviewEffectsSettings settings;
    private readonly StereoImagePreferences stereoImage;
    public bool EqualizerEnabled => settings.Equalizer.Enabled;
    public double PreampDb => settings.Equalizer.PreampDb;
    public IReadOnlyList<ParametricFilterSettings> Filters => settings.Equalizer.Filters;
    public CompressorSettings Compressor => settings.Compressor;
    public LimiterSettings Limiter => settings.Limiter;

    // Imagem estéreo (F10-I8): campo opcional do esquema 8 e do perfil portátil 1. Só é gravado quando
    // algum ajuste difere do padrão; assim, com a imagem no padrão, o arquivo continua idêntico ao de antes
    // e legível pelas versões anteriores. Quando presente, todos os campos são obrigatórios (ver
    // SettingsJson.ValidateAdvancedEffectsShape) e as faixas são revalidadas pelo construtor DSP.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StereoImagePreferences? StereoImage => stereoImage.IsDefault ? null : stereoImage;

    // Mesma imagem para o código, nunca nula (padrão: tudo desligado).
    internal StereoImagePreferences Image => stereoImage;

    internal bool HasEffects => (EqualizerEnabled && (PreampDb != 0 || Filters.Any(filter => filter.IsActive))) ||
        (Compressor.Enabled && Compressor.Ratio > 1) || Limiter.Enabled || stereoImage.IsActive;

    internal AdvancedEffectsPreferences() : this(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off) { }

    [JsonConstructor]
    public AdvancedEffectsPreferences(bool equalizerEnabled, double preampDb, IReadOnlyList<ParametricFilterSettings> filters,
        CompressorSettings compressor, LimiterSettings limiter, StereoImagePreferences? stereoImage = null)
        : this(new(equalizerEnabled, filters, preampDb), compressor, limiter, stereoImage) { }

    internal AdvancedEffectsPreferences(ParametricEqualizerSettings equalizer, CompressorSettings compressor, LimiterSettings limiter,
        StereoImagePreferences? stereoImage = null)
    {
        ArgumentNullException.ThrowIfNull(equalizer);
        ArgumentNullException.ThrowIfNull(compressor);
        ArgumentNullException.ThrowIfNull(limiter);
        this.stereoImage = stereoImage ?? new();
        // A cadeia DSP só recebe a imagem quando ela está ativa: inativa, a cadeia é a mesma de antes da F10-I8.
        settings = new(equalizer, compressor, limiter, this.stereoImage.IsActive ? this.stereoImage.ToDsp() : null);
    }

    internal PreviewEffectsSettings ToDsp() => settings;

    internal bool SameAs(AdvancedEffectsPreferences other) =>
        EqualizerEnabled == other.EqualizerEnabled && PreampDb == other.PreampDb && Filters.SequenceEqual(other.Filters) &&
        Compressor.Enabled == other.Compressor.Enabled && Compressor.ThresholdDb == other.Compressor.ThresholdDb &&
        Compressor.Ratio == other.Compressor.Ratio && Compressor.AttackMs == other.Compressor.AttackMs &&
        Compressor.ReleaseMs == other.Compressor.ReleaseMs && Limiter.Enabled == other.Limiter.Enabled &&
        Limiter.CeilingDb == other.Limiter.CeilingDb && Limiter.ReleaseMs == other.Limiter.ReleaseMs &&
        stereoImage.SameAs(other.stereoImage);
}

// Preferências da imagem estéreo de reprodução (F10-I8): troca L/R, crossfeed (nível, corte e atraso) e
// mono, sobre StereoImageSettings (F10-I2/F10-I6). Tudo desligado por padrão. Os ajustes de crossfeed são
// lembrados mesmo com o nível zero, para o usuário não perdê-los ao desligar e religar.
internal sealed class StereoImagePreferences
{
    private readonly StereoImageSettings settings;
    public bool SwapChannels => settings.SwapChannels;
    public double CrossfeedLevel => settings.CrossfeedLevel;
    public double CrossfeedCutoffHz => settings.CrossfeedCutoffHz;
    public bool Mono => settings.Mono;
    public double CrossfeedDelayMicroseconds => settings.CrossfeedDelayMicroseconds;
    internal bool IsActive => settings.IsActive;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly StereoImagePreferences Default = new(StereoImageSettings.Off);

    internal StereoImagePreferences() : this(StereoImageSettings.Off) { }

    [JsonConstructor]
    public StereoImagePreferences(bool swapChannels, double crossfeedLevel, double crossfeedCutoffHz, bool mono,
        double crossfeedDelayMicroseconds)
        : this(new StereoImageSettings(swapChannels, crossfeedLevel, crossfeedCutoffHz, mono, crossfeedDelayMicroseconds)) { }

    internal StereoImagePreferences(StereoImageSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal StereoImageSettings ToDsp() => settings;

    internal bool SameAs(StereoImagePreferences other) =>
        SwapChannels == other.SwapChannels && CrossfeedLevel == other.CrossfeedLevel &&
        CrossfeedCutoffHz == other.CrossfeedCutoffHz && Mono == other.Mono &&
        CrossfeedDelayMicroseconds == other.CrossfeedDelayMicroseconds;
}
