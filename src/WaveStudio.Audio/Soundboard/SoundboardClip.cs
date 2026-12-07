using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio.Soundboard;

// Som de um pad já decodificado em PCM float intercalado. A instância é imutável:
// o construtor copia as amostras, troca valores inválidos (NaN, infinito) por silêncio
// e limita a ±1, para que o motor nunca leia um arquivo corrompido como pico extremo.
public sealed class SoundboardClip
{
    // Teto de duração (10 minutos) para impedir que um arquivo acidental ocupe memória sem limite.
    public const int MaximumSeconds = 600;

    private readonly float[] samples;

    public int SampleRate { get; }
    public int Channels { get; }
    public int Frames { get; }
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Frames / SampleRate);

    internal ReadOnlySpan<float> Samples => samples;

    public SoundboardClip(ReadOnlySpan<float> interleaved, int sampleRate, int channels)
    {
        PreviewDsp.ValidateRange(sampleRate, 8_000, 192_000);
        if (channels is < 1 or > SoundboardEngine.MaximumChannels)
            throw new ArgumentOutOfRangeException(nameof(channels));
        if (interleaved.IsEmpty || interleaved.Length % channels != 0)
            throw new ArgumentException("O PCM precisa ter quadros completos e não pode ser vazio.", nameof(interleaved));
        int frames = interleaved.Length / channels;
        if (frames > (long)sampleRate * MaximumSeconds)
            throw new ArgumentException("O som excede a duração máxima de um pad.", nameof(interleaved));

        samples = new float[interleaved.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            float sample = interleaved[i];
            samples[i] = PreviewDsp.IsValidSample(sample) ? Math.Clamp(sample, -1f, 1f) : 0f;
        }
        SampleRate = sampleRate;
        Channels = channels;
        Frames = frames;
    }
}
