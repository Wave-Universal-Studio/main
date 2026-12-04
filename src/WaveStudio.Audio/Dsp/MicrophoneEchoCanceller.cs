namespace WaveStudio.Audio.Dsp;

// Fundamento mono para eco linear e estável, com referência do playback e alinhamento a cargo do dono.
internal sealed class MicrophoneEchoCanceller
{
    private readonly int alignmentDelayFrames;
    private readonly float[] impulseResponse;
    private readonly float[] referenceHistory;
    private readonly int minimumTrainingFrames;
    private readonly float mixStep;
    private int historyStart;
    private int referenceFrames;
    private int trainingFrames;
    private long? nextCaptureFrame;
    private double referenceEnergy;
    private double captureEnergy;
    private double residualEnergy;
    private float mix;

    public int LatencyFrames => 0;
    public bool IsCalibrated { get; private set; }

    public MicrophoneEchoCanceller(int sampleRate, int alignmentDelayFrames, int filterLength = 128)
    {
        PreviewDsp.ValidateRange(sampleRate, 16_000, 192_000);
        PreviewDsp.ValidateRange(alignmentDelayFrames, 0, sampleRate);
        PreviewDsp.ValidateRange(filterLength, 16, 1024);
        this.alignmentDelayFrames = alignmentDelayFrames;
        impulseResponse = new float[filterLength];
        // Duplica o anel para percorrer os taps linearmente mesmo após a volta do índice.
        referenceHistory = new float[2 * filterLength];
        minimumTrainingFrames = Math.Max(4 * filterLength, sampleRate / 20);
        mixStep = 1f / (sampleRate / 200);
    }

    // O dono deve usar o PCM realmente reproduzido e mapear os dois relógios para a mesma linha do tempo.
    // A referência deve começar em captureStartFrame - atraso medido e cobrir todo o bloco.
    // Durante calibração, use playback de banda larga e assegure ausência de fala local.
    // Reinicie o modelo quando a rota, a referência ou o caminho acústico mudar.
    // false sinaliza perda ou desalinhamento. O bloco passa seco e o modelo é invalidado.
    public bool Process(Span<float> capture, long captureStartFrame, ReadOnlySpan<float> playback,
        long playbackStartFrame, bool calibrateEchoPath = false)
    {
        if (capture.IsEmpty) return false;
        if (!AcceptsReference(capture, captureStartFrame, playback, playbackStartFrame))
        {
            Reset();
            return false;
        }

        nextCaptureFrame = captureStartFrame + capture.Length;
        bool applyCancellation = IsCalibrated && !calibrateEchoPath;
        if (!applyCancellation) mix = 0;
        for (int i = 0; i < capture.Length; i++)
        {
            PushReference(playback[i]);
            if (calibrateEchoPath)
                Train(capture[i]);
            else if (applyCancellation)
            {
                mix = Math.Min(1, mix + mixStep);
                capture[i] = Math.Clamp(capture[i] - mix * EstimateEcho(), -1, 1);
            }
        }
        return true;
    }

    private bool AcceptsReference(ReadOnlySpan<float> capture, long captureStartFrame, ReadOnlySpan<float> playback,
        long playbackStartFrame)
    {
        if (playback.Length != capture.Length || playback.Overlaps(capture) ||
            captureStartFrame < alignmentDelayFrames || captureStartFrame > long.MaxValue - capture.Length ||
            playbackStartFrame != captureStartFrame - alignmentDelayFrames ||
            (nextCaptureFrame is long expected && captureStartFrame != expected))
            return false;

        foreach (float sample in playback)
            if (!float.IsFinite(sample) || MathF.Abs(sample) >= 1) return false;
        foreach (float sample in capture)
            if (!float.IsFinite(sample) || MathF.Abs(sample) >= 1) return false;
        return true;
    }

    private void PushReference(float sample)
    {
        int length = impulseResponse.Length;
        if (--historyStart < 0) historyStart = length - 1;
        double previous = referenceHistory[historyStart];
        referenceEnergy += (double)sample * sample - previous * previous;
        referenceHistory[historyStart] = referenceHistory[historyStart + length] = sample;
        if (referenceFrames < length) referenceFrames++;
    }

    private float EstimateEcho()
    {
        float estimate = 0;
        for (int tap = 0; tap < impulseResponse.Length; tap++)
            estimate += impulseResponse[tap] * referenceHistory[historyStart + tap];
        return estimate;
    }

    private void Train(float captured)
    {
        int length = impulseResponse.Length;
        if (referenceFrames < length || referenceEnergy < length * .000025) return;

        float error = captured - EstimateEcho();
        // Passo normalizado pela energia da referência (NLMS), com limite por coeficiente.
        float step = (float)(.5 * error / referenceEnergy);
        for (int tap = 0; tap < length; tap++)
        {
            float updated = impulseResponse[tap] + step * referenceHistory[historyStart + tap];
            impulseResponse[tap] = Math.Clamp(updated, -2, 2);
        }

        captureEnergy += .005 * (captured * captured - captureEnergy);
        residualEnergy += .005 * (error * error - residualEnergy);
        if (trainingFrames < minimumTrainingFrames) trainingFrames++;
        IsCalibrated = trainingFrames >= minimumTrainingFrames && captureEnergy > 1e-6 &&
            residualEnergy < captureEnergy * .25;
    }

    public void Reset()
    {
        Array.Clear(referenceHistory);
        Array.Clear(impulseResponse);
        referenceEnergy = captureEnergy = residualEnergy = 0;
        historyStart = referenceFrames = trainingFrames = 0;
        nextCaptureFrame = null;
        mix = 0;
        IsCalibrated = false;
    }
}
