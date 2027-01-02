namespace WaveStudio.Audio.Dsp;

// Ajustes imutáveis do de-esser da cadeia de voz. Os limites repetem os do componente F7
// em 44,1 e 48 kHz; o componente revalida tudo ao ser criado para a taxa do clipe.
internal sealed class MicrophoneDeEsserSettings
{
    internal static MicrophoneDeEsserSettings Off { get; } = new(false);

    internal bool Enabled { get; }
    internal double FrequencyHz { get; }
    internal double Q { get; }
    internal double ThresholdDb { get; }
    internal double MaximumReductionDb { get; }
    internal double AttackMs { get; }
    internal double ReleaseMs { get; }

    // Sem redução máxima a etapa apenas copiaria o sinal; ela fica fora da cadeia.
    internal bool IsActive => Enabled && MaximumReductionDb > 0;

    internal MicrophoneDeEsserSettings(bool enabled, double frequencyHz = 6_000, double q = 2,
        double thresholdDb = -24, double maximumReductionDb = 12, double attackMs = 2, double releaseMs = 60)
    {
        PreviewDsp.ValidateRange(frequencyHz, 2_000, 16_000);
        PreviewDsp.ValidateRange(q, .5, 10);
        PreviewDsp.ValidateRange(thresholdDb, -60, 0);
        PreviewDsp.ValidateRange(maximumReductionDb, 0, 24);
        PreviewDsp.ValidateRange(attackMs, .25, 30);
        PreviewDsp.ValidateRange(releaseMs, 5, 500);
        Enabled = enabled;
        FrequencyHz = frequencyHz;
        Q = q;
        ThresholdDb = thresholdDb;
        MaximumReductionDb = maximumReductionDb;
        AttackMs = attackMs;
        ReleaseMs = releaseMs;
    }

    internal MicrophoneDeEsser Create(int sampleRate) =>
        new(sampleRate, FrequencyHz, Q, ThresholdDb, MaximumReductionDb, AttackMs, ReleaseMs);
}

// Ajustes imutáveis do controle automático de ganho, com as mesmas faixas do componente F7.
internal sealed class MicrophoneAutomaticGainSettings
{
    internal static MicrophoneAutomaticGainSettings Off { get; } = new(false);

    internal bool Enabled { get; }
    internal double TargetDb { get; }
    internal double ActivityFloorDb { get; }
    internal double MaximumBoostDb { get; }
    internal double MaximumAttenuationDb { get; }
    internal double CeilingDb { get; }
    internal double AttenuationMs { get; }
    internal double BoostMs { get; }

    // Mesmo sem boost ou atenuação, o teto por amostra continua atuando quando a etapa está ligada.
    internal bool IsActive => Enabled;

    internal MicrophoneAutomaticGainSettings(bool enabled, double targetDb = -18, double activityFloorDb = -50,
        double maximumBoostDb = 12, double maximumAttenuationDb = 18, double ceilingDb = -1,
        double attenuationMs = 40, double boostMs = 250)
    {
        PreviewDsp.ValidateRange(activityFloorDb, -90, -30);
        PreviewDsp.ValidateRange(ceilingDb, -12, 0);
        PreviewDsp.ValidateRange(targetDb, activityFloorDb + 3, ceilingDb - 3);
        PreviewDsp.ValidateRange(maximumBoostDb, 0, 24);
        PreviewDsp.ValidateRange(maximumAttenuationDb, 0, 36);
        PreviewDsp.ValidateRange(attenuationMs, 5, 500);
        PreviewDsp.ValidateRange(boostMs, 30, 2_000);
        Enabled = enabled;
        TargetDb = targetDb;
        ActivityFloorDb = activityFloorDb;
        MaximumBoostDb = maximumBoostDb;
        MaximumAttenuationDb = maximumAttenuationDb;
        CeilingDb = ceilingDb;
        AttenuationMs = attenuationMs;
        BoostMs = boostMs;
    }

    internal MicrophoneAutomaticGain Create(int sampleRate) => new(sampleRate, TargetDb, ActivityFloorDb,
        MaximumBoostDb, MaximumAttenuationDb, CeilingDb, AttenuationMs, BoostMs);
}

// Ajustes imutáveis da redução de ruído estacionário. A etapa só atua com um perfil de ruído
// compatível, aprendido de um trecho sem fala gravado por clique explícito (MicrophoneNoiseProfile).
internal sealed class MicrophoneNoiseSuppressionSettings
{
    internal static MicrophoneNoiseSuppressionSettings Off { get; } = new(false);

    internal bool Enabled { get; }
    internal double MaximumReductionDb { get; }

    // Sem redução máxima a etapa apenas atrasaria o sinal; ela fica fora da cadeia.
    internal bool IsActive => Enabled && MaximumReductionDb > 0;

    internal MicrophoneNoiseSuppressionSettings(bool enabled, double maximumReductionDb = 12)
    {
        PreviewDsp.ValidateRange(maximumReductionDb, 0, 24);
        Enabled = enabled;
        MaximumReductionDb = maximumReductionDb;
    }

    internal MicrophoneStationaryNoiseSuppressor Create(int sampleRate) => new(sampleRate, MaximumReductionDb);
}

// Configuração da cadeia de voz. Na primeira abertura todas as etapas estão desligadas
// e a própria cadeia começa em bypass; ligar uma etapa não basta sem retirar o bypass.
internal sealed class MicrophoneVoiceChainSettings
{
    internal static MicrophoneVoiceChainSettings Off { get; } = new();

    internal MicrophoneDeEsserSettings DeEsser { get; }
    internal MicrophoneAutomaticGainSettings AutomaticGain { get; }
    internal MicrophoneDynamicsSettings Dynamics { get; }
    internal MicrophoneNoiseSuppressionSettings NoiseSuppression { get; }
    // Efeito de voz (F9-I8): um dos presets fixos; Off (padrão) deixa a etapa fora da cadeia.
    internal VoiceEffectPreset Effect { get; }
    // Tom da voz em semitons (F9-I9); zero (padrão) deixa a etapa fora da cadeia.
    internal PitchShiftSettings Pitch { get; }
    // Modulações de voz (F9-I10): só a mistura é escolhida, de 0 a 1; os demais ajustes são os
    // padrões de cada componente. Mistura zero (padrão) deixa a etapa fora da cadeia.
    internal ChorusSettings Chorus { get; }
    internal FlangerSettings Flanger { get; }
    internal PhaserSettings Phaser { get; }
    internal bool Bypass { get; }
    internal bool IsActive { get; }

    internal MicrophoneVoiceChainSettings(MicrophoneDeEsserSettings? deEsser = null,
        MicrophoneAutomaticGainSettings? automaticGain = null, MicrophoneDynamicsSettings? dynamics = null,
        bool bypass = true, MicrophoneNoiseSuppressionSettings? noiseSuppression = null,
        VoiceEffectPreset effect = VoiceEffectPreset.Off, double pitchSemitones = 0,
        double chorusMix = 0, double flangerMix = 0, double phaserMix = 0)
    {
        DeEsser = deEsser ?? MicrophoneDeEsserSettings.Off;
        AutomaticGain = automaticGain ?? MicrophoneAutomaticGainSettings.Off;
        Dynamics = dynamics ?? MicrophoneDynamicsSettings.Off;
        NoiseSuppression = noiseSuppression ?? MicrophoneNoiseSuppressionSettings.Off;
        // A receita valida o valor: um preset desconhecido é recusado aqui, e não na reprodução.
        Effect = VoicePresetRecipe.For(effect).Preset;
        // A mesma faixa do componente (-12 a +12) é validada mesmo quando a cadeia está em bypass.
        Pitch = new PitchShiftSettings(pitchSemitones != 0, pitchSemitones);
        Chorus = new ChorusSettings(chorusMix != 0, mix: chorusMix);
        Flanger = new FlangerSettings(flangerMix != 0, mix: flangerMix);
        Phaser = new PhaserSettings(phaserMix != 0, mix: phaserMix);
        Bypass = bypass;
        IsActive = !bypass && (NoiseSuppression.IsActive || DeEsser.IsActive || AutomaticGain.IsActive ||
            Pitch.IsActive || Effect != VoiceEffectPreset.Off || Chorus.IsActive || Flanger.IsActive || Phaser.IsActive ||
            Dynamics.IsActive);
    }

    // Mesma configuração sem a redução de ruído, para quando não há perfil compatível.
    internal MicrophoneVoiceChainSettings WithoutNoiseSuppression() =>
        NoiseSuppression.Enabled
            ? new MicrophoneVoiceChainSettings(DeEsser, AutomaticGain, Dynamics, Bypass, effect: Effect,
                pitchSemitones: Pitch.Semitones, chorusMix: Chorus.Mix, flangerMix: Flanger.Mix, phaserMix: Phaser.Mix)
            : this;
}

// Ordem fixa: redução de ruído estacionário (quando há perfil), de-esser sobre a voz captada,
// AGC para nivelar, tom (quando diferente de zero), efeito de voz (preset, quando escolhido), chorus, flanger e phaser (os que tiverem mistura acima de zero) e, por último, a dinâmica F7 (gate, boost,
// compressor, saturação e limitador). O tom usa uma janela de 50 ms com atraso variável de até uma janela,
// então o final do trecho pode perder até esse tanto. Com a dinâmica ligada o teto final é o do limitador; sem ela, o
// efeito de voz mantém o próprio teto de ±1. O phaser pode passar do pico da entrada; por isso, com ele
// ligado e a dinâmica desligada, a própria cadeia aplica um teto de ±1. O AGC não realça o ruído já reduzido.
// Ruído, de-esser e AGC são componentes mono: em estéreo cada canal recebe uma instância própria, sem vínculo.
// Uma instância por reprodução ou fluxo; o mesmo owner chama Process e Reset em série.
// De-esser, AGC e dinâmica trabalham amostra a amostra, sem lookahead; só a redução de ruído
// acrescenta a latência fixa da sua janela espectral (LatencyFrames).
internal sealed class MicrophoneVoiceChain
{
    private readonly int channels;
    private readonly MicrophoneStationaryNoiseSuppressor[]? noiseSuppressors;
    private readonly MicrophoneDeEsser[]? deEssers;
    private readonly MicrophoneAutomaticGain[]? automaticGains;
    private readonly VoicePitchShifter? pitch;
    private readonly VoicePresetChain? effect;
    private readonly VoiceChorus? chorus;
    private readonly VoiceFlanger? flanger;
    private readonly VoicePhaser? phaser;
    private readonly MicrophoneDynamics? dynamics;
    private long sanitized;
    private long limitedFrames;

    internal long SanitizedSamples => Volatile.Read(ref sanitized);
    internal long LimitedFrames => Volatile.Read(ref limitedFrames);
    internal int LatencyFrames => noiseSuppressors?[0].LatencyFrames ?? 0;

    // O perfil só é lido aqui: cada supressor guarda a própria cópia aprendida, e o dono pode
    // descartar o perfil depois sem afetar esta instância.
    internal MicrophoneVoiceChain(int sampleRate, int channels, MicrophoneVoiceChainSettings settings,
        MicrophoneNoiseProfile? noiseProfile = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();
        this.channels = channels;
        if (!settings.IsActive) return;

        if (settings.NoiseSuppression.IsActive)
        {
            // Sem perfil compatível a etapa falha fechada; o chamador decide retirá-la e avisar.
            if (noiseProfile is null || !noiseProfile.Matches(sampleRate, channels))
                throw new ArgumentException("A redução de ruído exige um perfil compatível.", nameof(noiseProfile));
            noiseSuppressors = new MicrophoneStationaryNoiseSuppressor[channels];
            for (int channel = 0; channel < channels; channel++)
            {
                var stage = settings.NoiseSuppression.Create(sampleRate);
                noiseProfile.Teach(stage, channel);
                if (!stage.HasNoiseProfile)
                    throw new ArgumentException("O perfil de ruído está incompleto.", nameof(noiseProfile));
                noiseSuppressors[channel] = stage;
            }
        }

        if (settings.DeEsser.IsActive)
        {
            deEssers = new MicrophoneDeEsser[channels];
            for (int channel = 0; channel < channels; channel++) deEssers[channel] = settings.DeEsser.Create(sampleRate);
        }
        if (settings.AutomaticGain.IsActive)
        {
            automaticGains = new MicrophoneAutomaticGain[channels];
            for (int channel = 0; channel < channels; channel++)
                automaticGains[channel] = settings.AutomaticGain.Create(sampleRate);
        }
        if (settings.Pitch.IsActive) pitch = new VoicePitchShifter(sampleRate, channels, settings.Pitch);
        if (settings.Effect != VoiceEffectPreset.Off) effect = new VoicePresetChain(sampleRate, channels, settings.Effect);
        if (settings.Chorus.IsActive) chorus = new VoiceChorus(sampleRate, channels, settings.Chorus);
        if (settings.Flanger.IsActive) flanger = new VoiceFlanger(sampleRate, channels, settings.Flanger);
        if (settings.Phaser.IsActive) phaser = new VoicePhaser(sampleRate, channels, settings.Phaser);
        if (settings.Dynamics.IsActive) dynamics = new MicrophoneDynamics(sampleRate, channels, settings.Dynamics);
    }

    // Processa frames intercalados no lugar, sem alocação. Amostras inválidas viram zero e são contadas,
    // inclusive quando nenhuma etapa está ativa.
    internal void Process(Span<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (PreviewDsp.IsValidSample(sample)) continue;
            sample = 0;
            Interlocked.Increment(ref sanitized);
        }

        if (noiseSuppressors is not null)
            ProcessPerChannel(interleaved, noiseSuppressors, static (stage, span) => stage.Process(span));
        if (deEssers is not null) ProcessPerChannel(interleaved, deEssers, static (stage, span) => stage.Process(span));
        if (automaticGains is not null)
            ProcessPerChannel(interleaved, automaticGains, static (stage, span) => stage.Process(span));
        pitch?.Process(interleaved);
        effect?.Process(interleaved);
        chorus?.Process(interleaved);
        flanger?.Process(interleaved);
        phaser?.Process(interleaved);
        if (dynamics is not null) Interlocked.Add(ref limitedFrames, dynamics.Process(interleaved).LimitedFrames);
        else if (phaser is not null)
            foreach (ref float sample in interleaved) sample = Math.Clamp(sample, -1f, 1f);
    }

    // Reinicia numa descontinuidade, fora do processamento de um bloco. O perfil de ruído aprendido continua.
    internal void Reset()
    {
        if (noiseSuppressors is not null) foreach (var stage in noiseSuppressors) stage.ResetStream();
        if (deEssers is not null) foreach (var stage in deEssers) stage.Reset();
        if (automaticGains is not null) foreach (var stage in automaticGains) stage.Reset();
        pitch?.Reset();
        effect?.Reset();
        chorus?.Reset();
        flanger?.Reset();
        phaser?.Reset();
        dynamics?.Reset();
    }

    private delegate void MonoStage<T>(T stage, Span<float> samples);

    private void ProcessPerChannel<T>(Span<float> interleaved, T[] stages, MonoStage<T> process)
    {
        if (channels == 1)
        {
            process(stages[0], interleaved);
            return;
        }
        // Estéreo: cada amostra vai à instância do seu canal, preservando a ordem temporal.
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            for (int channel = 0; channel < channels; channel++)
                process(stages[channel], interleaved.Slice(offset + channel, 1));
        }
    }
}
