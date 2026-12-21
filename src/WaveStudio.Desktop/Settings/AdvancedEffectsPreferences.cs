using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

internal sealed class AdvancedEffectsPreferences
{
    private readonly PreviewEffectsSettings settings;
    private readonly StereoImagePreferences stereoImage;
    private readonly StereoWidthPreferences stereoWidth;
    private readonly StereoBassMonoPreferences stereoBassMono;
    private readonly PlaybackDelayPreferences delay;
    private readonly PlaybackReverbPreferences reverb;
    private readonly VirtualBassPreferences virtualBass;
    private readonly LoudnessPreferences loudness;
    private readonly LookaheadCeilingPreferences lookaheadCeiling;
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

    // Delay e reverb (EFX-I15): campos opcionais do esquema 8 e do perfil portátil 1, no mesmo molde da
    // imagem estéreo: omitidos no padrão e, quando presentes, com todos os campos.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlaybackDelayPreferences? Delay => delay.IsDefault ? null : delay;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlaybackReverbPreferences? Reverb => reverb.IsDefault ? null : reverb;

    // Mesmos ajustes para o código, nunca nulos (padrão: delay e reverb desligados).
    internal PlaybackDelayPreferences DelayEffect => delay;

    internal PlaybackReverbPreferences ReverbEffect => reverb;

    // Virtual bass e normalização de loudness (EFX-I17): campos opcionais do esquema 8 e do perfil portátil
    // 1, no mesmo molde: omitidos no padrão e, quando presentes, com todos os campos.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VirtualBassPreferences? VirtualBass => virtualBass.IsDefault ? null : virtualBass;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LoudnessPreferences? Loudness => loudness.IsDefault ? null : loudness;

    // Mesmos ajustes para o código, nunca nulos (padrão: virtual bass e normalização desligados).
    internal VirtualBassPreferences VirtualBassEffect => virtualBass;

    internal LoudnessPreferences LoudnessEffect => loudness;

    // Limitador com antecipação (EFX-I19): campo opcional do esquema 8 e do perfil portátil 1, no mesmo molde.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LookaheadCeilingPreferences? LookaheadCeiling => lookaheadCeiling.IsDefault ? null : lookaheadCeiling;

    // Mesmos ajustes para o código, nunca nulos (padrão: desligado).
    internal LookaheadCeilingPreferences LookaheadCeilingEffect => lookaheadCeiling;

    internal bool HasEffects => (EqualizerEnabled && (PreampDb != 0 || Filters.Any(filter => filter.IsActive))) ||
        (Compressor.Enabled && Compressor.Ratio > 1) || Limiter.Enabled || stereoImage.IsActive ||
        stereoWidth.IsActive || stereoBassMono.IsActive || delay.IsActive || reverb.IsActive ||
        virtualBass.IsActive || loudness.IsActive || lookaheadCeiling.IsActive;

    internal AdvancedEffectsPreferences() : this(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off) { }

    [JsonConstructor]
    public AdvancedEffectsPreferences(bool equalizerEnabled, double preampDb, IReadOnlyList<ParametricFilterSettings> filters,
        CompressorSettings compressor, LimiterSettings limiter, StereoImagePreferences? stereoImage = null,
        StereoWidthPreferences? stereoWidth = null, StereoBassMonoPreferences? stereoBassMono = null,
        PlaybackDelayPreferences? delay = null, PlaybackReverbPreferences? reverb = null,
        VirtualBassPreferences? virtualBass = null, LoudnessPreferences? loudness = null,
        LookaheadCeilingPreferences? lookaheadCeiling = null)
        : this(new(equalizerEnabled, filters, preampDb), compressor, limiter, stereoImage, stereoWidth, stereoBassMono,
            delay, reverb, virtualBass, loudness, lookaheadCeiling) { }

    internal AdvancedEffectsPreferences(ParametricEqualizerSettings equalizer, CompressorSettings compressor, LimiterSettings limiter,
        StereoImagePreferences? stereoImage = null, StereoWidthPreferences? stereoWidth = null,
        StereoBassMonoPreferences? stereoBassMono = null, PlaybackDelayPreferences? delay = null,
        PlaybackReverbPreferences? reverb = null, VirtualBassPreferences? virtualBass = null,
        LoudnessPreferences? loudness = null, LookaheadCeilingPreferences? lookaheadCeiling = null)
    {
        ArgumentNullException.ThrowIfNull(equalizer);
        ArgumentNullException.ThrowIfNull(compressor);
        ArgumentNullException.ThrowIfNull(limiter);
        this.stereoImage = stereoImage ?? new();
        this.stereoWidth = stereoWidth ?? new();
        this.stereoBassMono = stereoBassMono ?? new();
        this.delay = delay ?? new();
        this.reverb = reverb ?? new();
        this.virtualBass = virtualBass ?? new();
        this.loudness = loudness ?? new();
        this.lookaheadCeiling = lookaheadCeiling ?? new();
        // A cadeia DSP só recebe cada etapa opcional quando ela está ativa: inativas, a cadeia é a mesma de
        // antes da F10-I8, da F10-I10, da EFX-I15, da EFX-I17 e da EFX-I19.
        settings = new(equalizer, compressor, limiter, this.stereoImage.IsActive ? this.stereoImage.ToDsp() : null,
            this.stereoWidth.IsActive ? this.stereoWidth.ToDsp() : null,
            this.stereoBassMono.IsActive ? this.stereoBassMono.ToDsp() : null,
            this.delay.IsActive ? this.delay.ToDsp() : null, this.reverb.IsActive ? this.reverb.ToDsp() : null,
            this.virtualBass.IsActive ? this.virtualBass.ToDsp() : null,
            this.loudness.IsActive ? this.loudness.ToDsp() : null,
            this.lookaheadCeiling.IsActive ? this.lookaheadCeiling.ToDsp() : null);
    }

    internal PreviewEffectsSettings ToDsp() => settings;

    internal bool SameAs(AdvancedEffectsPreferences other) =>
        EqualizerEnabled == other.EqualizerEnabled && PreampDb == other.PreampDb && Filters.SequenceEqual(other.Filters) &&
        Compressor.Enabled == other.Compressor.Enabled && Compressor.ThresholdDb == other.Compressor.ThresholdDb &&
        Compressor.Ratio == other.Compressor.Ratio && Compressor.AttackMs == other.Compressor.AttackMs &&
        Compressor.ReleaseMs == other.Compressor.ReleaseMs && Limiter.Enabled == other.Limiter.Enabled &&
        Limiter.CeilingDb == other.Limiter.CeilingDb && Limiter.ReleaseMs == other.Limiter.ReleaseMs &&
        stereoImage.SameAs(other.stereoImage) && stereoWidth.SameAs(other.stereoWidth) &&
        stereoBassMono.SameAs(other.stereoBassMono) && delay.SameAs(other.delay) && reverb.SameAs(other.reverb) &&
        virtualBass.SameAs(other.virtualBass) && loudness.SameAs(other.loudness) &&
        lookaheadCeiling.SameAs(other.lookaheadCeiling);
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

// Preferências do delay de reprodução (EFX-I15): liga/desliga, tempo, realimentação, mix, damping opcional
// e ping-pong, sobre PlaybackDelaySettings (EFX-I1/EFX-I2). Desligado por padrão, com os padrões DSP. O
// damping da DSP é opcional (nulo = sem filtro); aqui ele vira um liga/desliga mais o corte, que é lembrado
// e validado mesmo desligado, para o arquivo nunca ter nulo e o usuário não perder o ajuste ao desligar.
internal sealed class PlaybackDelayPreferences
{
    // Corte inicial do damping quando o usuário o liga pela primeira vez (dentro de 500 Hz a 10 kHz).
    internal const double DefaultDampingHz = 4000;

    private readonly PlaybackDelaySettings settings;
    public bool Enabled => settings.Enabled;
    public double DelayMs => settings.DelayMs;
    public double Feedback => settings.Feedback;
    public double Mix => settings.Mix;
    public bool DampingEnabled => settings.DampingHz is not null;
    public double DampingHz { get; }
    public bool PingPong => settings.PingPong;
    internal bool IsActive => settings.IsActive;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly PlaybackDelayPreferences Default = new();

    internal PlaybackDelayPreferences() : this(PlaybackDelaySettings.Off, DefaultDampingHz) { }

    [JsonConstructor]
    public PlaybackDelayPreferences(bool enabled, double delayMs, double feedback, double mix, bool dampingEnabled,
        double dampingHz, bool pingPong)
        : this(new PlaybackDelaySettings(enabled, delayMs, feedback, mix, dampingEnabled ? dampingHz : null, pingPong),
            dampingHz) { }

    private PlaybackDelayPreferences(PlaybackDelaySettings settings, double dampingHz)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.ValidateRange(dampingHz, PlaybackDelaySettings.MinimumDampingHz, PlaybackDelaySettings.MaximumDampingHz,
            nameof(dampingHz));
        this.settings = settings;
        DampingHz = dampingHz;
    }

    internal PlaybackDelaySettings ToDsp() => settings;

    internal bool SameAs(PlaybackDelayPreferences other) =>
        Enabled == other.Enabled && DelayMs == other.DelayMs && Feedback == other.Feedback && Mix == other.Mix &&
        DampingEnabled == other.DampingEnabled && DampingHz == other.DampingHz && PingPong == other.PingPong;
}

// Preferências do reverb de reprodução (EFX-I15): liga/desliga, pré-atraso, tamanho do ambiente, decaimento,
// damping opcional da cauda, equilíbrio reflexões/cauda e mix, sobre PlaybackReverbSettings (EFX-I5).
// Desligado por padrão, com os padrões DSP; o damping segue a mesma regra do delay (liga/desliga + corte
// lembrado e validado mesmo desligado).
internal sealed class PlaybackReverbPreferences
{
    // Corte inicial do damping quando o usuário o liga pela primeira vez (dentro de 500 Hz a 10 kHz).
    internal const double DefaultDampingHz = 4000;

    private readonly PlaybackReverbSettings settings;
    public bool Enabled => settings.Enabled;
    public double PreDelayMs => settings.PreDelayMs;
    public double RoomSize => settings.RoomSize;
    public double DecaySeconds => settings.DecaySeconds;
    public bool DampingEnabled => settings.DampingHz is not null;
    public double DampingHz { get; }
    public double TailBalance => settings.TailBalance;
    public double Mix => settings.Mix;
    internal bool IsActive => settings.IsActive;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly PlaybackReverbPreferences Default = new();

    internal PlaybackReverbPreferences() : this(PlaybackReverbSettings.Off, DefaultDampingHz) { }

    [JsonConstructor]
    public PlaybackReverbPreferences(bool enabled, double preDelayMs, double roomSize, double decaySeconds,
        bool dampingEnabled, double dampingHz, double tailBalance, double mix)
        : this(new PlaybackReverbSettings(enabled, preDelayMs, roomSize, decaySeconds, dampingEnabled ? dampingHz : null,
            tailBalance, mix), dampingHz) { }

    private PlaybackReverbPreferences(PlaybackReverbSettings settings, double dampingHz)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.ValidateRange(dampingHz, PlaybackReverbTailSettings.MinimumDampingHz,
            PlaybackReverbTailSettings.MaximumDampingHz, nameof(dampingHz));
        this.settings = settings;
        DampingHz = dampingHz;
    }

    internal PlaybackReverbSettings ToDsp() => settings;

    internal bool SameAs(PlaybackReverbPreferences other) =>
        Enabled == other.Enabled && PreDelayMs == other.PreDelayMs && RoomSize == other.RoomSize &&
        DecaySeconds == other.DecaySeconds && DampingEnabled == other.DampingEnabled && DampingHz == other.DampingHz &&
        TailBalance == other.TailBalance && Mix == other.Mix;
}

// Preferências do virtual bass de reprodução (EFX-I17): liga/desliga, corte, intensidade dos harmônicos e
// remoção opcional dos graves originais, sobre VirtualBassSettings (EFX-I9). Desligado por padrão, com os
// padrões DSP; os ajustes são lembrados mesmo desligado. Ligado, ele sempre soma harmônicos (a intensidade
// mínima, −24 dB, ainda é diferente de zero), por isso basta o liga/desliga para entrar na cadeia (EFX-I16).
internal sealed class VirtualBassPreferences
{
    private readonly VirtualBassSettings settings;
    public bool Enabled => settings.Enabled;
    public double CutoffHz => settings.CutoffHz;
    public double HarmonicsDb => settings.HarmonicsDb;
    public bool RemoveOriginalLows => settings.RemoveOriginalLows;
    internal bool IsActive => settings.Enabled;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly VirtualBassPreferences Default = new();

    internal VirtualBassPreferences() : this(VirtualBassSettings.Off) { }

    [JsonConstructor]
    public VirtualBassPreferences(bool enabled, double cutoffHz, double harmonicsDb, bool removeOriginalLows)
        : this(new VirtualBassSettings(enabled, cutoffHz, harmonicsDb, removeOriginalLows)) { }

    private VirtualBassPreferences(VirtualBassSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal VirtualBassSettings ToDsp() => settings;

    internal bool SameAs(VirtualBassPreferences other) =>
        Enabled == other.Enabled && CutoffHz == other.CutoffHz && HarmonicsDb == other.HarmonicsDb &&
        RemoveOriginalLows == other.RemoveOriginalLows;
}

// Preferências da normalização de loudness de reprodução (EFX-I17): liga/desliga, alvo em LUFS, ganho e
// corte máximos, velocidade de ajuste e o teto próprio (nível e release), sobre LoudnessNormalizerSettings
// (EFX-I8). Desligada por padrão, com os padrões DSP; os ajustes são lembrados mesmo desligada. Ligada, ela
// sempre mede e mantém o teto, por isso basta o liga/desliga para entrar na cadeia (EFX-I16).
internal sealed class LoudnessPreferences
{
    private readonly LoudnessNormalizerSettings settings;
    public bool Enabled => settings.Enabled;
    public double TargetLufs => settings.TargetLufs;
    public double MaxBoostDb => settings.MaxBoostDb;
    public double MaxCutDb => settings.MaxCutDb;
    public double AdjustDbPerSecond => settings.AdjustDbPerSecond;
    public double CeilingDb => settings.CeilingDb;
    public double ReleaseMs => settings.ReleaseMs;
    internal bool IsActive => settings.Enabled;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly LoudnessPreferences Default = new();

    internal LoudnessPreferences() : this(LoudnessNormalizerSettings.Off) { }

    [JsonConstructor]
    public LoudnessPreferences(bool enabled, double targetLufs, double maxBoostDb, double maxCutDb,
        double adjustDbPerSecond, double ceilingDb, double releaseMs)
        : this(new LoudnessNormalizerSettings(enabled, targetLufs, maxBoostDb, maxCutDb, adjustDbPerSecond, ceilingDb,
            releaseMs)) { }

    private LoudnessPreferences(LoudnessNormalizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal LoudnessNormalizerSettings ToDsp() => settings;

    internal bool SameAs(LoudnessPreferences other) =>
        Enabled == other.Enabled && TargetLufs == other.TargetLufs && MaxBoostDb == other.MaxBoostDb &&
        MaxCutDb == other.MaxCutDb && AdjustDbPerSecond == other.AdjustDbPerSecond && CeilingDb == other.CeilingDb &&
        ReleaseMs == other.ReleaseMs;
}

// Preferências do limitador com antecipação (EFX-I19): liga/desliga, teto, release, lookahead e detecção de
// pico real, sobre LookaheadCeilingSettings (EFX-I18). Desligado por padrão, com os padrões DSP; os ajustes são
// lembrados e validados mesmo desligado.
internal sealed class LookaheadCeilingPreferences
{
    private readonly LookaheadCeilingSettings settings;
    public bool Enabled => settings.Enabled;
    public double CeilingDb => settings.CeilingDb;
    public double ReleaseMs => settings.ReleaseMs;
    public double LookaheadMs => settings.LookaheadMs;
    public bool TruePeakDetection => settings.TruePeakDetection;
    internal bool IsActive => settings.Enabled;

    // Igual ao padrão em todos os campos: nesse caso o campo não é gravado.
    internal bool IsDefault => SameAs(Default);

    private static readonly LookaheadCeilingPreferences Default = new();

    internal LookaheadCeilingPreferences() : this(LookaheadCeilingSettings.Off) { }

    [JsonConstructor]
    public LookaheadCeilingPreferences(bool enabled, double ceilingDb, double releaseMs, double lookaheadMs,
        bool truePeakDetection)
        : this(new LookaheadCeilingSettings(enabled, ceilingDb, releaseMs, lookaheadMs, truePeakDetection)) { }

    private LookaheadCeilingPreferences(LookaheadCeilingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal LookaheadCeilingSettings ToDsp() => settings;

    internal bool SameAs(LookaheadCeilingPreferences other) =>
        Enabled == other.Enabled && CeilingDb == other.CeilingDb && ReleaseMs == other.ReleaseMs &&
        LookaheadMs == other.LookaheadMs && TruePeakDetection == other.TruePeakDetection;
}
