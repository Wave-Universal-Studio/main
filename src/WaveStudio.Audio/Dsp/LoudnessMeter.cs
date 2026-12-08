namespace WaveStudio.Audio.Dsp;

// Medidor de loudness (EFX-I7 do item 6 de NEXT_TASK) conforme ITU-R BS.1770-4 / EBU R128, sobre
// PCM mono ou estéreo intercalado a 44,1/48 kHz. Só mede: não altera o áudio, não abre
// dispositivo, rota nem arquivo; sem UI, preferência ou ligação ao motor. É a base para a futura
// normalização de loudness, que fica para um incremento próprio.
//
// Ponderação K: prateleira de agudos (+4 dB acima de ~1,7 kHz) seguida de passa-altas de ~38 Hz,
// as duas biquads calculadas para a taxa pelas fórmulas de projeto usadas pela libebur128 (MIT),
// que a 48 kHz reproduzem a tabela da BS.1770-4. Os filtros rodam em double por canal.
// Energia de um trecho: z = Σ_canais G·média(y²), com G = 1 para esquerdo e direito; em mono o único
// canal tem G = 1 (sem a compensação "dual mono" de +3 dB). Loudness = −0,691 + 10·log10(z) LUFS;
// energia zero (silêncio digital) dá −∞.
// - Momentâneo: últimos 400 ms; null antes de completar 400 ms.
// - Curto prazo: últimos 3 s; null antes de completar 3 s.
// - Integrado: blocos de 400 ms com 75% de sobreposição (um a cada 100 ms), portão absoluto de
//   −70 LUFS e portão relativo de −10 LU abaixo da média dos blocos que passaram pelo absoluto;
//   null enquanto nenhum bloco passou pelo portão absoluto (silêncio ou menos de 400 ms).
// A janela anda em sub-blocos de 100 ms (4.410 ou 4.800 quadros); um sub-bloco incompleto fica
// acumulado até o próximo Process e não entra nas medidas.
// Limitação de precisão do integrado: para não guardar todos os blocos (memória sem limite), os
// blocos que passam do portão absoluto vão para um histograma de 0,01 LU entre −70 e +10 LUFS com a
// contagem e a soma exata das energias de cada faixa; o portão relativo inclui inteira a faixa que
// contém o limiar, então um bloco até 0,01 LU abaixo do limiar relativo pode entrar. As médias são
// exatas em todo o resto. Blocos acima de +10 LUFS (amostras muito acima de ±1) ficam na última
// faixa. Amostras inválidas (NaN, infinito ou fora de ±1e12) contam como silêncio; a entrada nunca
// é modificada. Estados dos filtros abaixo de 1e-30 são zerados a cada sub-bloco (evita subnormais). Não aloca no Process, no Reset nem ao ler as medidas.
//
// Faixa de loudness (LRA, EFX-I11), conforme EBU Tech 3342: a cada sub-bloco de 100 ms, depois de
// completar 3 s, o valor de curto prazo (janela de 3 s) entra na distribuição se passar pelo portão
// absoluto de −70 LUFS; o portão relativo fica 20 LU abaixo da média (em energia, exata) desses
// valores; LRA = percentil 95 − percentil 10 dos valores restantes, em LU. Os percentis seguem a
// regra de posição da libebur128 (MIT): na lista ordenada de n valores, os índices
// arredondados de (n − 1)·0,10 e (n − 1)·0,95. null enquanto nenhum valor de curto prazo passou
// pelo portão absoluto. Mesma limitação de precisão do integrado: os valores vão para um segundo
// histograma de 0,01 LU entre −70 e +10 LUFS; o portão relativo inclui inteira a faixa do limiar
// (um valor até 0,01 LU abaixo dele pode entrar e mudar a contagem) e cada percentil lê a média
// exata (em energia) dos valores da faixa em que cai, então, com a mesma lista de valores, o erro
// de cada percentil fica abaixo de 0,01 LU e o da LRA abaixo de 0,02 LU. Valores acima de +10 LUFS
// ficam na última faixa. Ler a LRA também não aloca (percorre só o histograma dela).
public sealed class LoudnessMeter
{
    // Portão absoluto (−70 LUFS) em energia: −0,691 + 10·log10(z) > −70.
    internal static readonly double AbsoluteGateEnergy = Math.Pow(10, (-70 + .691) / 10);

    private const int ShortTermSubBlocks = 30;
    private const int MomentarySubBlocks = 4;
    private const double HistogramFloorLufs = -70;
    private const int HistogramBinsPerLu = 100;
    private const int HistogramBins = 80 * HistogramBinsPerLu;

    private readonly int channels;
    private readonly int subBlockFrames;
    private readonly Biquad shelf;
    private readonly Biquad highPass;
    // Estados da forma direta II transposta: [canal·4 + 0..1] prateleira, [canal·4 + 2..3] passa-altas.
    private readonly double[] state;
    private readonly double[] squareSums;
    private readonly double[] subBlockEnergies = new double[ShortTermSubBlocks];
    private readonly long[] histogramCounts = new long[HistogramBins];
    private readonly double[] histogramEnergies = new double[HistogramBins];
    private int framesInSubBlock;
    private long completedSubBlocks;
    private long gatedBlocks;
    private double gatedEnergySum;
    // Distribuição dos valores de curto prazo para a LRA (mesmo formato do histograma do integrado).
    private readonly long[] rangeCounts = new long[HistogramBins];
    private readonly double[] rangeEnergies = new double[HistogramBins];
    private long gatedShortTermValues;
    private double gatedShortTermEnergySum;

    public LoudnessMeter(int sampleRate, int channels)
    {
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        subBlockFrames = sampleRate / 10;
        shelf = ShelfCoefficients(sampleRate);
        highPass = HighPassCoefficients(sampleRate);
        state = new double[channels * 4];
        squareSums = new double[channels];
    }

    // Blocos de 400 ms concluídos desde a criação ou o último Reset, inclusive os barrados pelo portão.
    public long Blocks => Math.Max(0, completedSubBlocks - (MomentarySubBlocks - 1));

    // Blocos de 400 ms que passaram pelo portão absoluto de −70 LUFS.
    public long GatedBlocks => gatedBlocks;

    public double? MomentaryLufs => completedSubBlocks < MomentarySubBlocks ? null : ToLufs(RecentEnergy(MomentarySubBlocks));

    public double? ShortTermLufs => completedSubBlocks < ShortTermSubBlocks ? null : ToLufs(RecentEnergy(ShortTermSubBlocks));

    public double? IntegratedLufs
    {
        get
        {
            if (gatedBlocks == 0) return null;

            // Limiar relativo: média (exata) dos blocos acima de −70 LUFS, menos 10 LU.
            double relativeGate = ToLufs(gatedEnergySum / gatedBlocks) - 10;
            long count = 0;
            double energy = 0;
            for (int bin = BinOf(relativeGate); bin < HistogramBins; bin++)
            {
                count += histogramCounts[bin];
                energy += histogramEnergies[bin];
            }
            return ToLufs(energy / count);
        }
    }

    // Valores de curto prazo (um a cada 100 ms depois dos primeiros 3 s) que passaram pelo portão
    // absoluto de −70 LUFS e entram na distribuição da LRA.
    public long GatedShortTermValues => gatedShortTermValues;

    // Faixa de loudness (EBU Tech 3342) em LU; null enquanto nenhum valor de curto prazo passou pelo
    // portão absoluto.
    public double? LoudnessRangeLu
    {
        get
        {
            if (gatedShortTermValues == 0) return null;

            // Portão relativo: média (exata) dos valores acima de −70 LUFS, menos 20 LU.
            int first = BinOf(ToLufs(gatedShortTermEnergySum / gatedShortTermValues) - 20);
            long count = 0;
            for (int bin = first; bin < HistogramBins; bin++) count += rangeCounts[bin];

            // Mesma regra de posição da libebur128: (n − 1)·p + 0,5 truncado, na lista ordenada.
            long low = (long)((count - 1) * .10 + .5);
            long high = (long)((count - 1) * .95 + .5);
            return RangePercentile(first, high) - RangePercentile(first, low);
        }
    }

    public void Process(ReadOnlySpan<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                float sample = interleaved[offset + channel];
                double input = PreviewDsp.IsValidSample(sample) ? sample : 0;
                int s = channel * 4;
                double weighted = shelf.Run(input, ref state[s], ref state[s + 1]);
                double output = highPass.Run(weighted, ref state[s + 2], ref state[s + 3]);
                squareSums[channel] += output * output;
            }

            if (++framesInSubBlock == subBlockFrames) CompleteSubBlock();
        }
    }

    // Esvazia o estado (filtros, janelas e histograma), como num medidor recém-criado.
    public void Reset()
    {
        Array.Clear(state);
        Array.Clear(squareSums);
        Array.Clear(subBlockEnergies);
        Array.Clear(histogramCounts);
        Array.Clear(histogramEnergies);
        framesInSubBlock = 0;
        completedSubBlocks = 0;
        gatedBlocks = 0;
        gatedEnergySum = 0;
        Array.Clear(rangeCounts);
        Array.Clear(rangeEnergies);
        gatedShortTermValues = 0;
        gatedShortTermEnergySum = 0;
    }

    internal static double ToLufs(double energy) => energy > 0 ? -.691 + 10 * Math.Log10(energy) : double.NegativeInfinity;

    // Prateleira de agudos da ponderação K (estágio 1 da BS.1770-4).
    internal static Biquad ShelfCoefficients(int sampleRate)
    {
        const double frequency = 1681.974450955533;
        const double gainDb = 3.999843853973347;
        const double q = .7071752369554196;
        double k = Math.Tan(Math.PI * frequency / sampleRate);
        double vh = Math.Pow(10, gainDb / 20);
        double vb = Math.Pow(vh, .4996667741545416);
        double a0 = 1 + k / q + k * k;
        return new Biquad(
            (vh + vb * k / q + k * k) / a0,
            2 * (k * k - vh) / a0,
            (vh - vb * k / q + k * k) / a0,
            2 * (k * k - 1) / a0,
            (1 - k / q + k * k) / a0);
    }

    // Passa-altas da ponderação K (estágio 2, curva RLB da BS.1770-4); numerador 1, −2, 1.
    internal static Biquad HighPassCoefficients(int sampleRate)
    {
        const double frequency = 38.13547087602444;
        const double q = .5003270373238773;
        double k = Math.Tan(Math.PI * frequency / sampleRate);
        double a0 = 1 + k / q + k * k;
        return new Biquad(1, -2, 1, 2 * (k * k - 1) / a0, (1 - k / q + k * k) / a0);
    }

    private void CompleteSubBlock()
    {
        double energy = 0;
        for (int channel = 0; channel < channels; channel++)
        {
            energy += squareSums[channel] / subBlockFrames;
            squareSums[channel] = 0;
        }
        framesInSubBlock = 0;

        // Estados dos filtros abaixo de 1e-30 viram zero a cada sub-bloco: depois de um sinal, o
        // silêncio leva os estados ao decaimento até subnormais, que deixam a conta lenta e podem
        // ficar presos num ciclo; a diferença na energia (abaixo de 1e-60) não aparece nas medidas.
        for (int index = 0; index < state.Length; index++)
            if (Math.Abs(state[index]) < 1e-30) state[index] = 0;

        subBlockEnergies[(int)(completedSubBlocks % ShortTermSubBlocks)] = energy;
        completedSubBlocks++;
        if (completedSubBlocks < MomentarySubBlocks) return;

        // Valor de curto prazo (janela de 3 s) para a LRA, um a cada sub-bloco depois dos 3 s.
        if (completedSubBlocks >= ShortTermSubBlocks)
        {
            double shortTerm = RecentEnergy(ShortTermSubBlocks);
            if (shortTerm > AbsoluteGateEnergy)
            {
                int rangeBin = BinOf(ToLufs(shortTerm));
                rangeCounts[rangeBin]++;
                rangeEnergies[rangeBin] += shortTerm;
                gatedShortTermValues++;
                gatedShortTermEnergySum += shortTerm;
            }
        }

        // Bloco de 400 ms terminado agora (75% de sobreposição com o anterior).
        double block = RecentEnergy(MomentarySubBlocks);
        if (block <= AbsoluteGateEnergy) return;
        int bin = BinOf(ToLufs(block));
        histogramCounts[bin]++;
        histogramEnergies[bin] += block;
        gatedBlocks++;
        gatedEnergySum += block;
    }

    // Valor de curto prazo na posição `index` (a partir de 0) da lista ordenada dos valores que
    // passaram pelos dois portões, lido como a média em energia da faixa do histograma onde cai.
    private double RangePercentile(int firstBin, long index)
    {
        long seen = 0;
        for (int bin = firstBin; bin < HistogramBins; bin++)
        {
            seen += rangeCounts[bin];
            if (seen > index) return ToLufs(rangeEnergies[bin] / rangeCounts[bin]);
        }
        // Inalcançável: index < count, e count soma as mesmas faixas.
        throw new InvalidOperationException();
    }

    // Média dos últimos `count` sub-blocos, do mais antigo para o mais novo.
    private double RecentEnergy(int count)
    {
        double sum = 0;
        for (int back = count; back >= 1; back--)
            sum += subBlockEnergies[(int)((completedSubBlocks - back) % ShortTermSubBlocks)];
        return sum / count;
    }

    private static int BinOf(double lufs)
    {
        double position = Math.Floor((lufs - HistogramFloorLufs) * HistogramBinsPerLu);
        return position <= 0 ? 0 : position >= HistogramBins - 1 ? HistogramBins - 1 : (int)position;
    }

    // Biquad na forma direta II transposta: y = b0·x + z1; z1 = b1·x − a1·y + z2; z2 = b2·x − a2·y.
    internal readonly record struct Biquad(double B0, double B1, double B2, double A1, double A2)
    {
        public double Run(double input, ref double z1, ref double z2)
        {
            double output = B0 * input + z1;
            z1 = B1 * input - A1 * output + z2;
            z2 = B2 * input - A2 * output;
            return output;
        }
    }
}
