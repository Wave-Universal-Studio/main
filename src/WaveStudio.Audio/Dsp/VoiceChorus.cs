namespace WaveStudio.Audio.Dsp;

// Ajustes do chorus de voz (F9-I2). Desligado por padrão; mix zero também é neutro.
public sealed class ChorusSettings
{
    public const double MinimumRateHz = 0.1;
    public const double MaximumRateHz = 5;
    public const double MinimumDelayMs = 10;
    public const double MaximumDelayMs = 30;
    public const double MaximumDepthMs = 5;

    public static ChorusSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Velocidade do LFO senoidal que move o atraso.
    public double RateHz { get; }

    // Atraso central da cópia atrasada.
    public double DelayMs { get; }

    // Variação máxima do atraso em torno do centro; zero deixa um atraso fixo.
    public double DepthMs { get; }

    // Proporção da cópia atrasada: 0 mantém só o original e 1 entrega só a cópia.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public ChorusSettings(bool enabled, double rateHz = 0.8, double delayMs = 20, double depthMs = 2, double mix = 0.5)
    {
        PreviewDsp.ValidateRange(rateHz, MinimumRateHz, MaximumRateHz);
        PreviewDsp.ValidateRange(delayMs, MinimumDelayMs, MaximumDelayMs);
        PreviewDsp.ValidateRange(depthMs, 0, MaximumDepthMs);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        RateHz = rateHz;
        DelayMs = delayMs;
        DepthMs = depthMs;
        Mix = mix;
    }
}

// Chorus para efeitos de voz: mistura o sinal com uma cópia de atraso modulado por um LFO
// senoidal de fase contínua entre blocos e comum a todos os canais. O atraso fica entre
// 5 ms e 35 ms (sempre maior que um quadro), lido por interpolação linear de uma linha de
// atraso alocada só no construtor; o Process não aloca. Como a cópia interpola amostras
// já recebidas e o mix é convexo, a saída nunca passa do maior pico recente da entrada.
// Antes de completar o atraso, a cópia lê silêncio. Amostras inválidas (NaN, infinito ou
// fora de ±1e12) viram silêncio, também na linha de atraso, mesmo com o efeito inativo;
// amostras válidas passam inalteradas quando inativo. Processa só PCM em memória: não abre
// dispositivo, rota nem arquivo.
public sealed class VoiceChorus
{
    private const double FullCycle = 2 * Math.PI;

    private readonly int channels;
    private readonly bool active;
    private readonly float mix;
    private readonly double centerDelayFrames;
    private readonly double depthFrames;
    private readonly double phaseIncrement;
    private readonly int capacity;
    private readonly float[] history;
    private int writeFrame;
    private double phase;

    public VoiceChorus(int sampleRate, int channels, ChorusSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        mix = (float)settings.Mix;
        centerDelayFrames = settings.DelayMs * sampleRate / 1000;
        depthFrames = settings.DepthMs * sampleRate / 1000;
        phaseIncrement = FullCycle * settings.RateHz / sampleRate;

        // Maior atraso arredondado para cima, mais um quadro para o vizinho da interpolação
        // e mais um para que a posição de escrita nunca coincida com uma posição lida.
        capacity = active ? (int)Math.Ceiling(centerDelayFrames + depthFrames) + 2 : 1;
        history = new float[capacity * channels];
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
            // Posição de leitura entre dois quadros já gravados, sempre antes da escrita.
            double read = writeFrame - (centerDelayFrames + depthFrames * Math.Sin(phase));
            if (read < 0) read += capacity;
            // Um atraso muito próximo de writeFrame pode arredondar a soma para capacity.
            if (read >= capacity) read -= capacity;
            int older = (int)read;
            float fraction = (float)(read - older);
            int newer = older + 1 == capacity ? 0 : older + 1;

            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                float olderSample = history[older * channels + channel];
                float newerSample = history[newer * channels + channel];
                float delayed = olderSample * (1 - fraction) + newerSample * fraction;

                history[writeFrame * channels + channel] = sample;
                sample = sample * dryGain + delayed * mix;
            }

            writeFrame = writeFrame + 1 == capacity ? 0 : writeFrame + 1;

            // A fase fica em [0, 2π) para não perder precisão em sessões longas.
            phase += phaseIncrement;
            if (phase >= FullCycle) phase -= FullCycle;
        }
    }

    // Esvazia a linha de atraso e volta o LFO à fase zero, como um processador recém-criado.
    public void Reset()
    {
        Array.Clear(history);
        writeFrame = 0;
        phase = 0;
    }
}
