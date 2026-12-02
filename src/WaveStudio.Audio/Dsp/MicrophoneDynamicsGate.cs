namespace WaveStudio.Audio.Dsp;

internal sealed class MicrophoneDynamicsGate
{
    private readonly float openThreshold;
    private readonly float closeThreshold;
    private readonly double closedGain;
    private readonly double attackCoefficient;
    private readonly double releaseCoefficient;
    private readonly int holdFrames;
    private double gain;
    private bool open;
    private int remainingHold;

    internal MicrophoneDynamicsGate(int sampleRate, MicrophoneGateSettings settings)
    {
        openThreshold = (float)PreviewDsp.ToAmplitude(settings.ThresholdDb);
        closeThreshold = (float)PreviewDsp.ToAmplitude(settings.ThresholdDb - settings.HysteresisDb);
        closedGain = PreviewDsp.ToAmplitude(-settings.RangeDb);
        attackCoefficient = Math.Exp(-1000 / (settings.AttackMs * sampleRate));
        releaseCoefficient = Math.Exp(-1000 / (settings.ReleaseMs * sampleRate));
        holdFrames = (int)Math.Ceiling(settings.HoldMs * sampleRate / 1000);
        Reset();
    }

    internal void Process(Span<float> interleaved, int channels)
    {
        bool stereo = channels == 2;
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            float peak = MathF.Abs(interleaved[offset]);
            if (stereo) peak = MathF.Max(peak, MathF.Abs(interleaved[offset + 1]));
            if (peak >= openThreshold) open = true;
            if (open)
            {
                // O hold exige frames consecutivos abaixo do limiar de fechamento.
                if (peak >= closeThreshold) remainingHold = holdFrames;
                else if (remainingHold > 0) remainingHold--;
                else open = false;
            }

            double target = open ? 1 : closedGain;
            double coefficient = open ? attackCoefficient : releaseCoefficient;
            gain = target + (gain - target) * coefficient;
            interleaved[offset] *= (float)gain;
            if (stereo) interleaved[offset + 1] *= (float)gain;
        }
    }

    internal void Reset()
    {
        open = false;
        remainingHold = 0;
        gain = closedGain;
    }
}
