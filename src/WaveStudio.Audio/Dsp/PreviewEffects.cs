namespace WaveStudio.Audio.Dsp;

// A imagem estéreo (F10-I7) é opcional e fica de fora quando nula ou inativa; as chamadas
// existentes, sem esse argumento, continuam com a mesma cadeia de antes.
internal sealed record PreviewEffectsSettings(ParametricEqualizerSettings Equalizer, CompressorSettings Compressor,
    LimiterSettings Limiter, StereoImageSettings? StereoImage = null)
{
    internal bool Enabled => Equalizer.Enabled || Compressor.Enabled || Limiter.Enabled || HasStereoImage;

    internal bool HasStereoImage => StereoImage is { IsActive: true };
}

// Cada reprodução recebe estado novo. A dinâmica usa um ganho comum para os canais de um mesmo frame.
// Ordem: equalizador, imagem estéreo (só com dois canais), compressor, nível e limitador. A imagem
// estéreo vem antes da dinâmica para que o compressor e o limitador vejam o sinal que de fato sai;
// ela não aumenta o pico (troca, crossfeed convexo e média mono), então não muda o ganho.
internal sealed class PreviewEffects
{
    private readonly ParametricEqualizer? equalizer;
    private readonly StereoImageProcessor? stereoImage;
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
        if (stereo) stereoImage?.ProcessFrame(ref left, ref right);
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
