namespace WaveStudio.Audio.Dsp;

public sealed class MicrophoneDynamicsSettings
{
    public static MicrophoneDynamicsSettings Off { get; } = new();

    public MicrophoneGateSettings Gate { get; }
    public double BoostDb { get; }
    public MicrophoneCompressorSettings Compressor { get; }
    public MicrophoneSaturationSettings Saturation { get; }
    public double CeilingDb => Limiter.CeilingDb;
    public double LimiterReleaseMs => Limiter.ReleaseMs;
    public bool Bypass { get; }
    public bool IsActive { get; }
    internal LimiterSettings Limiter { get; }

    public MicrophoneDynamicsSettings(MicrophoneGateSettings? gate = null, double boostDb = 0,
        MicrophoneCompressorSettings? compressor = null, MicrophoneSaturationSettings? saturation = null,
        double ceilingDb = -1, double limiterReleaseMs = 80, bool bypass = false)
    {
        PreviewDsp.ValidateRange(boostDb, 0, 30);
        Gate = gate ?? MicrophoneGateSettings.Off;
        BoostDb = boostDb;
        Compressor = compressor ?? MicrophoneCompressorSettings.Off;
        Saturation = saturation ?? MicrophoneSaturationSettings.Off;
        Limiter = new(true, ceilingDb, limiterReleaseMs);
        Bypass = bypass;
        IsActive = !bypass && (Gate.IsActive || boostDb != 0 || Compressor.IsActive || Saturation.IsActive);
    }
}

public sealed class MicrophoneGateSettings
{
    public static MicrophoneGateSettings Off { get; } = new(false);

    public bool Enabled { get; }
    public double ThresholdDb { get; }
    public double AttackMs { get; }
    public double HoldMs { get; }
    public double ReleaseMs { get; }
    public double HysteresisDb { get; }

    // Atenuação positiva aplicada quando fechado. Por exemplo, 60 representa uma redução de 60 dB.
    public double RangeDb { get; }
    internal bool IsActive => Enabled && RangeDb > 0;

    public MicrophoneGateSettings(bool enabled, double thresholdDb = -45, double attackMs = 5,
        double holdMs = 80, double releaseMs = 100, double hysteresisDb = 6, double rangeDb = 60)
    {
        PreviewDsp.ValidateRange(thresholdDb, -80, 0);
        PreviewDsp.ValidateRange(attackMs, .1, 50);
        PreviewDsp.ValidateRange(holdMs, 0, 500);
        PreviewDsp.ValidateRange(releaseMs, 5, 1000);
        PreviewDsp.ValidateRange(hysteresisDb, 0, 12);
        PreviewDsp.ValidateRange(rangeDb, 0, 100);
        Enabled = enabled;
        ThresholdDb = thresholdDb;
        AttackMs = attackMs;
        HoldMs = holdMs;
        ReleaseMs = releaseMs;
        HysteresisDb = hysteresisDb;
        RangeDb = rangeDb;
    }
}

public sealed class MicrophoneCompressorSettings
{
    public static MicrophoneCompressorSettings Off { get; } = new(false);

    public bool Enabled { get; }
    public double ThresholdDb { get; }
    public double Ratio { get; }
    public double AttackMs { get; }
    public double ReleaseMs { get; }
    public double KneeDb { get; }
    public double MakeupDb { get; }
    internal bool IsActive => Enabled && (Ratio > 1 || MakeupDb > 0);

    public MicrophoneCompressorSettings(bool enabled, double thresholdDb = -18, double ratio = 3,
        double attackMs = 10, double releaseMs = 100, double kneeDb = 6, double makeupDb = 0)
    {
        PreviewDsp.ValidateRange(thresholdDb, -60, 0);
        PreviewDsp.ValidateRange(ratio, 1, 20);
        PreviewDsp.ValidateRange(attackMs, .1, 200);
        PreviewDsp.ValidateRange(releaseMs, 5, 1000);
        PreviewDsp.ValidateRange(kneeDb, 0, 24);
        PreviewDsp.ValidateRange(makeupDb, 0, 24);
        Enabled = enabled;
        ThresholdDb = thresholdDb;
        Ratio = ratio;
        AttackMs = attackMs;
        ReleaseMs = releaseMs;
        KneeDb = kneeDb;
        MakeupDb = makeupDb;
    }
}

public sealed class MicrophoneSaturationSettings
{
    public static MicrophoneSaturationSettings Off { get; } = new(false);

    public bool Enabled { get; }
    public double DriveDb { get; }
    public double InputDb { get; }
    public double OutputDb { get; }
    public double Intensity { get; }
    public double Mix { get; }
    internal bool IsActive => Enabled && Mix > 0 && (Intensity > 0 || InputDb + OutputDb != 0);

    public MicrophoneSaturationSettings(bool enabled, double driveDb = 6, double inputDb = 0,
        double outputDb = 0, double intensity = 1, double mix = 1)
    {
        PreviewDsp.ValidateRange(driveDb, 0, 36);
        PreviewDsp.ValidateRange(inputDb, -24, 24);
        PreviewDsp.ValidateRange(outputDb, -24, 24);
        PreviewDsp.ValidateRange(intensity, 0, 1);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        DriveDb = driveDb;
        InputDb = inputDb;
        OutputDb = outputDb;
        Intensity = intensity;
        Mix = mix;
    }
}
