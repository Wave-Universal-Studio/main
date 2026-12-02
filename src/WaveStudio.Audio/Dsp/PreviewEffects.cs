namespace WaveStudio.Audio.Dsp;

internal sealed record PreviewEffectsSettings(ParametricEqualizerSettings Equalizer, CompressorSettings Compressor,
    LimiterSettings Limiter)
{
    internal bool Enabled => Equalizer.Enabled || Compressor.Enabled || Limiter.Enabled;
}

// Cada reprodução recebe estado novo. A dinâmica usa um ganho comum para os canais de um mesmo frame.
internal sealed class PreviewEffects
{
    private readonly ParametricEqualizer? equalizer;
    private readonly PeakCompressor? compressor;
    private readonly PeakLimiter? limiter;
    private long sanitized;
    internal long SanitizedSamples => Volatile.Read(ref sanitized);
    internal long LimiterFrames => limiter?.LimitedFrames ?? 0;

    internal PreviewEffects(int rate, int channels, PreviewEffectsSettings settings)
    {
        if (settings.Equalizer.Enabled) equalizer = new(rate, channels, settings.Equalizer);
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
