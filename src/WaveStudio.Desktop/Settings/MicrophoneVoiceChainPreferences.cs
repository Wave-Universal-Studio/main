using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

// Preferências persistidas da cadeia de voz F7 do teste de microfone (esquema 6; redução de ruído
// desde o esquema 7). Todos os campos são gravados e nenhum pode faltar na leitura: um campo omitido
// não deve assumir silenciosamente o padrão de um construtor DSP. Cada construtor revalida as faixas
// do componente criando os ajustes DSP imutáveis correspondentes. Na primeira abertura a cadeia fica
// em bypass, com todas as etapas desligadas.
internal sealed class MicrophoneVoiceChainPreferences
{
    private readonly MicrophoneVoiceChainSettings settings;
    public bool Bypass => settings.Bypass;
    public MicrophoneDeEsserPreferences DeEsser { get; }
    public MicrophoneAutomaticGainPreferences AutomaticGain { get; }
    public MicrophoneDynamicsPreferences Dynamics { get; }
    // Esquema 7: só a escolha (ativada e redução máxima). O perfil de ruído nunca é gravado;
    // sem perfil em memória a etapa continua fora da reprodução.
    public MicrophoneNoiseSuppressionPreferences NoiseSuppression { get; }
    // Efeito de voz (F9-I8). Campo opcional do esquema 8: sem efeito, nada é gravado, e arquivos
    // anteriores continuam abrindo como estavam.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VoiceEffectPreset? EffectPreset => settings.Effect == VoiceEffectPreset.Off ? null : settings.Effect;
    // Tom em semitons (F9-I9). Também opcional no esquema 8: em zero, nada é gravado.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PitchSemitones => settings.Pitch.Semitones == 0 ? null : settings.Pitch.Semitones;
    // Mistura de chorus, flanger e phaser (F9-I10), de 0 a 1. Opcionais no esquema 8: em zero, nada é gravado.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ChorusMix => settings.Chorus.Mix == 0 ? null : settings.Chorus.Mix;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? FlangerMix => settings.Flanger.Mix == 0 ? null : settings.Flanger.Mix;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PhaserMix => settings.Phaser.Mix == 0 ? null : settings.Phaser.Mix;
    internal bool IsActive => settings.IsActive;

    internal MicrophoneVoiceChainPreferences() : this(true, new(), new(), new(), new()) { }

    [JsonConstructor]
    public MicrophoneVoiceChainPreferences(bool bypass, MicrophoneDeEsserPreferences deEsser,
        MicrophoneAutomaticGainPreferences automaticGain, MicrophoneDynamicsPreferences dynamics,
        MicrophoneNoiseSuppressionPreferences noiseSuppression, VoiceEffectPreset? effectPreset = null,
        double? pitchSemitones = null, double? chorusMix = null, double? flangerMix = null, double? phaserMix = null)
    {
        ArgumentNullException.ThrowIfNull(deEsser);
        ArgumentNullException.ThrowIfNull(automaticGain);
        ArgumentNullException.ThrowIfNull(dynamics);
        ArgumentNullException.ThrowIfNull(noiseSuppression);
        DeEsser = deEsser;
        AutomaticGain = automaticGain;
        Dynamics = dynamics;
        NoiseSuppression = noiseSuppression;
        settings = new(deEsser.ToDsp(), automaticGain.ToDsp(), dynamics.ToDsp(), bypass, noiseSuppression.ToDsp(),
            effectPreset ?? VoiceEffectPreset.Off, pitchSemitones ?? 0,
            chorusMix ?? 0, flangerMix ?? 0, phaserMix ?? 0);
    }

    internal MicrophoneVoiceChainSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneVoiceChainPreferences other) =>
        Bypass == other.Bypass && DeEsser.SameAs(other.DeEsser) && AutomaticGain.SameAs(other.AutomaticGain) &&
        Dynamics.SameAs(other.Dynamics) && NoiseSuppression.SameAs(other.NoiseSuppression) &&
        EffectPreset == other.EffectPreset && PitchSemitones == other.PitchSemitones &&
        ChorusMix == other.ChorusMix && FlangerMix == other.FlangerMix && PhaserMix == other.PhaserMix;
}

// Redução de ruído estacionário da cadeia de voz (esquema 7): desligada e com 12 dB de redução máxima
// por padrão. O construtor DSP revalida a faixa de 0 a 24 dB.
internal sealed class MicrophoneNoiseSuppressionPreferences
{
    private readonly MicrophoneNoiseSuppressionSettings settings;
    public bool Enabled => settings.Enabled;
    public double MaximumReductionDb => settings.MaximumReductionDb;

    internal MicrophoneNoiseSuppressionPreferences() : this(MicrophoneNoiseSuppressionSettings.Off) { }

    [JsonConstructor]
    public MicrophoneNoiseSuppressionPreferences(bool enabled, double maximumReductionDb)
        : this(new MicrophoneNoiseSuppressionSettings(enabled, maximumReductionDb)) { }

    internal MicrophoneNoiseSuppressionPreferences(MicrophoneNoiseSuppressionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal MicrophoneNoiseSuppressionSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneNoiseSuppressionPreferences other) =>
        Enabled == other.Enabled && MaximumReductionDb == other.MaximumReductionDb;
}

internal sealed class MicrophoneDeEsserPreferences
{
    private readonly MicrophoneDeEsserSettings settings;
    public bool Enabled => settings.Enabled;
    public double FrequencyHz => settings.FrequencyHz;
    public double Q => settings.Q;
    public double ThresholdDb => settings.ThresholdDb;
    public double MaximumReductionDb => settings.MaximumReductionDb;
    public double AttackMs => settings.AttackMs;
    public double ReleaseMs => settings.ReleaseMs;

    internal MicrophoneDeEsserPreferences() : this(MicrophoneDeEsserSettings.Off) { }

    [JsonConstructor]
    public MicrophoneDeEsserPreferences(bool enabled, double frequencyHz, double q, double thresholdDb,
        double maximumReductionDb, double attackMs, double releaseMs)
        : this(new MicrophoneDeEsserSettings(enabled, frequencyHz, q, thresholdDb, maximumReductionDb, attackMs, releaseMs)) { }

    internal MicrophoneDeEsserPreferences(MicrophoneDeEsserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal MicrophoneDeEsserSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneDeEsserPreferences other) =>
        Enabled == other.Enabled && FrequencyHz == other.FrequencyHz && Q == other.Q && ThresholdDb == other.ThresholdDb &&
        MaximumReductionDb == other.MaximumReductionDb && AttackMs == other.AttackMs && ReleaseMs == other.ReleaseMs;
}

internal sealed class MicrophoneAutomaticGainPreferences
{
    private readonly MicrophoneAutomaticGainSettings settings;
    public bool Enabled => settings.Enabled;
    public double TargetDb => settings.TargetDb;
    public double ActivityFloorDb => settings.ActivityFloorDb;
    public double MaximumBoostDb => settings.MaximumBoostDb;
    public double MaximumAttenuationDb => settings.MaximumAttenuationDb;
    public double CeilingDb => settings.CeilingDb;
    public double AttenuationMs => settings.AttenuationMs;
    public double BoostMs => settings.BoostMs;

    internal MicrophoneAutomaticGainPreferences() : this(MicrophoneAutomaticGainSettings.Off) { }

    [JsonConstructor]
    public MicrophoneAutomaticGainPreferences(bool enabled, double targetDb, double activityFloorDb, double maximumBoostDb,
        double maximumAttenuationDb, double ceilingDb, double attenuationMs, double boostMs)
        : this(new MicrophoneAutomaticGainSettings(enabled, targetDb, activityFloorDb, maximumBoostDb, maximumAttenuationDb,
            ceilingDb, attenuationMs, boostMs)) { }

    internal MicrophoneAutomaticGainPreferences(MicrophoneAutomaticGainSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal MicrophoneAutomaticGainSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneAutomaticGainPreferences other) =>
        Enabled == other.Enabled && TargetDb == other.TargetDb && ActivityFloorDb == other.ActivityFloorDb &&
        MaximumBoostDb == other.MaximumBoostDb && MaximumAttenuationDb == other.MaximumAttenuationDb &&
        CeilingDb == other.CeilingDb && AttenuationMs == other.AttenuationMs && BoostMs == other.BoostMs;
}

// Dinâmica F7 (gate, boost, compressor, saturação e limitador final). O limitador da dinâmica
// fica sempre ligado; teto e release são persistidos junto do bypass próprio desta etapa.
internal sealed class MicrophoneDynamicsPreferences
{
    private readonly MicrophoneDynamicsSettings settings;
    public bool Bypass => settings.Bypass;
    public double BoostDb => settings.BoostDb;
    public double CeilingDb => settings.CeilingDb;
    public double LimiterReleaseMs => settings.LimiterReleaseMs;
    public MicrophoneGatePreferences Gate { get; }
    public MicrophoneCompressorPreferences Compressor { get; }
    public MicrophoneSaturationPreferences Saturation { get; }

    internal MicrophoneDynamicsPreferences() : this(MicrophoneDynamicsSettings.Off) { }

    [JsonConstructor]
    public MicrophoneDynamicsPreferences(bool bypass, double boostDb, double ceilingDb, double limiterReleaseMs,
        MicrophoneGatePreferences gate, MicrophoneCompressorPreferences compressor, MicrophoneSaturationPreferences saturation)
    {
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(compressor);
        ArgumentNullException.ThrowIfNull(saturation);
        Gate = gate;
        Compressor = compressor;
        Saturation = saturation;
        settings = new(gate.ToDsp(), boostDb, compressor.ToDsp(), saturation.ToDsp(), ceilingDb, limiterReleaseMs, bypass);
    }

    internal MicrophoneDynamicsPreferences(MicrophoneDynamicsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
        Gate = new(settings.Gate);
        Compressor = new(settings.Compressor);
        Saturation = new(settings.Saturation);
    }

    internal MicrophoneDynamicsSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneDynamicsPreferences other) =>
        Bypass == other.Bypass && BoostDb == other.BoostDb && CeilingDb == other.CeilingDb &&
        LimiterReleaseMs == other.LimiterReleaseMs && Gate.SameAs(other.Gate) && Compressor.SameAs(other.Compressor) &&
        Saturation.SameAs(other.Saturation);
}

internal sealed class MicrophoneGatePreferences
{
    private readonly MicrophoneGateSettings settings;
    public bool Enabled => settings.Enabled;
    public double ThresholdDb => settings.ThresholdDb;
    public double AttackMs => settings.AttackMs;
    public double HoldMs => settings.HoldMs;
    public double ReleaseMs => settings.ReleaseMs;
    public double HysteresisDb => settings.HysteresisDb;
    public double RangeDb => settings.RangeDb;

    [JsonConstructor]
    public MicrophoneGatePreferences(bool enabled, double thresholdDb, double attackMs, double holdMs, double releaseMs,
        double hysteresisDb, double rangeDb)
        : this(new MicrophoneGateSettings(enabled, thresholdDb, attackMs, holdMs, releaseMs, hysteresisDb, rangeDb)) { }

    internal MicrophoneGatePreferences(MicrophoneGateSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal MicrophoneGateSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneGatePreferences other) =>
        Enabled == other.Enabled && ThresholdDb == other.ThresholdDb && AttackMs == other.AttackMs &&
        HoldMs == other.HoldMs && ReleaseMs == other.ReleaseMs && HysteresisDb == other.HysteresisDb &&
        RangeDb == other.RangeDb;
}

internal sealed class MicrophoneCompressorPreferences
{
    private readonly MicrophoneCompressorSettings settings;
    public bool Enabled => settings.Enabled;
    public double ThresholdDb => settings.ThresholdDb;
    public double Ratio => settings.Ratio;
    public double AttackMs => settings.AttackMs;
    public double ReleaseMs => settings.ReleaseMs;
    public double KneeDb => settings.KneeDb;
    public double MakeupDb => settings.MakeupDb;

    [JsonConstructor]
    public MicrophoneCompressorPreferences(bool enabled, double thresholdDb, double ratio, double attackMs, double releaseMs,
        double kneeDb, double makeupDb)
        : this(new MicrophoneCompressorSettings(enabled, thresholdDb, ratio, attackMs, releaseMs, kneeDb, makeupDb)) { }

    internal MicrophoneCompressorPreferences(MicrophoneCompressorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal MicrophoneCompressorSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneCompressorPreferences other) =>
        Enabled == other.Enabled && ThresholdDb == other.ThresholdDb && Ratio == other.Ratio &&
        AttackMs == other.AttackMs && ReleaseMs == other.ReleaseMs && KneeDb == other.KneeDb && MakeupDb == other.MakeupDb;
}

internal sealed class MicrophoneSaturationPreferences
{
    private readonly MicrophoneSaturationSettings settings;
    public bool Enabled => settings.Enabled;
    public double DriveDb => settings.DriveDb;
    public double InputDb => settings.InputDb;
    public double OutputDb => settings.OutputDb;
    public double Intensity => settings.Intensity;
    public double Mix => settings.Mix;

    [JsonConstructor]
    public MicrophoneSaturationPreferences(bool enabled, double driveDb, double inputDb, double outputDb, double intensity,
        double mix)
        : this(new MicrophoneSaturationSettings(enabled, driveDb, inputDb, outputDb, intensity, mix)) { }

    internal MicrophoneSaturationPreferences(MicrophoneSaturationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
    }

    internal MicrophoneSaturationSettings ToDsp() => settings;

    internal bool SameAs(MicrophoneSaturationPreferences other) =>
        Enabled == other.Enabled && DriveDb == other.DriveDb && InputDb == other.InputDb && OutputDb == other.OutputDb &&
        Intensity == other.Intensity && Mix == other.Mix;
}
