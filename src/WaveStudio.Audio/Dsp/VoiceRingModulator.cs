namespace WaveStudio.Audio.Dsp;

// Ajustes do modulador em anel (F9-I1). Desligado por padrão; mix zero também é neutro.
public sealed class RingModulatorSettings
{
    public const double MinimumFrequencyHz = 20;
    public const double MaximumFrequencyHz = 2000;

    public static RingModulatorSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Frequência da portadora senoidal que multiplica a voz.
    public double FrequencyHz { get; }

    // Proporção do sinal modulado: 0 mantém só o original e 1 entrega só o modulado.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public RingModulatorSettings(bool enabled, double frequencyHz = 80, double mix = 1)
    {
        PreviewDsp.ValidateRange(frequencyHz, MinimumFrequencyHz, MaximumFrequencyHz);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        FrequencyHz = frequencyHz;
        Mix = mix;
    }
}

// Modulador em anel para efeitos de voz (base do preset robô). Multiplica cada quadro por
// uma portadora senoidal de fase contínua entre blocos e comum a todos os canais, sem
// alocar no Process. Como |seno| ≤ 1, a saída nunca passa do pico da entrada. Amostras
// inválidas (NaN, infinito ou fora de ±1e12) viram silêncio mesmo com o efeito inativo;
// amostras válidas passam inalteradas quando inativo. Processa só PCM em memória: não
// abre dispositivo, rota nem arquivo.
public sealed class VoiceRingModulator
{
    private const double FullCycle = 2 * Math.PI;

    private readonly int channels;
    private readonly bool active;
    private readonly float mix;
    private readonly double phaseIncrement;
    private double phase;

    public VoiceRingModulator(int sampleRate, int channels, RingModulatorSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        mix = (float)settings.Mix;
        phaseIncrement = FullCycle * settings.FrequencyHz / sampleRate;
    }

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (!PreviewDsp.IsValidSample(sample)) sample = 0;
        }
        if (!active) return;

        float dryGain = 1 - mix;
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            float carrier = (float)Math.Sin(phase);
            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                sample = sample * dryGain + sample * carrier * mix;
            }

            // A fase fica em [0, 2π) para não perder precisão em sessões longas.
            phase += phaseIncrement;
            if (phase >= FullCycle) phase -= FullCycle;
        }
    }

    // Volta a portadora para a fase zero, como um processador recém-criado.
    public void Reset() => phase = 0;
}
