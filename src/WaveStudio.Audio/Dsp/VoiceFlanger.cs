namespace WaveStudio.Audio.Dsp;

// Ajustes do flanger de voz (F9-I3). Desligado por padrão; mix zero também é neutro.
public sealed class FlangerSettings
{
    public const double MinimumRateHz = 0.05;
    public const double MaximumRateHz = 5;
    public const double MinimumDelayMs = 3;
    public const double MaximumDelayMs = 8;
    public const double MaximumDepthMs = 2;
    public const double MaximumFeedback = 0.9;

    public static FlangerSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Velocidade do LFO senoidal que move o atraso.
    public double RateHz { get; }

    // Atraso central da cópia atrasada.
    public double DelayMs { get; }

    // Variação máxima do atraso em torno do centro; zero deixa um atraso fixo.
    public double DepthMs { get; }

    // Realimentação da linha de atraso, de -0,9 a 0,9; negativa troca picos por vales no pente.
    public double Feedback { get; }

    // Proporção da cópia atrasada: 0 mantém só o original e 1 entrega só a cópia.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public FlangerSettings(bool enabled, double rateHz = 0.25, double delayMs = 4, double depthMs = 2, double feedback = 0.5, double mix = 0.5)
    {
        PreviewDsp.ValidateRange(rateHz, MinimumRateHz, MaximumRateHz);
        PreviewDsp.ValidateRange(delayMs, MinimumDelayMs, MaximumDelayMs);
        PreviewDsp.ValidateRange(depthMs, 0, MaximumDepthMs);
        PreviewDsp.ValidateRange(feedback, -MaximumFeedback, MaximumFeedback);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        RateHz = rateHz;
        DelayMs = delayMs;
        DepthMs = depthMs;
        Feedback = feedback;
        Mix = mix;
    }
}

// Flanger para efeitos de voz: como o chorus, mistura o sinal com uma cópia de atraso curto
// modulado por um LFO senoidal de fase contínua entre blocos e comum a todos os canais, mas
// a linha de atraso recebe também a própria saída realimentada. A realimentação é normalizada:
// a linha grava x·(1 − |realimentação|) + realimentação·cópia, então os picos do pente têm
// ganho unitário e, como o mix é convexo, a saída nunca passa do maior pico recente da
// entrada. O atraso fica entre 1 ms e 10 ms (sempre maior que um quadro), lido por
// interpolação linear de uma linha alocada só no construtor; o Process não aloca. Antes de
// completar o atraso, a cópia lê silêncio. Amostras inválidas (NaN, infinito ou fora de
// ±1e12) viram silêncio, também na linha de atraso, mesmo com o efeito inativo; amostras
// válidas passam inalteradas quando inativo. Processa só PCM em memória: não abre
// dispositivo, rota nem arquivo.
public sealed class VoiceFlanger
{
    private const double FullCycle = 2 * Math.PI;

    private readonly int channels;
    private readonly bool active;
    private readonly float mix;
    private readonly float feedback;
    private readonly float inputGain;
    private readonly double centerDelayFrames;
    private readonly double depthFrames;
    private readonly double phaseIncrement;
    private readonly int capacity;
    private readonly float[] history;
    private int writeFrame;
    private double phase;

    public VoiceFlanger(int sampleRate, int channels, FlangerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        mix = (float)settings.Mix;
        feedback = (float)settings.Feedback;
        inputGain = (float)(1 - Math.Abs(settings.Feedback));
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

                // A linha guarda a entrada atenuada mais a cópia realimentada; o atraso mínimo
                // de 1 ms garante que a cópia lida já é de quadros anteriores.
                history[writeFrame * channels + channel] = sample * inputGain + delayed * feedback;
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
