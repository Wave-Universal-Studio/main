namespace WaveStudio.Audio.Dsp;

// Ajustes do virtual bass de reprodução (EFX-I9 do item 6 de NEXT_TASK). Desligado por padrão.
// Corte de 40 a 200 Hz (padrão 100): os graves abaixo dele geram os harmônicos. Intensidade dos
// harmônicos de −24 a +12 dB (padrão 0): em 0 dB, um seno bem abaixo do corte gera o segundo
// harmônico com a mesma amplitude do fundamental extraído (antes dos filtros dos harmônicos).
// `RemoveOriginalLows` (padrão falso) tira os graves originais abaixo do corte, para alto-falantes
// pequenos que não os reproduzem e só gastariam excursão com eles.
public sealed class VirtualBassSettings
{
    public const double MinimumCutoffHz = 40;
    public const double MaximumCutoffHz = 200;
    public const double MinimumHarmonicsDb = -24;
    public const double MaximumHarmonicsDb = 12;

    public static VirtualBassSettings Off { get; } = new(false);

    public bool Enabled { get; }
    public double CutoffHz { get; }
    public double HarmonicsDb { get; }
    public bool RemoveOriginalLows { get; }

    public VirtualBassSettings(bool enabled, double cutoffHz = 100, double harmonicsDb = 0, bool removeOriginalLows = false)
    {
        PreviewDsp.ValidateRange(cutoffHz, MinimumCutoffHz, MaximumCutoffHz);
        PreviewDsp.ValidateRange(harmonicsDb, MinimumHarmonicsDb, MaximumHarmonicsDb);
        Enabled = enabled;
        CutoffHz = cutoffHz;
        HarmonicsDb = harmonicsDb;
        RemoveOriginalLows = removeOriginalLows;
    }
}

// Virtual bass de reprodução (EFX-I9) sobre PCM mono ou estéreo intercalado a 44,1/48 kHz: gera
// harmônicos dos graves para que fones e alto-falantes pequenos, que não reproduzem a fundamental,
// deixem perceber o grave pela "fundamental ausente" (a altura vem do espaçamento dos harmônicos).
// Por quadro: (1) amostras inválidas viram silêncio; (2) o central m = (L + R)/2 (em mono, a própria
// amostra) passa por um passa-baixas Linkwitz-Riley de quarta ordem no corte (dois biquads
// Butterworth iguais, Q = 1/√2, pelas equações de Robert Bristow-Johnson já usadas no equalizador
// paramétrico); (3) o retificador de onda completa |b| gera só harmônicos pares de cada tom
// (para um seno de amplitude B: componente contínua 2B/π, 2f com 4B/(3π), 4f com 4B/(15π), ...),
// com amplitude proporcional à do grave (homogêneo: metade da entrada, metade dos harmônicos);
// (4) um passa-altas Linkwitz-Riley de quarta ordem no corte tira a componente contínua e o que
// ficaria abaixo do corte, e um passa-baixas Butterworth de segunda ordem em 4 × corte suaviza os
// harmônicos altos do retificador; (5) os harmônicos, multiplicados por 3π/4 · 10^(dB/20) (assim
// 0 dB dá ao segundo harmônico a amplitude do fundamental extraído), somam-se igualmente aos dois
// canais; (6) com `RemoveOriginalLows`, cada canal original passa antes por um passa-altas
// Linkwitz-Riley de quarta ordem no corte. Graves em antifase (só no lateral) não geram harmônicos.
// Garantias: desligado, amostras válidas passam bit a bit intactas e inválidas viram silêncio;
// ligado sem `RemoveOriginalLows`, enquanto os harmônicos são exatamente zero (silêncio, ou graves
// só em antifase), a amostra de saída tem o mesmo valor da entrada; mono é igual ao canal esquerdo
// de um estéreo com os dois canais iguais.
// Limitações: o retificador também cria intermodulação quando há vários graves ao mesmo tempo
// (comportamento comum desse método); o pico NÃO é limitado (os harmônicos somam-se ao sinal),
// então a ligação futura precisa do teto de saída (EFX-I6) depois; sem detecção de nível ou de
// alto-falante, sem UI, preferência ou ligação ao motor. Estados em double, alocados só no
// construtor; não aloca no Process nem no Reset. Processa só PCM em memória: não abre
// dispositivo, rota nem arquivo.
public sealed class VirtualBass
{
    // Razão entre o passa-baixas dos harmônicos e o corte.
    public const double HarmonicsBandRatio = 4;

    private readonly int channels;
    private readonly bool enabled;
    private readonly bool removeOriginalLows;
    private readonly double harmonicsGain;
    private readonly ParametricBiquad lowPass;
    private readonly ParametricBiquad highPass;
    private readonly ParametricBiquad harmonicsLowPass;
    // Dois estados por seção: extração (2 seções), harmônicos (2 + 1) e original por canal (2 cada).
    private readonly double[] extraction = new double[4];
    private readonly double[] harmonics = new double[6];
    private readonly double[] original;

    public VirtualBass(int sampleRate, int channels, VirtualBassSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        enabled = settings.Enabled;
        removeOriginalLows = settings.RemoveOriginalLows;
        harmonicsGain = 3 * Math.PI / 4 * PreviewDsp.ToAmplitude(settings.HarmonicsDb);
        // Q padrão do equalizador paramétrico (1/√2): duas seções Butterworth iguais em cascata
        // formam o Linkwitz-Riley de quarta ordem.
        lowPass = ParametricBiquad.Design(sampleRate,
            new ParametricFilterSettings(ParametricFilterType.LowPass, settings.CutoffHz));
        highPass = ParametricBiquad.Design(sampleRate,
            new ParametricFilterSettings(ParametricFilterType.HighPass, settings.CutoffHz));
        harmonicsLowPass = ParametricBiquad.Design(sampleRate,
            new ParametricFilterSettings(ParametricFilterType.LowPass, HarmonicsBandRatio * settings.CutoffHz));
        original = new double[4 * channels];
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
        if (!enabled) return;

        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            var frame = interleaved.Slice(offset, channels);
            double mid = channels == 2 ? ((double)frame[0] + frame[1]) / 2 : frame[0];
            double bass = Filter(lowPass, extraction, 0, Filter(lowPass, extraction, 2, mid));
            double added = Math.Abs(bass);
            added = Filter(highPass, harmonics, 0, Filter(highPass, harmonics, 2, added));
            added = harmonicsGain * Filter(harmonicsLowPass, harmonics, 4, added);

            for (int channel = 0; channel < channels; channel++)
            {
                double value = frame[channel];
                if (removeOriginalLows)
                    value = Filter(highPass, original, 4 * channel, Filter(highPass, original, 4 * channel + 2, value));
                frame[channel] = (float)(value + added);
            }
        }
    }

    // Zera os estados dos filtros, como num processador recém-criado.
    public void Reset()
    {
        Array.Clear(extraction);
        Array.Clear(harmonics);
        Array.Clear(original);
    }

    // Forma direta II transposta, como no equalizador paramétrico; dois estados a partir de `index`.
    private static double Filter(in ParametricBiquad section, double[] states, int index, double input)
    {
        ref double first = ref states[index];
        ref double second = ref states[index + 1];
        double output = section.B0 * input + first;
        first = section.B1 * input - section.A1 * output + second;
        second = section.B2 * input - section.A2 * output;
        return output;
    }
}
