namespace WaveStudio.Audio.Dsp;

// Medidor de pico real (true peak, EFX-I10 do item 6 de NEXT_TASK) sobre PCM mono ou estéreo
// intercalado a 44,1/48 kHz. Só mede: não altera o áudio, não abre dispositivo, rota nem arquivo;
// sem UI, preferência ou ligação ao motor. Complementa o medidor de loudness (EFX-I7) e o teto
// (EFX-I6): o pico de amostra não vê os picos entre amostras que aparecem quando o sinal é
// reconstruído (conversor D/A, reamostragem ou codificação com perdas).
//
// Método no espírito do Anexo 2 da ITU-R BS.1770-4: sobreamostragem 4× por interpolação polifásica
// e pico absoluto dos valores interpolados, em dBTP. Os coeficientes são próprios do projeto, NÃO a
// tabela de 48 coeficientes do anexo: seno cardinal com janela de Kaiser (β = 7) de meia largura de
// 24 amostras, 48 coeficientes por fase, cada fase normalizada para ganho 1 em contínua. A fase 0
// é a própria amostra (não é calculada; entra pelo pico de amostra); as fases 1 a 3 interpolam a
// 1/4, 2/4 e 3/4 do intervalo. Erro de cada fase em relação ao atraso fracionário ideal: abaixo de
// 6e-4 (0,005 dB) até 0,4535 da taxa (20 kHz a 44,1 kHz), conferido por emulação em Python.
// Limitações:
// - Com 4×, um seno pode ser lido abaixo do pico verdadeiro em até 1 − cos(π·f/(4·taxa)) (−0,69 dB
//   perto de Nyquist); sinais musicais longos costumam ter picos perto dos pontos interpolados.
// - Os valores entre os quadros k e k + 1 só entram depois de processar o quadro k + 24
//   (`LatencyFrames`); o pico de amostra entra na hora. O último trecho de uma sequência só é
//   avaliado por completo com mais 24 quadros (por exemplo, silêncio).
// - Pode diferir alguns milésimos de dB de um medidor de referência com os coeficientes da norma;
//   a comparação com um medidor de referência depende do PC.
// Amostras inválidas (NaN, infinito ou fora de ±1e12) contam como silêncio; a entrada nunca é
// modificada. O filtro não tem realimentação, então silêncio mede zero exato. Não aloca no Process,
// no Reset nem ao ler as medidas.
public sealed class TruePeakMeter
{
    public const int OversamplingFactor = 4;
    public const int TapsPerPhase = 2 * LatencyFrames;
    public const int LatencyFrames = 24;
    public const double KaiserBeta = 7;

    // Coeficientes das fases 1 a 3, cada uma com TapsPerPhase valores na ordem do histórico (do
    // quadro mais antigo para o mais novo). Independem da taxa, então são calculados uma vez.
    internal static readonly double[] PhaseCoefficients = BuildCoefficients();

    private readonly int channels;
    // Histórico espelhado por canal (2 × TapsPerPhase): cada amostra é escrita em `i` e em
    // `i + TapsPerPhase`, e a janela atual é sempre contínua, sem conta de módulo por coeficiente.
    private readonly double[] history;
    private readonly double[] samplePeaks;
    private readonly double[] truePeaks;
    private int writeIndex;

    public TruePeakMeter(int sampleRate, int channels)
    {
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        history = new double[channels * 2 * TapsPerPhase];
        samplePeaks = new double[channels];
        truePeaks = new double[channels];
    }

    // Maior |amostra| em qualquer canal desde a criação ou o último Reset.
    public double SamplePeak => Max(samplePeaks);

    // Maior pico real (linear) em qualquer canal; nunca é menor que o pico de amostra.
    public double TruePeak => Max(truePeaks);

    // Pico real em dBTP (20·log10 do linear); −∞ enquanto só houve silêncio.
    public double TruePeakDbtp => ToDbtp(TruePeak);

    public double ChannelTruePeak(int channel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, channels);
        return truePeaks[channel];
    }

    public void Process(ReadOnlySpan<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        double[] coefficients = PhaseCoefficients;
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                float sample = interleaved[offset + channel];
                double input = PreviewDsp.IsValidSample(sample) ? sample : 0;
                int baseIndex = channel * 2 * TapsPerPhase;
                history[baseIndex + writeIndex] = input;
                history[baseIndex + writeIndex + TapsPerPhase] = input;

                double magnitude = Math.Abs(input);
                if (magnitude > samplePeaks[channel]) samplePeaks[channel] = magnitude;
                double peak = Math.Max(truePeaks[channel], magnitude);

                // Janela do quadro mais antigo ao recém-escrito; interpola entre os quadros que
                // estão LatencyFrames e LatencyFrames − 1 atrás do atual.
                var window = history.AsSpan(baseIndex + writeIndex + 1, TapsPerPhase);
                for (int phase = 0; phase < OversamplingFactor - 1; phase++)
                {
                    var taps = coefficients.AsSpan(phase * TapsPerPhase, TapsPerPhase);
                    double value = 0;
                    for (int tap = 0; tap < TapsPerPhase; tap++) value += taps[tap] * window[tap];
                    value = Math.Abs(value);
                    if (value > peak) peak = value;
                }
                truePeaks[channel] = peak;
            }

            if (++writeIndex == TapsPerPhase) writeIndex = 0;
        }
    }

    // Esvazia o histórico e os picos, como num medidor recém-criado.
    public void Reset()
    {
        Array.Clear(history);
        Array.Clear(samplePeaks);
        Array.Clear(truePeaks);
        writeIndex = 0;
    }

    internal static double ToDbtp(double linear) => linear > 0 ? 20 * Math.Log10(linear) : double.NegativeInfinity;

    private static double Max(double[] values)
    {
        double maximum = 0;
        foreach (double value in values) if (value > maximum) maximum = value;
        return maximum;
    }

    private static double[] BuildCoefficients()
    {
        var coefficients = new double[(OversamplingFactor - 1) * TapsPerPhase];
        double windowNorm = BesselI0(KaiserBeta);
        for (int phase = 1; phase < OversamplingFactor; phase++)
        {
            var taps = coefficients.AsSpan((phase - 1) * TapsPerPhase, TapsPerPhase);
            double sum = 0;
            for (int age = 0; age < TapsPerPhase; age++)
            {
                // `age` quadros atrás do mais novo; o ponto interpolado fica LatencyFrames − phase/4
                // quadros atrás dele, então a distância (em amostras) é t = age − LatencyFrames + phase/4.
                double t = age - LatencyFrames + (double)phase / OversamplingFactor;
                double ratio = t / LatencyFrames;
                double window = BesselI0(KaiserBeta * Math.Sqrt(Math.Max(0, 1 - ratio * ratio))) / windowNorm;
                double value = Math.Sin(Math.PI * t) / (Math.PI * t) * window;
                // Na ordem do histórico, o mais antigo (maior `age`) vem primeiro.
                taps[TapsPerPhase - 1 - age] = value;
                sum += value;
            }
            for (int tap = 0; tap < TapsPerPhase; tap++) taps[tap] /= sum;
        }
        return coefficients;
    }

    // Função de Bessel modificada de primeira espécie e ordem zero, pela série de potências.
    internal static double BesselI0(double x)
    {
        double sum = 1, term = 1, half = x / 2;
        for (int k = 1; k < 200; k++)
        {
            term *= half * half / ((double)k * k);
            sum += term;
            if (term < 1e-17 * sum) break;
        }
        return sum;
    }
}
