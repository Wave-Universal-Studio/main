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
    public int SampleCount => samples.Length;
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Frames / SampleRate);

    internal ReadOnlySpan<float> Samples => samples;

    public SoundboardClip(ReadOnlySpan<float> interleaved, int sampleRate, int channels)
        : this(ValidateShape(interleaved.Length, sampleRate, channels), interleaved.ToArray(), sampleRate, channels)
    {
    }

    private SoundboardClip(int frames, float[] owned, int sampleRate, int channels)
    {
        for (int i = 0; i < owned.Length; i++)
        {
            float sample = owned[i];
            owned[i] = PreviewDsp.IsValidSample(sample) ? Math.Clamp(sample, -1f, 1f) : 0f;
        }
        samples = owned;
        SampleRate = sampleRate;
        Channels = channels;
        Frames = frames;
    }

    // Usado por decodificadores que já alocaram o vetor: evita a segunda cópia do PCM.
    // O vetor passa a pertencer ao som e não pode ser alterado por quem o entregou.
    internal static SoundboardClip FromOwned(float[] owned, int sampleRate, int channels) =>
        new(ValidateShape(owned.Length, sampleRate, channels), owned, sampleRate, channels);

    // Cópia das amostras já saneadas, para forma de onda, exportação ou testes.
    public void CopySamples(Span<float> destination)
    {
        if (destination.Length < samples.Length)
            throw new ArgumentException("O destino é menor que o som.", nameof(destination));
        samples.CopyTo(destination);
    }

    private static int ValidateShape(int interleavedLength, int sampleRate, int channels)
    {
        PreviewDsp.ValidateRange(sampleRate, 8_000, 192_000);
        if (channels is < 1 or > SoundboardEngine.MaximumChannels)
            throw new ArgumentOutOfRangeException(nameof(channels));
        if (interleavedLength == 0 || interleavedLength % channels != 0)
            throw new ArgumentException("O PCM precisa ter quadros completos e não pode ser vazio.", nameof(interleavedLength));
        int frames = interleavedLength / channels;
        if (frames > (long)sampleRate * MaximumSeconds)
            throw new ArgumentException("O som excede a duração máxima de um pad.", nameof(interleavedLength));
        return frames;
    }
}
