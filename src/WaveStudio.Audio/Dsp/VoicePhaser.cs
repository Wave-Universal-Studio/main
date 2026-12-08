namespace WaveStudio.Audio.Dsp;

// Ajustes do phaser de voz (F9-I4). Desligado por padrão; mix zero também é neutro.
public sealed class PhaserSettings
{
    public const double MinimumRateHz = 0.05;
    public const double MaximumRateHz = 5;
    public const double MinimumCenterHz = 200;
    public const double MaximumCenterHz = 2000;
    public const double MaximumDepthOctaves = 2;

    public static PhaserSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Velocidade do LFO senoidal que move a frequência de quebra dos filtros passa-tudo.
    public double RateHz { get; }

    // Frequência de quebra central, em que cada estágio atrasa a fase em 90°.
    public double CenterHz { get; }

    // Variação da frequência de quebra em oitavas para cima e para baixo do centro; zero
    // deixa os filtros fixos. Com os limites, a quebra fica sempre entre 50 Hz e 8 kHz.
    public double DepthOctaves { get; }

    // Número de estágios passa-tudo de primeira ordem: 2, 4, 6 ou 8. Cada par de estágios
    // acrescenta um vale à resposta quando misturada ao original.
    public int Stages { get; }

    // Proporção do sinal defasado: 0 mantém só o original e 1 entrega só o passa-tudo.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public PhaserSettings(bool enabled, double rateHz = 0.5, double centerHz = 800, double depthOctaves = 1, int stages = 4, double mix = 0.5)
    {
        PreviewDsp.ValidateRange(rateHz, MinimumRateHz, MaximumRateHz);
        PreviewDsp.ValidateRange(centerHz, MinimumCenterHz, MaximumCenterHz);
        PreviewDsp.ValidateRange(depthOctaves, 0, MaximumDepthOctaves);
        if (stages is not (2 or 4 or 6 or 8)) throw new ArgumentOutOfRangeException(nameof(stages));
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        RateHz = rateHz;
        CenterHz = centerHz;
        DepthOctaves = depthOctaves;
        Stages = stages;
        Mix = mix;
    }
}

// Phaser para efeitos de voz: passa o sinal por uma cascata de filtros passa-tudo de primeira
// ordem cuja frequência de quebra é movida por um LFO senoidal de fase contínua entre blocos e
// comum a todos os canais, e mistura o resultado com o original; onde a fase total chega a
// 180°, o original e a cópia se cancelam e aparecem os vales que se deslocam com o LFO.
// Cada estágio usa a forma de treliça normalizada: a cada quadro, (entrada, estado) vira
// (saída, novo estado) por uma matriz ortogonal [[a, c], [c, −a]], com c = √(1 − a²). Assim,
// mesmo com o coeficiente mudando a cada quadro, nenhum estágio cria energia e |a| < 1 garante
// que o estado decai quando a entrada para. Consequência: desde o Reset, a energia acumulada
// da saída nunca passa da energia acumulada da entrada. O pico, por outro lado, NÃO é limitado:
// o passa-tudo redistribui a energia no tempo e transientes podem sair acima do pico da
// entrada (com ruído branco nos ajustes extremos, medido em protótipo até cerca de 2,1 vezes), então quem ligar o efeito
// à cadeia de voz deve manter o limitador ou o teto depois dele. Estados e coeficientes são
// calculados em double; o buffer de estado é alocado só no construtor e o Process não aloca.
// Amostras inválidas (NaN, infinito ou fora de ±1e12) viram silêncio antes de entrar nos
// filtros, mesmo com o efeito inativo; amostras válidas passam inalteradas quando inativo.
// Processa só PCM em memória: não abre dispositivo, rota nem arquivo.
public sealed class VoicePhaser
{
    private const double FullCycle = 2 * Math.PI;

    private readonly int channels;
    private readonly int stages;
    private readonly bool active;
    private readonly double mix;
    private readonly double logCenter;
    private readonly double depthLog;
    private readonly double radiansPerHz;
    private readonly double phaseIncrement;
    private readonly double[] state;
    private double phase;

    public VoicePhaser(int sampleRate, int channels, PhaserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        stages = settings.Stages;
        active = settings.IsActive;
        mix = settings.Mix;
        logCenter = Math.Log(settings.CenterHz);
        depthLog = settings.DepthOctaves * Math.Log(2);
        radiansPerHz = Math.PI / sampleRate;
        phaseIncrement = FullCycle * settings.RateHz / sampleRate;
        state = new double[active ? stages * channels : 0];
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

        double dryGain = 1 - mix;
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            // Frequência de quebra do quadro, em escala logarítmica em torno do centro, e o
            // coeficiente do passa-tudo pela transformada bilinear: a fase de cada estágio
            // passa por −90° exatamente nessa frequência. Entre 50 Hz e 8 kHz, |a| < 1.
            double breakHz = Math.Exp(logCenter + depthLog * Math.Sin(phase));
            double tangent = Math.Tan(radiansPerHz * breakHz);
            double a = (tangent - 1) / (tangent + 1);
            double c = Math.Sqrt(1 - a * a);

            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                double input = sample;
                double signal = input;
                int stateIndex = channel * stages;
                for (int stage = 0; stage < stages; stage++, stateIndex++)
                {
                    // Rotação ortogonal: saída² + estado novo² = entrada² + estado².
                    double previous = state[stateIndex];
                    double output = a * signal + c * previous;
                    state[stateIndex] = c * signal - a * previous;
                    signal = output;
                }

                sample = (float)(input * dryGain + signal * mix);
            }

            // A fase fica em [0, 2π) para não perder precisão em sessões longas.
            phase += phaseIncrement;
            if (phase >= FullCycle) phase -= FullCycle;
        }
    }

    // Zera os estados dos filtros e volta o LFO à fase zero, como um processador recém-criado.
    public void Reset()
    {
        Array.Clear(state);
        phase = 0;
    }
}
