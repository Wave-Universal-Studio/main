namespace WaveStudio.Audio.Dsp;

// Ajustes do pitch em semitons para efeitos de voz (F9-I6). Desligado por padrão; mix zero
// e zero semitom também são neutros.
public sealed class PitchShiftSettings
{
    public const double MinimumSemitones = -12;
    public const double MaximumSemitones = 12;
    public const double MinimumWindowMs = 20;
    public const double MaximumWindowMs = 100;

    public static PitchShiftSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Deslocamento em semitons; aceita frações (por exemplo, 0,5 para um quarto de tom).
    public double Semitones { get; }

    // Janela da linha de atraso: janelas curtas reagem mais rápido e tremulam mais; longas
    // soam mais lisas e atrasam mais (atraso médio de meia janela).
    public double WindowMs { get; }

    // Proporção do sinal deslocado: 0 mantém só o original e 1 entrega só o deslocado.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0 && Semitones != 0;

    public PitchShiftSettings(bool enabled, double semitones = 5, double windowMs = 50, double mix = 1)
    {
        PreviewDsp.ValidateRange(semitones, MinimumSemitones, MaximumSemitones);
        PreviewDsp.ValidateRange(windowMs, MinimumWindowMs, MaximumWindowMs);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        Semitones = semitones;
        WindowMs = windowMs;
        Mix = mix;
    }
}

// Pitch em semitons por linha de atraso com duas leituras ("cabeças giratórias"): cada
// leitura tem um atraso que varia linearmente com a razão 2^(semitons/12), então lê o sinal
// mais rápido (agudo) ou mais devagar (grave). Quando o atraso de uma leitura chega ao fim da
// janela, ele salta para o outro extremo; as duas leituras ficam meia janela defasadas e
// cada uma pesa sen²(π·fase), que é zero exatamente no salto. Os dois pesos somam 1 e a
// leitura usa interpolação linear de amostras já recebidas, então, com o mix convexo, a
// saída nunca passa do maior pico da entrada da última janela. A fase é comum aos canais,
// contínua entre blocos e reduzida a [0, 1). Linha de atraso alocada só no construtor; o
// Process não aloca. Antes de completar o atraso, as leituras leem silêncio. Amostras
// inválidas (NaN, infinito ou fora de ±1e12) viram silêncio, também na linha de atraso,
// mesmo com o efeito inativo; amostras válidas passam inalteradas quando inativo. É o
// método simples no domínio do tempo: preserva bem a duração, mas a troca entre as leituras
// gera uma leve modulação audível, sem preservação de formantes. Processa só PCM em memória:
// não abre dispositivo, rota nem arquivo.
public sealed class VoicePitchShifter
{
    private readonly int channels;
    private readonly bool active;
    private readonly float mix;
    private readonly double windowFrames;
    private readonly double phaseIncrement;
    private readonly int capacity;
    private readonly float[] history;
    private int writeFrame;
    private double phase;

    public VoicePitchShifter(int sampleRate, int channels, PitchShiftSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        mix = (float)settings.Mix;
        windowFrames = settings.WindowMs * sampleRate / 1000;

        // Se a saída lê a entrada com velocidade r, o atraso muda 1 − r quadro por quadro;
        // a fase é esse atraso medido em janelas. Positivo desce o tom, negativo sobe.
        double ratio = Math.Pow(2, settings.Semitones / 12);
        phaseIncrement = (1 - ratio) / windowFrames;

        // Maior atraso (menos de uma janela) arredondado para cima, mais o quadro atual e
        // mais um para o vizinho da interpolação, que nunca é lido com peso quando o atraso é zero.
        capacity = active ? (int)Math.Ceiling(windowFrames) + 2 : 1;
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
            // O quadro atual entra na linha antes da leitura: atraso zero lê a própria entrada.
            for (int channel = 0; channel < channels; channel++)
                history[writeFrame * channels + channel] = interleaved[offset + channel];

            double otherPhase = phase + .5;
            if (otherPhase >= 1) otherPhase -= 1;
            double sine = Math.Sin(Math.PI * phase);
            float firstGain = (float)(sine * sine);
            float secondGain = 1 - firstGain;
            Locate(phase * windowFrames, out int firstOlder, out int firstNewer, out float firstFraction);
            Locate(otherPhase * windowFrames, out int secondOlder, out int secondNewer, out float secondFraction);

            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                float first = Read(firstOlder, firstNewer, firstFraction, channel);
                float second = Read(secondOlder, secondNewer, secondFraction, channel);
                float shifted = first * firstGain + second * secondGain;
                sample = sample * dryGain + shifted * mix;
            }

            writeFrame = writeFrame + 1 == capacity ? 0 : writeFrame + 1;

            // A fase fica em [0, 1) nos dois sentidos para não perder precisão em sessões longas.
            phase += phaseIncrement;
            if (phase < 0) phase += 1;
            if (phase >= 1) phase -= 1;
        }
    }

    // Esvazia a linha de atraso e volta a fase a zero, como um processador recém-criado.
    public void Reset()
    {
        Array.Clear(history);
        writeFrame = 0;
        phase = 0;
    }

    // Posição de leitura entre dois quadros já gravados, no máximo o quadro atual.
    private void Locate(double delayFrames, out int older, out int newer, out float fraction)
    {
        double read = writeFrame - delayFrames;
        if (read < 0) read += capacity;
        // Um atraso muito pequeno pode arredondar a soma para capacity.
        if (read >= capacity) read -= capacity;
        older = (int)read;
        fraction = (float)(read - older);
        newer = older + 1 == capacity ? 0 : older + 1;
    }

    private float Read(int older, int newer, float fraction, int channel) =>
        history[older * channels + channel] * (1 - fraction) + history[newer * channels + channel] * fraction;
}
