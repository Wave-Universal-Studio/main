using NAudio.Effects;
using NAudio.Wave;

namespace WaveStudio.Audio.Dsp;

public sealed class CompressorSettings
{
    public static CompressorSettings Off { get; } = new(false);
    public bool Enabled { get; }
    public double ThresholdDb { get; }
    public double Ratio { get; }
    public double AttackMs { get; }
    public double ReleaseMs { get; }

    public CompressorSettings(bool enabled, double thresholdDb = -18, double ratio = 3, double attackMs = 10,
        double releaseMs = 100)
    {
        PreviewDsp.ValidateRange(thresholdDb, -60, 0);
        PreviewDsp.ValidateRange(ratio, 1, 20);
        PreviewDsp.ValidateRange(attackMs, .1, 200);
        PreviewDsp.ValidateRange(releaseMs, 5, 1000);
        Enabled = enabled;
        ThresholdDb = thresholdDb;
        Ratio = ratio;
        AttackMs = attackMs;
        ReleaseMs = releaseMs;
    }
}

public sealed class LimiterSettings
{
    public static LimiterSettings Off { get; } = new(false);
    public bool Enabled { get; }
    public double CeilingDb { get; }
    public double ReleaseMs { get; }

    public LimiterSettings(bool enabled, double ceilingDb = -1, double releaseMs = 80)
    {
        PreviewDsp.ValidateRange(ceilingDb, -24, 0);
        PreviewDsp.ValidateRange(releaseMs, 1, 500);
        Enabled = enabled;
        CeilingDb = ceilingDb;
        ReleaseMs = releaseMs;
    }
}

internal sealed class PeakCompressor
{
    private readonly CompressorEffect? effect;

    public float GainReductionDb => effect?.GainReductionDb ?? 0;

    public PeakCompressor(int sampleRate, CompressorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (!settings.Enabled || settings.Ratio == 1) return;

        effect = new CompressorEffect
        {
            Detector = DetectorMode.Peak,
            ThresholdDb = (float)settings.ThresholdDb,
            Ratio = (float)settings.Ratio,
            KneeDb = 0,
            AttackMs = (float)settings.AttackMs,
            ReleaseMs = (float)settings.ReleaseMs
        };
        effect.Configure(WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2));
    }

    // Em mono o segundo canal é silencioso. O detector usa o maior pico dos dois canais.
    public void ProcessFrame(ref float left, ref float right)
    {
        if (effect is null) return;

        Span<float> frame = stackalloc float[2] { float.IsFinite(left) ? left : 0, float.IsFinite(right) ? right : 0 };
        effect.Process(frame);
        left = frame[0];
        right = frame[1];
    }
}

// Ataque imediato e release exponencial. O teto vale para o pico da amostra atual em ambos os canais.
internal sealed class PeakLimiter
{
    private readonly bool enabled;
    private readonly double ceiling;
    private readonly double releaseCoefficient;
    private double gain = 1;
    private long limitedFrames;

    // Conta frames que exigem redução pelo teto, inclusive durante redução de ganho já em curso.
    public long LimitedFrames => Volatile.Read(ref limitedFrames);

    public PeakLimiter(int sampleRate, LimiterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        enabled = settings.Enabled;
        ceiling = PreviewDsp.ToAmplitude(settings.CeilingDb);
        releaseCoefficient = Math.Exp(-1 / (settings.ReleaseMs * .001 * sampleRate));
    }

    public void ProcessFrame(ref float left, ref float right)
    {
        if (!enabled) return;
        if (!float.IsFinite(left)) left = 0;
        if (!float.IsFinite(right)) right = 0;

        double peak = Math.Max(Math.Abs(left), Math.Abs(right));
        double requiredGain = 1;
        if (peak > ceiling)
        {
            requiredGain = ceiling / peak;
            Interlocked.Increment(ref limitedFrames);
        }

        gain = Math.Min(requiredGain, 1 + (gain - 1) * releaseCoefficient);
        left = (float)(left * gain);
        right = (float)(right * gain);
    }

    // Volta ao estado de um limitador recém-criado (ganho 1, contador zerado), sem alocar.
    public void Reset()
    {
        gain = 1;
        Interlocked.Exchange(ref limitedFrames, 0);
    }
}
