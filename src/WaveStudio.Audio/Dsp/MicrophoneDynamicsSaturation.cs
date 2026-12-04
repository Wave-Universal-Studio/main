using NAudio.Dsp;

namespace WaveStudio.Audio.Dsp;

internal sealed class MicrophoneDynamicsSaturation
{
    private const int Oversampling = 2;
    private readonly int channels;
    private readonly Oversampler[] oversamplers;
    private readonly float inputGain;
    private readonly float drive;
    private readonly float outputGain;
    private readonly float intensity;
    private readonly float mix;
    private readonly float linearGain;

    internal MicrophoneDynamicsSaturation(int sampleRate, int channels, MicrophoneSaturationSettings settings)
    {
        this.channels = channels;
        inputGain = (float)PreviewDsp.ToAmplitude(settings.InputDb);
        drive = (float)PreviewDsp.ToAmplitude(settings.DriveDb);
        outputGain = (float)PreviewDsp.ToAmplitude(settings.OutputDb);
        intensity = (float)settings.Intensity;
        mix = (float)settings.Mix;
        double trimGain = PreviewDsp.ToAmplitude(settings.InputDb + settings.OutputDb);
        linearGain = (float)(1 + (trimGain - 1) * settings.Mix);

        oversamplers = intensity > 0 ? new Oversampler[channels] : [];
        for (int channel = 0; channel < oversamplers.Length; channel++)
            oversamplers[channel] = new Oversampler(Oversampling, sampleRate);
    }

    internal void Process(Span<float> interleaved)
    {
        if (intensity == 0)
        {
            for (int i = 0; i < interleaved.Length; i++) interleaved[i] *= linearGain;
            return;
        }

        Span<float> highRate = stackalloc float[Oversampling];
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                int index = offset + channel;
                Oversampler oversampler = oversamplers[channel];
                oversampler.Upsample(interleaved[index], highRate);
                for (int i = 0; i < highRate.Length; i++)
                {
                    float dry = highRate[i];
                    float trimmed = dry * inputGain;
                    float shaped = MathF.Tanh(trimmed * drive);
                    float wet = (trimmed * (1 - intensity) + shaped * intensity) * outputGain;

                    // O sinal seco e a parcela processada passam pelo mesmo filtro de decimação.
                    highRate[i] = dry * (1 - mix) + wet * mix;
                }
                interleaved[index] = oversampler.Downsample(highRate);
            }
        }
    }

    internal void Reset()
    {
        foreach (Oversampler oversampler in oversamplers) oversampler.Reset();
    }
}
