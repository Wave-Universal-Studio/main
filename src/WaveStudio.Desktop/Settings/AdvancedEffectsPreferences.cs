using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

internal sealed class AdvancedEffectsPreferences
{
    private readonly PreviewEffectsSettings settings;
    private readonly StereoImagePreferences stereoImage;
    private readonly StereoWidthPreferences stereoWidth;
    private readonly StereoBassMonoPreferences stereoBassMono;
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

    // Largura estéreo e graves mono (F10-I10): campos opcionais do esquema 8 e do perfil portátil 1, no
    // mesmo molde da imagem estéreo: omitidos no padrão e, quando presentes, com todos os campos.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StereoWidthPreferences? StereoWidth => stereoWidth.IsDefault ? null : stereoWidth;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StereoBassMonoPreferences? StereoBassMono => stereoBassMono.IsDefault ? null : stereoBassMono;

    // Mesmos ajustes para o código, nunca nulos (padrão: largura 1 sem inversão e graves mono desligados).
    internal StereoWidthPreferences Width => stereoWidth;

    internal StereoBassMonoPreferences BassMono => stereoBassMono;

    internal bool HasEffects => (EqualizerEnabled && (PreampDb != 0 || Filters.Any(filter => filter.IsActive))) ||
        (Compressor.Enabled && Compressor.Ratio > 1) || Limiter.Enabled || stereoImage.IsActive ||
        stereoWidth.IsActive || stereoBassMono.IsActive;

    internal AdvancedEffectsPreferences() : this(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off) { }

    [JsonConstructor]
    public AdvancedEffectsPreferences(bool equalizerEnabled, double preampDb, IReadOnlyList<ParametricFilterSettings> filters,
        CompressorSettings compressor, LimiterSettings limiter, StereoImagePreferences? stereoImage = null,
        StereoWidthPreferences? stereoWidth = null, StereoBassMonoPreferences? stereoBassMono = null)
        : this(new(equalizerEnabled, filters, preampDb), compressor, limiter, stereoImage, stereoWidth, stereoBassMono) { }

    internal AdvancedEffectsPreferences(ParametricEqualizerSettings equalizer, CompressorSettings compressor, LimiterSettings limiter,
        StereoImagePreferences? stereoImage = null, StereoWidthPreferences? stereoWidth = null,
        StereoBassMonoPreferences? stereoBassMono = null)
    {
        ArgumentNullException.ThrowIfNull(equalizer);
        ArgumentNullException.ThrowIfNull(compressor);
        ArgumentNullException.ThrowIfNull(limiter);
        this.stereoImage = stereoImage ?? new();
        this.stereoWidth = stereoWidth ?? new();
        this.stereoBassMono = stereoBassMono ?? new();
        // A cadeia DSP só recebe cada etapa estéreo quando ela está ativa: inativas, a cadeia é a mesma de
        // antes da F10-I8 e da F10-I10.
        settings = new(equalizer, compressor, limiter, this.stereoImage.IsActive ? this.stereoImage.ToDsp() : null,
            this.stereoWidth.IsActive ? this.stereoWidth.ToDsp() : null,
            this.stereoBassMono.IsActive ? this.stereoBassMono.ToDsp() : null);
    }

    internal PreviewEffectsSettings ToDsp() => settings;

    internal bool SameAs(AdvancedEffectsPreferences other) =>
        EqualizerEnabled == other.EqualizerEnabled && PreampDb == other.PreampDb && Filters.SequenceEqual(other.Filters) &&
        Compressor.Enabled == other.Compressor.Enabled && Compressor.ThresholdDb == other.Compressor.ThresholdDb &&
        Compressor.Ratio == other.Compressor.Ratio && Compressor.AttackMs == other.Compressor.AttackMs &&
        Compressor.ReleaseMs == other.Compressor.ReleaseMs && Limiter.Enabled == other.Limiter.Enabled &&
        Limiter.CeilingDb == other.Limiter.CeilingDb && Limiter.ReleaseMs == other.Limiter.ReleaseMs &&
        stereoImage.SameAs(other.stereoImage) && stereoWidth.SameAs(other.stereoWidth) &&
        stereoBassMono.SameAs(other.stereoBassMono);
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

// Preferências da largura estéreo (F10-I10): largura mid/side, inversão de polaridade por canal e
// normalização do pico, sobre StereoWidthSettings (F10-I4). O padrão é neutro (largura 1, nenhuma
// inversão, normalização ligada). A normalização é lembrada mesmo quando não age (largura até 1).
internal sealed class StereoWidthPreferences
{
    private readonly StereoWidthSettings settings;
    public double Width => settings.Width;
    public bool InvertLeftPolarity => settings.InvertLeftPolarity;
    public bool InvertRightPolarity => settings.InvertRightPolarity;
    public bool Normalize => settings.Normalize;
    internal bool IsActive => settings.IsActive;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly StereoWidthPreferences Default = new(StereoWidthSettings.Off);

    internal StereoWidthPreferences() : this(StereoWidthSettings.Off) { }

    [JsonConstructor]
    public StereoWidthPreferences(double width, bool invertLeftPolarity, bool invertRightPolarity, bool normalize)
        : this(new StereoWidthSettings(width, invertLeftPolarity, invertRightPolarity, normalize)) { }

    internal StereoWidthPreferences(StereoWidthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal StereoWidthSettings ToDsp() => settings;

    internal bool SameAs(StereoWidthPreferences other) =>
        Width == other.Width && InvertLeftPolarity == other.InvertLeftPolarity &&
        InvertRightPolarity == other.InvertRightPolarity && Normalize == other.Normalize;
}

// Preferências dos graves mono (F10-I10): liga/desliga e corte do passa-altas do lateral, sobre
// StereoBassMonoSettings (F10-I5). Desligado por padrão; o corte é lembrado mesmo desligado.
internal sealed class StereoBassMonoPreferences
{
    private readonly StereoBassMonoSettings settings;
    public bool Enabled => settings.Enabled;
    public double CrossoverHz => settings.CrossoverHz;
    internal bool IsActive => settings.IsActive;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly StereoBassMonoPreferences Default = new(StereoBassMonoSettings.Off);

    internal StereoBassMonoPreferences() : this(StereoBassMonoSettings.Off) { }

    [JsonConstructor]
    public StereoBassMonoPreferences(bool enabled, double crossoverHz)
        : this(new StereoBassMonoSettings(enabled, crossoverHz)) { }

    internal StereoBassMonoPreferences(StereoBassMonoSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal StereoBassMonoSettings ToDsp() => settings;

    internal bool SameAs(StereoBassMonoPreferences other) => Enabled == other.Enabled && CrossoverHz == other.CrossoverHz;
}
