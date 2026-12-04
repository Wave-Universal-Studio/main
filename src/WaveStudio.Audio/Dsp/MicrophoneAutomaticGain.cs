namespace WaveStudio.Audio.Dsp;

// Controla o nível RMS de um canal PCM e aplica um teto por amostra, sem lookahead.
internal sealed class MicrophoneAutomaticGain
{
    private readonly double target;
    private readonly double activityFloor;
    private readonly double minimumGain;
    private readonly double maximumGain;
    private readonly double ceiling;
    private readonly double detectorCoefficient;
    private readonly double attenuationCoefficient;
    private readonly double boostCoefficient;
    private double power;
    private double gain = 1;
    private double appliedGain = 1;

    public int LatencyFrames => 0;
    public double AppliedGainDb => 20 * Math.Log10(appliedGain);

    public MicrophoneAutomaticGain(int sampleRate, double targetDb = -18, double activityFloorDb = -50,
        double maximumBoostDb = 12, double maximumAttenuationDb = 18, double ceilingDb = -1,
        double attenuationMs = 40, double boostMs = 250)
    {
        PreviewDsp.ValidateRange(sampleRate, 16_000, 192_000);
        PreviewDsp.ValidateRange(activityFloorDb, -90, -30);
        PreviewDsp.ValidateRange(ceilingDb, -12, 0);
        PreviewDsp.ValidateRange(targetDb, activityFloorDb + 3, ceilingDb - 3);
        PreviewDsp.ValidateRange(maximumBoostDb, 0, 24);
        PreviewDsp.ValidateRange(maximumAttenuationDb, 0, 36);
        PreviewDsp.ValidateRange(attenuationMs, 5, 500);
        PreviewDsp.ValidateRange(boostMs, 30, 2_000);

        target = PreviewDsp.ToAmplitude(targetDb);
        activityFloor = PreviewDsp.ToAmplitude(activityFloorDb);
        minimumGain = PreviewDsp.ToAmplitude(-maximumAttenuationDb);
        maximumGain = PreviewDsp.ToAmplitude(maximumBoostDb);
        ceiling = PreviewDsp.ToAmplitude(ceilingDb);
        detectorCoefficient = 1 - Math.Exp(-1000d / (15 * sampleRate));
        attenuationCoefficient = 1 - Math.Exp(-1000 / (attenuationMs * sampleRate));
        boostCoefficient = 1 - Math.Exp(-1000 / (boostMs * sampleRate));
    }

    public void Process(Span<float> samples)
    {
        foreach (ref float sample in samples)
        {
            double dry = PreviewDsp.IsValidSample(sample) ? sample : 0;
            power += (dry * dry - power) * detectorCoefficient;
            double rms = Math.Sqrt(power);

            // A transição de 6 dB acima do piso retira o boost nas pausas sem uma borda abrupta.
            double activity = Math.Clamp((rms - activityFloor) / activityFloor, 0, 1);
            double requestedGain = rms > activityFloor ? Math.Clamp(target / rms, minimumGain, maximumGain) : 1;
            gain += (requestedGain - gain) * (requestedGain < gain ? attenuationCoefficient : boostCoefficient);
            double activeGain = gain > 1 ? 1 + (gain - 1) * activity : gain;
            double magnitude = Math.Abs(dry);
            appliedGain = magnitude * activeGain > ceiling ? ceiling / magnitude : activeGain;
            sample = (float)(dry * appliedGain);
        }
    }

    public void Reset()
    {
        power = 0;
        gain = appliedGain = 1;
    }
}
