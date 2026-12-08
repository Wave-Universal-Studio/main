namespace WaveStudio.Audio.Dsp;

// Ajustes do filtro de faixa de voz (F9-I5). Desligado por padrão; mix zero também é neutro.
public sealed class BandFilterSettings
{
    public const double MinimumLowCutHz = 100;
    public const double MaximumLowCutHz = 1000;
    public const double MinimumHighCutHz = 2000;
    public const double MaximumHighCutHz = 8000;

    public static BandFilterSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Corte do passa-altas: abaixo dele os graves caem 24 dB por oitava. Com os limites, o
    // corte de agudos fica sempre pelo menos uma oitava acima deste.
    public double LowCutHz { get; }

    // Corte do passa-baixas: acima dele os agudos caem 24 dB por oitava.
    public double HighCutHz { get; }

    // Proporção do sinal filtrado: 0 mantém só o original e 1 entrega só a faixa filtrada.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    // O padrão é a faixa clássica de telefone, de 300 Hz a 3,4 kHz.
    public BandFilterSettings(bool enabled, double lowCutHz = 300, double highCutHz = 3400, double mix = 1)
    {
        PreviewDsp.ValidateRange(lowCutHz, MinimumLowCutHz, MaximumLowCutHz);
        PreviewDsp.ValidateRange(highCutHz, MinimumHighCutHz, MaximumHighCutHz);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        LowCutHz = lowCutHz;
        HighCutHz = highCutHz;
        Mix = mix;
    }
}

// Filtro de faixa para efeitos de voz (base dos presets rádio, telefone e megafone): um
// passa-altas e um passa-baixas Butterworth de quarta ordem, cada um feito com dois biquads
// (Q de 1/(2·cos(π/8)) e 1/(2·cos(3π/8))) pelas equações de Robert Bristow-Johnson já usadas no
// equalizador paramétrico. Em cada corte o ganho é −3 dB e, longe dele, a queda é de 24 dB por
// oitava. O resultado é misturado ao original pelo mix. Estados em double, alocados só no
// construtor; cada canal filtra só com os próprios estados. O pico NÃO é limitado: a resposta
// em frequência nunca passa de 1, mas o filtro muda a forma da onda e transientes podem sair
// acima do pico da entrada (uma onda quadrada de 150 Hz na faixa de 100 Hz a 8 kHz sai com até
// cerca de 2,8 vezes o pico), então quem ligar o filtro à cadeia de voz deve manter limitador
// ou teto depois dele. Amostras inválidas (NaN, infinito ou fora de ±1e12) viram silêncio
// antes dos filtros mesmo com o efeito inativo; amostras válidas passam inalteradas quando
// inativo. Processa só PCM em memória: não abre dispositivo, rota nem arquivo.
public sealed class VoiceBandFilter
{
    private static readonly double[] ButterworthQ = [1 / (2 * Math.Cos(Math.PI / 8)), 1 / (2 * Math.Cos(3 * Math.PI / 8))];

    private readonly int channels;
    private readonly bool active;
    private readonly double mix;
    private readonly ParametricBiquad[] filters;
    private readonly double[] states;

    public VoiceBandFilter(int sampleRate, int channels, BandFilterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        mix = settings.Mix;
        filters = active
            ? new[]
            {
                Design(sampleRate, ParametricFilterType.HighPass, settings.LowCutHz, ButterworthQ[0]),
                Design(sampleRate, ParametricFilterType.HighPass, settings.LowCutHz, ButterworthQ[1]),
                Design(sampleRate, ParametricFilterType.LowPass, settings.HighCutHz, ButterworthQ[0]),
                Design(sampleRate, ParametricFilterType.LowPass, settings.HighCutHz, ButterworthQ[1])
            }
            : [];
        // Dois estados por biquad e por canal.
        states = new double[2 * filters.Length * channels];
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
            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                double dry = sample;
                double signal = dry;
                int stateOffset = 2 * filters.Length * channel;
                for (int i = 0; i < filters.Length; i++)
                {
                    ref readonly ParametricBiquad filter = ref filters[i];
                    ref double first = ref states[stateOffset + 2 * i];
                    ref double second = ref states[stateOffset + 2 * i + 1];
                    // Forma direta II transposta, como no equalizador paramétrico.
                    double filtered = filter.B0 * signal + first;
                    first = filter.B1 * signal - filter.A1 * filtered + second;
                    second = filter.B2 * signal - filter.A2 * filtered;
                    signal = filtered;
                }
                sample = (float)(dry * dryGain + signal * mix);
            }
        }
    }

    // Zera os estados dos filtros, como num processador recém-criado.
    public void Reset() => Array.Clear(states);

    private static ParametricBiquad Design(int sampleRate, ParametricFilterType type, double frequencyHz, double q) =>
        ParametricBiquad.Design(sampleRate, new ParametricFilterSettings(type, frequencyHz, q: q));
}
