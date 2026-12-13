namespace WaveStudio.Audio.Dsp;

// Ajustes da normalização de loudness de reprodução (EFX-I8 do item 6 de NEXT_TASK). Desligada
// por padrão. Alvo de −30 a −6 LUFS (padrão −16); ganho máximo de +0 a +24 dB (padrão 12) e corte
// máximo de 0 a 24 dB (padrão 12); velocidade de ajuste de 0,5 a 20 dB/s (padrão 3). O teto de
// saída usa as mesmas faixas de `LimiterSettings` (−24 a 0 dBFS, padrão −1; release de 1 a 500 ms,
// padrão 80) e fica sempre ligado com a normalização ligada, porque o ganho pode subir o pico.
public sealed class LoudnessNormalizerSettings
{
    // Faixas aceitas, expostas para os controles e a preferência (EFX-I17); os valores são os mesmos
    // validados desde a EFX-I8.
    public const double MinimumTargetLufs = -30;
    public const double MaximumTargetLufs = -6;
    public const double MaximumGainChangeDb = 24;
    public const double MinimumAdjustDbPerSecond = .5;
    public const double MaximumAdjustDbPerSecond = 20;
    public const double MinimumCeilingDb = -24;
    public const double MaximumCeilingDb = 0;
    public const double MinimumReleaseMs = 1;
    public const double MaximumReleaseMs = 500;

    public static LoudnessNormalizerSettings Off { get; } = new(false);

    public bool Enabled { get; }
    public double TargetLufs { get; }
    public double MaxBoostDb { get; }
    public double MaxCutDb { get; }
    public double AdjustDbPerSecond { get; }
    public double CeilingDb { get; }
    public double ReleaseMs { get; }

    public LoudnessNormalizerSettings(bool enabled, double targetLufs = -16, double maxBoostDb = 12,
        double maxCutDb = 12, double adjustDbPerSecond = 3, double ceilingDb = -1, double releaseMs = 80)
    {
        PreviewDsp.ValidateRange(targetLufs, MinimumTargetLufs, MaximumTargetLufs);
        PreviewDsp.ValidateRange(maxBoostDb, 0, MaximumGainChangeDb);
        PreviewDsp.ValidateRange(maxCutDb, 0, MaximumGainChangeDb);
        PreviewDsp.ValidateRange(adjustDbPerSecond, MinimumAdjustDbPerSecond, MaximumAdjustDbPerSecond);
        // As faixas do teto e do release são as mesmas de `LimiterSettings`.
        PreviewDsp.ValidateRange(ceilingDb, MinimumCeilingDb, MaximumCeilingDb);
        PreviewDsp.ValidateRange(releaseMs, MinimumReleaseMs, MaximumReleaseMs);
        Enabled = enabled;
        TargetLufs = targetLufs;
        MaxBoostDb = maxBoostDb;
        MaxCutDb = maxCutDb;
        AdjustDbPerSecond = adjustDbPerSecond;
        CeilingDb = ceilingDb;
        ReleaseMs = releaseMs;
    }
}

// Normalização de loudness de reprodução (EFX-I8) sobre PCM mono ou estéreo intercalado a
// 44,1/48 kHz, construída sobre o `LoudnessMeter` do EFX-I7 e o `PeakLimiter` já testado no teto de
// saída (EFX-I6). Por quadro: (1) amostras inválidas viram silêncio; (2) o medidor recebe a
// ENTRADA (malha aberta: o ganho aplicado não muda a medida, então não há realimentação nem
// oscilação); (3) a cada sub-bloco de 100 ms, se já houver pelo menos 30 blocos de 400 ms acima do
// portão absoluto (cerca de 3,3 s de sinal), o ganho-alvo passa a ser
// clamp(alvo − integrado, −corte máximo, +ganho máximo) dB, com o integrado da BS.1770-4 (portões
// absoluto de −70 LUFS e relativo de −10 LU); antes disso, ou enquanto não houver blocos novos, o
// alvo fica onde está; (4) o ganho aplicado anda em direção ao alvo no máximo `AdjustDbPerSecond`
// dB por segundo (passo de velocidade/taxa dB por quadro, parando exatamente no alvo);
// (5) a amostra é multiplicada pelo ganho em double e arredondada para float; (6) o `PeakLimiter`
// (ataque imediato, release exponencial, mesmo ganho nos dois canais em estéreo) e uma trava final
// mantêm toda amostra dentro de ±`Ceiling`.
// Pelos portões do integrado, silêncio e trechos muito mais baixos que o resto não puxam o ganho
// para cima (só os blocos de transição entram); o integrado cobre todo o histórico desde a criação
// ou o último Reset, então a ligação futura deve chamar Reset quando a fonte ou a faixa mudar.
// Garantias: desligada, amostras válidas passam bit a bit intactas (inválidas viram silêncio);
// ligada, enquanto o ganho é 0 dB e o sinal nunca passou do teto, as amostras saem bit a bit
// intactas (inclusive os primeiros ~3,3 s); toda saída fica dentro de ±`Ceiling`.
// Limitações: o integrado guarda a precisão de 0,01 LU do histograma do EFX-I7; sem lookahead, o
// teto corta a forma de onda do quadro que passa dele (o ganho máximo moderado é o caminho
// principal); uma mudança brusca de conteúdo leva ao menos (diferença/velocidade) segundos para ser
// compensada e o integrado muda devagar depois de muito histórico. Não aloca no Process, no Reset
// nem nas leituras; não abre dispositivo, rota nem arquivo; sem UI, preferência ou ligação ao motor.
public sealed class LoudnessNormalizer
{
    // Blocos de 400 ms acima do portão absoluto exigidos antes do primeiro ajuste (~3,3 s de sinal).
    public const int MinimumGatedBlocks = 30;

    private readonly int channels;
    private readonly int subBlockFrames;
    private readonly LoudnessNormalizerSettings settings;
    private readonly double stepDb;
    private readonly LoudnessMeter meter;
    private readonly PeakLimiter limiter;
    private int framesInSubBlock;
    private double gainDb;
    private double targetGainDb;
    private double gain = 1;

    public LoudnessNormalizer(int sampleRate, int channels, LoudnessNormalizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        this.settings = settings;
        subBlockFrames = sampleRate / 10;
        stepDb = settings.AdjustDbPerSecond / sampleRate;
        meter = new LoudnessMeter(sampleRate, channels);
        limiter = new PeakLimiter(sampleRate, new LimiterSettings(true, settings.CeilingDb, settings.ReleaseMs));
        Ceiling = (float)PreviewDsp.ToAmplitude(settings.CeilingDb);
    }

    // Teto efetivo em amplitude linear, já convertido para float.
    public float Ceiling { get; }

    // Ganho aplicado agora, em dB (0 até o primeiro ajuste e sempre 0 com a normalização desligada).
    public double GainDb => gainDb;

    // Ganho para o qual o aplicado está andando, em dB.
    public double TargetGainDb => targetGainDb;

    // Loudness integrada da entrada desde a criação ou o último Reset (null sem blocos acima de −70 LUFS).
    public double? InputIntegratedLufs => meter.IntegratedLufs;

    // Blocos de 400 ms da entrada acima do portão absoluto.
    public long InputGatedBlocks => meter.GatedBlocks;

    // Quadros que exigiram redução pelo teto desde a criação ou o último Reset.
    public long LimitedFrames => limiter.LimitedFrames;

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (!PreviewDsp.IsValidSample(sample)) sample = 0;
        }
        if (!settings.Enabled) return;

        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            var frame = interleaved.Slice(offset, channels);
            meter.Process(frame);
            if (++framesInSubBlock == subBlockFrames)
            {
                framesInSubBlock = 0;
                UpdateTarget();
            }
            MoveGain();

            // Em mono o segundo canal do limitador fica em silêncio e não influencia o pico.
            float left = (float)(frame[0] * gain);
            float right = channels == 2 ? (float)(frame[1] * gain) : 0;
            limiter.ProcessFrame(ref left, ref right);
            frame[0] = Clamp(left);
            if (channels == 2) frame[1] = Clamp(right);
        }
    }

    // Esvazia o estado (medidor, ganho de volta a 0 dB e limitador), como numa normalização recém-criada.
    public void Reset()
    {
        meter.Reset();
        limiter.Reset();
        framesInSubBlock = 0;
        gainDb = 0;
        targetGainDb = 0;
        gain = 1;
    }

    private void UpdateTarget()
    {
        if (meter.GatedBlocks < MinimumGatedBlocks || meter.IntegratedLufs is not double integrated) return;
        targetGainDb = Math.Clamp(settings.TargetLufs - integrated, -settings.MaxCutDb, settings.MaxBoostDb);
    }

    private void MoveGain()
    {
        if (gainDb == targetGainDb) return;
        gainDb = gainDb < targetGainDb ? Math.Min(gainDb + stepDb, targetGainDb) : Math.Max(gainDb - stepDb, targetGainDb);
        gain = PreviewDsp.ToAmplitude(gainDb);
    }

    private float Clamp(float sample) => MathF.Abs(sample) > Ceiling ? MathF.CopySign(Ceiling, sample) : sample;
}
