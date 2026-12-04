namespace WaveStudio.Audio.Dsp;

// Trecho sem fala usado como referência do supressor de ruído estacionário da cadeia de voz.
// Vem apenas de uma gravação explícita do teste de microfone e fica somente em memória:
// nunca vai para arquivo, preferências ou rede. Dispose zera as amostras.
// O mesmo owner do teste cria, ensina e descarta o perfil, em série.
internal sealed class MicrophoneNoiseProfile : IDisposable
{
    // Limite do trecho guardado: o perfil precisa de cerca de 200 ms; o restante só refina a média.
    internal const int MaximumSeconds = 3;
    private const int TeachingBlockSamples = 256;
    private readonly float[] samples;
    private bool disposed;

    internal int SampleRate { get; }
    internal int Channels { get; }
    internal int Frames { get; }
    internal TimeSpan Duration => TimeSpan.FromSeconds((double)Frames / SampleRate);
    internal bool Disposed => disposed;

    private MicrophoneNoiseProfile(int sampleRate, int channels, float[] interleaved)
    {
        SampleRate = sampleRate;
        Channels = channels;
        samples = interleaved;
        Frames = interleaved.Length / channels;
    }

    // Assume a posse do vetor intercalado (já limitado a MaximumSeconds pelo chamador ou cortado aqui)
    // e devolve null, com o vetor zerado, quando algum canal não forma um perfil completo.
    internal static MicrophoneNoiseProfile? TryCreate(int sampleRate, int channels, float[] interleaved)
    {
        ArgumentNullException.ThrowIfNull(interleaved);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O trecho deve conter frames completos.", nameof(interleaved));

        int maximumSamples = MaximumSeconds * sampleRate * channels;
        if (interleaved.Length > maximumSamples)
        {
            var bounded = interleaved.AsSpan(0, maximumSamples).ToArray();
            Array.Clear(interleaved);
            interleaved = bounded;
        }

        var profile = new MicrophoneNoiseProfile(sampleRate, channels, interleaved);
        // Valida pelo mesmo caminho do uso: cada canal precisa completar o perfil mínimo do supressor.
        for (int channel = 0; channel < channels; channel++)
        {
            var probe = new MicrophoneStationaryNoiseSuppressor(sampleRate);
            profile.Teach(probe, channel);
            if (probe.HasNoiseProfile) continue;
            profile.Dispose();
            return null;
        }
        return profile;
    }

    internal bool Matches(int sampleRate, int channels) => !disposed && SampleRate == sampleRate && Channels == channels;

    // Ensina o supressor com um canal do trecho, em blocos fixos e sem alocação no heap.
    internal void Teach(MicrophoneStationaryNoiseSuppressor suppressor, int channel)
    {
        ArgumentNullException.ThrowIfNull(suppressor);
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, Channels);
        if (Channels == 1)
        {
            suppressor.LearnNoise(samples);
            return;
        }

        Span<float> block = stackalloc float[TeachingBlockSamples];
        for (int frame = 0; frame < Frames; frame += block.Length)
        {
            int count = Math.Min(block.Length, Frames - frame);
            for (int index = 0; index < count; index++) block[index] = samples[(frame + index) * Channels + channel];
            suppressor.LearnNoise(block[..count]);
        }
    }

    public void Dispose()
    {
        disposed = true;
        Array.Clear(samples);
    }
}
