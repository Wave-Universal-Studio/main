using NAudio.Dsp;

namespace WaveStudio.Audio.Dsp;

// Filtro passa-faixa no detector e na parcela atenuada. Cada instância recebe um canal PCM.
internal sealed class MicrophoneDeEsser
{
    private readonly BiQuadFilter bandPass;
    private readonly double thresholdPower;
    private readonly double minimumGain;
    private readonly double attackCoefficient;
    private readonly double releaseCoefficient;
    private double bandPower;
    private double bandGain = 1;

    public int LatencyFrames => 0;
    public double GainReductionDb => -20 * Math.Log10(bandGain);

    public MicrophoneDeEsser(int sampleRate, double frequencyHz = 6_000, double q = 2,
        double thresholdDb = -24, double maximumReductionDb = 12, double attackMs = 2, double releaseMs = 60)
    {
        PreviewDsp.ValidateRange(sampleRate, 16_000, 192_000);
        PreviewDsp.ValidateRange(frequencyHz, 2_000, Math.Min(16_000, sampleRate * .45));
        PreviewDsp.ValidateRange(q, .5, 10);
        PreviewDsp.ValidateRange(thresholdDb, -60, 0);
        PreviewDsp.ValidateRange(maximumReductionDb, 0, 24);
        PreviewDsp.ValidateRange(attackMs, .25, 30);
        PreviewDsp.ValidateRange(releaseMs, 5, 500);

        bandPass = BiQuadFilter.BandPassFilterConstantPeakGain(sampleRate, (float)frequencyHz, (float)q);
        thresholdPower = PreviewDsp.ToAmplitude(2 * thresholdDb);
        minimumGain = PreviewDsp.ToAmplitude(-maximumReductionDb);
        attackCoefficient = 1 - Math.Exp(-1000 / (attackMs * sampleRate));
        releaseCoefficient = 1 - Math.Exp(-1000 / (releaseMs * sampleRate));
    }

    public void Process(Span<float> samples)
    {
        foreach (ref float sample in samples)
        {
            float dry = PreviewDsp.IsValidSample(sample) ? sample : 0;
            float band = bandPass.Transform(dry);
            double power = (double)band * band;
            bandPower += (power - bandPower) * (power > bandPower ? attackCoefficient : releaseCoefficient);
            // Acima do limiar, comprime a banda em 4:1, respeitando a redução máxima.
            bandGain = bandPower > thresholdPower
                ? Math.Max(minimumGain, Math.Pow(thresholdPower / bandPower, .375))
                : 1;
            sample = dry - (float)((1 - bandGain) * band);
        }
    }

    public void Reset()
    {
        bandPass.ResetState();
        bandPower = 0;
        bandGain = 1;
    }
}
