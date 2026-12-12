namespace WaveStudio.Audio.Dsp;

// A imagem estéreo (F10-I7), a largura estéreo e os graves mono (F10-I9), o delay e o reverb (EFX-I14)
// são opcionais e ficam de fora quando nulos ou inativos; as chamadas existentes, sem esses argumentos,
// continuam com a mesma cadeia de antes.
internal sealed record PreviewEffectsSettings(ParametricEqualizerSettings Equalizer, CompressorSettings Compressor,
    LimiterSettings Limiter, StereoImageSettings? StereoImage = null, StereoWidthSettings? StereoWidth = null,
    StereoBassMonoSettings? StereoBassMono = null, PlaybackDelaySettings? Delay = null,
    PlaybackReverbSettings? Reverb = null)
{
    internal bool Enabled => Equalizer.Enabled || Compressor.Enabled || Limiter.Enabled || HasStereoImage ||
        HasStereoWidth || HasStereoBassMono || HasDelay || HasReverb;

    internal bool HasDelay => Delay is { IsActive: true };

    internal bool HasReverb => Reverb is { IsActive: true };

    internal bool HasStereoImage => StereoImage is { IsActive: true };

    internal bool HasStereoWidth => StereoWidth is { IsActive: true };

    internal bool HasStereoBassMono => StereoBassMono is { IsActive: true };
}

// Cada reprodução recebe estado novo. A dinâmica usa um ganho comum para os canais de um mesmo frame.
// Ordem: equalizador, delay e reverb (EFX-I14, mono ou estéreo), imagem estéreo, largura estéreo e
// graves mono (as três só com dois canais), compressor, nível e limitador. Delay e reverb vêm logo
// depois do equalizador para que as etapas estéreo ajustem a imagem final, já com as repetições e o
// ambiente (somar em mono ou manter os graves em mono valem também para eles), e ficam antes da
// dinâmica porque podem aumentar muito o pico: as repetições do delay chegam a 1/(1 − realimentação)
// vezes o pico da entrada (10 vezes com 0,9) e a cauda do reverb fica abaixo de 5,76 vezes (ver EFX-I1
// e EFX-I4); o limitador, quando ligado, vê essa soma. Com PCM mono, o ping-pong do delay (que precisa
// de dois lados) é trocado pelo delay comum com os mesmos tempo, realimentação, mix e damping. As
// etapas estéreo vêm antes da dinâmica para que o compressor e o limitador vejam o sinal que de fato
// sai. A imagem não aumenta o pico (troca, crossfeed convexo e média mono), nem a largura com
// normalização; a largura sem normalização (até 2×) e os graves mono (o passa-altas do lateral muda a
// forma da onda) podem aumentá-lo, e por isso ficam antes do limitador. Mesmo sem limitador, cada caminho de reprodução protege a saída (corte em ±1 na prévia,
// normalização do pico do quadro na reprodução ao vivo). A largura vem antes dos graves mono, como
// recomendado na F10-I5: a correção de polaridade precisa acontecer antes de filtrar o lateral.
internal sealed class PreviewEffects
{
    private readonly ParametricEqualizer? equalizer;
    private readonly PlaybackDelay? delay;
    private readonly PlaybackReverb? reverb;
    // Um quadro para o delay e o reverb, que processam blocos intercalados; alocado só no construtor
    // (o Process não aloca). Os dois mantêm o estado entre chamadas e não dependem do tamanho do bloco,
    // então processar um quadro por vez dá o mesmo resultado que processar o bloco inteiro.
    private readonly float[] frame;
    private readonly StereoImageProcessor? stereoImage;
    private readonly StereoWidthProcessor? stereoWidth;
    private readonly StereoBassMonoFilter? stereoBassMono;
    private readonly PeakCompressor? compressor;
    private readonly PeakLimiter? limiter;
    private long sanitized;
    internal long SanitizedSamples => Volatile.Read(ref sanitized);
    internal long LimiterFrames => limiter?.LimitedFrames ?? 0;

    internal PreviewEffects(int rate, int channels, PreviewEffectsSettings settings)
    {
        if (settings.Equalizer.Enabled) equalizer = new(rate, channels, settings.Equalizer);
        if (settings.HasDelay) delay = new(rate, channels, ForChannels(settings.Delay!, channels));
        if (settings.HasReverb) reverb = new(rate, channels, settings.Reverb!);
        frame = new float[delay is not null || reverb is not null ? channels : 0];
        // Com um canal só não há imagem estéreo a ajustar: a etapa fica de fora e o mono passa igual.
        if (channels == 2 && settings.HasStereoImage) stereoImage = new(rate, settings.StereoImage!);
        if (channels == 2 && settings.HasStereoWidth) stereoWidth = new(settings.StereoWidth!);
        if (channels == 2 && settings.HasStereoBassMono) stereoBassMono = new(rate, settings.StereoBassMono!);
        if (settings.Compressor.Enabled) compressor = new(rate, settings.Compressor);
        if (settings.Limiter.Enabled) limiter = new(rate, settings.Limiter);
    }

    internal void Process(ref float left, ref float right, bool stereo, float level)
    {
        left = Sanitize(left);
        if (stereo) right = Sanitize(right);
        ProcessSanitized(ref left, ref right, stereo, level);
    }

    // O chamador já protegeu a entrada. Uma etapa anterior da cadeia pode ter aplicado ganho.
    internal void ProcessSanitized(ref float left, ref float right, bool stereo, float level)
    {
        if (equalizer is not null)
        {
            left = equalizer.Process(left, 0);
            if (stereo) right = equalizer.Process(right, 1);
        }
        if (delay is not null || reverb is not null)
        {
            frame[0] = left;
            if (frame.Length == 2) frame[1] = right;
            delay?.Process(frame);
            reverb?.Process(frame);
            left = frame[0];
            if (frame.Length == 2) right = frame[1];
        }
        if (stereo)
        {
            stereoImage?.ProcessFrame(ref left, ref right);
            stereoWidth?.ProcessFrame(ref left, ref right);
            stereoBassMono?.ProcessFrame(ref left, ref right);
        }
        compressor?.ProcessFrame(ref left, ref right);
        left *= level;
        right *= level;
        limiter?.ProcessFrame(ref left, ref right);
    }

    // O ping-pong precisa de dois lados; com um canal, o delay fica comum, com os demais ajustes iguais.
    private static PlaybackDelaySettings ForChannels(PlaybackDelaySettings settings, int channels) =>
        channels == 2 || !settings.PingPong ? settings
            : new(settings.Enabled, settings.DelayMs, settings.Feedback, settings.Mix, settings.DampingHz, pingPong: false);

    private float Sanitize(float sample)
    {
        if (PreviewDsp.IsValidSample(sample)) return sample;
        Interlocked.Increment(ref sanitized);
        return 0;
    }
}
