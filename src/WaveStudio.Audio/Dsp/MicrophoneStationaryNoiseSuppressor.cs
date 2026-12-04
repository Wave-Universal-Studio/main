using System.Numerics;
using NAudio.Dsp;
using Complex = NAudio.Dsp.Complex;

namespace WaveStudio.Audio.Dsp;

// Supressão espectral mono para ruído estacionário. O dono fornece o perfil com uma amostra sem fala.
internal sealed class MicrophoneStationaryNoiseSuppressor
{
    private readonly FftProcessor fft;
    private readonly Complex[] spectrum;
    private readonly float[] window;
    private readonly float[] input;
    private readonly float[] output;
    private readonly float[] overlap;
    private readonly float[] windowed;
    private readonly float[] calibration;
    private readonly float[] noisePower;
    private readonly float[] binGains;
    private readonly int minimumProfileWindows;
    private readonly float minimumGainPower;
    private int hopPosition;
    private int calibrationPosition;
    private int calibrationWindows;
    private bool hasPreviousHop;

    public int LatencyFrames => fft.FftSize;
    public bool HasNoiseProfile => calibrationWindows >= minimumProfileWindows;

    public MicrophoneStationaryNoiseSuppressor(int sampleRate, double maximumReductionDb = 12)
    {
        PreviewDsp.ValidateRange(sampleRate, 16_000, 192_000);
        PreviewDsp.ValidateRange(maximumReductionDb, 0, 24);
        int size = (int)BitOperations.RoundUpToPowerOf2((uint)(sampleRate / 100));
        fft = new FftProcessor(size);
        int hop = size / 2;
        minimumProfileWindows = (int)Math.Ceiling(.2 * sampleRate / size);
        minimumGainPower = (float)PreviewDsp.ToAmplitude(-2 * maximumReductionDb);

        spectrum = new Complex[fft.SpectrumLength];
        window = new float[size];
        input = new float[size];
        output = new float[hop];
        overlap = new float[hop];
        windowed = new float[size];
        calibration = new float[size];
        noisePower = new float[fft.SpectrumLength];
        binGains = new float[fft.SpectrumLength];
        Array.Fill(binGains, 1);
        // As duas meias janelas, ao quadrado, somam um com sobreposição de 50%.
        for (int i = 0; i < size; i++) window[i] = (float)Math.Sin(Math.PI * (i + .5) / size);
    }

    // Acumula pelo menos 200 ms de PCM de ruído contínuo. Chamadas incompletas podem ser continuadas.
    // Para trocar o ambiente de referência, reinicie o perfil. Chame no mesmo dono de Process.
    public void LearnNoise(ReadOnlySpan<float> noiseOnlySamples)
    {
        foreach (float sample in noiseOnlySamples)
        {
            if (!PreviewDsp.IsValidSample(sample))
            {
                calibrationPosition = 0;
                continue;
            }

            calibration[calibrationPosition++] = sample;
            if (calibrationPosition == calibration.Length)
            {
                Analyze(calibration);
                if (calibrationWindows < minimumProfileWindows) calibrationWindows++;
                float coefficient = HasNoiseProfile ? 1f / minimumProfileWindows : 1f / calibrationWindows;
                for (int k = 0; k < spectrum.Length; k++)
                    noisePower[k] += (BinPower(spectrum[k]) - noisePower[k]) * coefficient;
                calibrationPosition = 0;
            }
        }
    }

    // O tamanho da janela é a latência fixa, inclusive enquanto estiver sem perfil.
    public void Process(Span<float> samples)
    {
        int hop = output.Length;
        foreach (ref float sample in samples)
        {
            input[hop + hopPosition] = PreviewDsp.IsValidSample(sample) ? sample : 0;
            sample = output[hopPosition++];
            if (hopPosition == hop)
            {
                ProcessWindow();
                input.AsSpan(hop).CopyTo(input);
                hopPosition = 0;
            }
        }
    }

    private void Analyze(ReadOnlySpan<float> samples)
    {
        for (int i = 0; i < samples.Length; i++) windowed[i] = samples[i] * window[i];
        fft.RealForward(windowed, spectrum);
    }

    private void ProcessWindow()
    {
        Analyze(input);
        if (HasNoiseProfile)
        {
            for (int k = 0; k < spectrum.Length; k++)
            {
                float power = BinPower(spectrum[k]);
                float gainPower = 1 - 1.2f * noisePower[k] / Math.Max(power, 1e-20f);
                float targetGain = MathF.Sqrt(Math.Max(minimumGainPower, gainPower));
                binGains[k] += .65f * (targetGain - binGains[k]);
                spectrum[k].X *= binGains[k];
                spectrum[k].Y *= binGains[k];
            }
        }
        fft.RealInverse(spectrum, windowed);
        for (int i = 0; i < output.Length; i++)
        {
            output[i] = hasPreviousHop ? overlap[i] + windowed[i] * window[i] : 0;
            overlap[i] = windowed[output.Length + i] * window[output.Length + i];
        }
        hasPreviousHop = true;
    }

    private static float BinPower(Complex value) => value.X * value.X + value.Y * value.Y;

    public void Reset()
    {
        ResetStream();
        Array.Clear(noisePower);
        Array.Clear(calibration);
        hopPosition = calibrationPosition = calibrationWindows = 0;
    }

    // Reinicia somente o sinal (janelas, sobreposição e ganhos) numa descontinuidade,
    // preservando o perfil de ruído já aprendido. Chame no mesmo dono de Process.
    public void ResetStream()
    {
        Array.Clear(input);
        Array.Clear(output);
        Array.Clear(overlap);
        Array.Fill(binGains, 1);
        hopPosition = 0;
        hasPreviousHop = false;
    }
}
