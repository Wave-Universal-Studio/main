namespace WaveStudio.Audio.Dsp;

// A imagem estéreo (F10-I7), a largura estéreo e os graves mono (F10-I9) são opcionais e ficam de
// fora quando nulos ou inativos; as chamadas existentes, sem esses argumentos, continuam com a mesma
// cadeia de antes.
internal sealed record PreviewEffectsSettings(ParametricEqualizerSettings Equalizer, CompressorSettings Compressor,
    LimiterSettings Limiter, StereoImageSettings? StereoImage = null, StereoWidthSettings? StereoWidth = null,
    StereoBassMonoSettings? StereoBassMono = null)
{
    internal bool Enabled => Equalizer.Enabled || Compressor.Enabled || Limiter.Enabled || HasStereoImage ||
        HasStereoWidth || HasStereoBassMono;

    internal bool HasStereoImage => StereoImage is { IsActive: true };

    internal bool HasStereoWidth => StereoWidth is { IsActive: true };

    internal bool HasStereoBassMono => StereoBassMono is { IsActive: true };
}

// Cada reprodução recebe estado novo. A dinâmica usa um ganho comum para os canais de um mesmo frame.
// Ordem: equalizador, imagem estéreo, largura estéreo e graves mono (as três só com dois canais),
// compressor, nível e limitador. As etapas estéreo vêm antes da dinâmica para que o compressor e o
// limitador vejam o sinal que de fato sai. A imagem não aumenta o pico (troca, crossfeed convexo e
// média mono), nem a largura com normalização; a largura sem normalização (até 2×) e os graves mono
// (o passa-altas do lateral muda a forma da onda) podem aumentá-lo, e por isso ficam antes do
// limitador. Mesmo sem limitador, cada caminho de reprodução protege a saída (corte em ±1 na prévia,
// normalização do pico do quadro na reprodução ao vivo). A largura vem antes dos graves mono, como
// recomendado na F10-I5: a correção de polaridade precisa acontecer antes de filtrar o lateral.
internal sealed class PreviewEffects
{
    private readonly ParametricEqualizer? equalizer;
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

    private float Sanitize(float sample)
    {
        if (PreviewDsp.IsValidSample(sample)) return sample;
        Interlocked.Increment(ref sanitized);
        return 0;
    }
}
