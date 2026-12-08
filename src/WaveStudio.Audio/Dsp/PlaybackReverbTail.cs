namespace WaveStudio.Audio.Dsp;

// Ajustes da cauda difusa do reverb de reprodução (EFX-I4, segundo incremento do reverb com
// ambientes do item 6 de NEXT_TASK, depois das reflexões iniciais do EFX-I3). Desligado por
// padrão; mix zero também é neutro.
public sealed class PlaybackReverbTailSettings
{
    public const double MinimumDecaySeconds = .2;
    public const double MaximumDecaySeconds = 10;
    public const double MinimumDampingHz = 500;
    public const double MaximumDampingHz = 10000;

    public static PlaybackReverbTailSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Tempo de decaimento (RT60): tempo para a cauda cair 60 dB depois que a entrada para, de
    // 0,2 a 10 s (padrão 1,5 s).
    public double DecaySeconds { get; }

    // Proporção da cauda: 0 mantém só o original e 1 entrega só a cauda.
    public double Mix { get; }

    // Corte do passa-baixas de primeira ordem na realimentação de cada pente (damping), de 500 Hz
    // a 10 kHz; nulo (padrão) deixa a realimentação sem filtro. Com damping, os agudos somem antes
    // dos graves, como num ambiente com superfícies que absorvem agudos.
    public double? DampingHz { get; }

    public bool IsActive => Enabled && Mix > 0;

    public PlaybackReverbTailSettings(bool enabled, double decaySeconds = 1.5, double mix = .25, double? dampingHz = null)
    {
        PreviewDsp.ValidateRange(decaySeconds, MinimumDecaySeconds, MaximumDecaySeconds);
        PreviewDsp.ValidateRange(mix, 0, 1);
        if (dampingHz is double cutoff)
            PreviewDsp.ValidateRange(cutoff, MinimumDampingHz, MaximumDampingHz, nameof(dampingHz));
        Enabled = enabled;
        DecaySeconds = decaySeconds;
        Mix = mix;
        DampingHz = dampingHz;
    }
}

// Cauda difusa do reverb de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, no
// formato clássico de Schroeder: quatro filtros pente com realimentação em paralelo seguidos de
// dois passa-tudo em série, por canal e sem mistura entre canais. Tempos dos pentes, em ms: 29,7,
// 37,1, 41,1 e 43,7 no esquerdo e 31,3, 35,9, 39,7 e 45,1 no direito; dos passa-tudo: 5 e 1,7 no
// esquerdo e 5,3 e 1,9 no direito (tempos diferentes por lado para as caudas não ficarem iguais
// nos dois ouvidos). Cada tempo vira d = arredondamento de ms·taxa/1000 quadros, meio para longe
// do zero; com PCM mono só os tempos do esquerdo são usados.
// Pente k: a linha de d_k quadros guarda w_k[n] = (1 − g_k)·x[n] + g_k·r_k[n] e a saída do pente
// é w_k[n − d_k]. Sem damping, r_k[n] = w_k[n − d_k]; com damping, r_k é w_k[n − d_k] passado
// por um passa-baixas exponencial de primeira ordem, z[n] = z[n − 1] + a·(w_k[n − d_k] − z[n − 1]),
// a = 1 − e^(−2π·corte/taxa) (o mesmo do delay do EFX-I2). A realimentação é
// g_k = 10^(−3·d_k/(taxa·decay)), então cada volta no pente perde exatamente a fração de 60 dB
// correspondente ao próprio atraso e todos os pentes caem 60 dB em `DecaySeconds`. A entrada de
// cada pente é multiplicada por (1 − g_k), o que dá ganho 1 no contínuo (com ou sem damping, já
// que o passa-baixas também tem ganho 1 no contínuo); como todos os coeficientes são positivos,
// a saída de cada pente nunca passa do pico da entrada. A média dos quatro pentes, s[n], passa
// pelos dois passa-tudo de ganho 0,7: v[n] = s[n] + 0,7·v[n − D] e saída v[n − D] − 0,7·v[n],
// que espalham os ecos dos pentes sem mudar o ganho no contínuo (1) nem a energia total.
// A saída é y[n] = (1 − mix)·x[n] + mix·cauda[n].
// Consequência da normalização: um contínuo sai com o mesmo nível depois que a cauda se forma,
// mas um som curto gera cauda mais baixa quanto mais longo o decay (a energia de cada pente vale
// (1 − g)/(1 + g) da entrada); o equilíbrio de nível entre reflexões e cauda fica para o
// incremento que combinar os dois. O pico NÃO é limitado só pelos pentes: os passa-tudo podem
// somar até 2,4 vezes o pico cada (1 + 2·0,7), então a cauda fica abaixo de 5,76 vezes o pico da
// entrada; a ligação futura precisa de teto ou limitador depois.
// Antes de completar cada atraso, as linhas leem silêncio. Contas, linhas e estados em double,
// alocados só no construtor; o Process não aloca. Valores das linhas e dos filtros abaixo de
// 1e-30 viram zero exato, para que a cauda não fique em números subnormais (lentos no
// processador) e o silêncio volte a ser zero. Amostras inválidas (NaN, infinito ou fora de ±1e12)
// viram silêncio antes das linhas, mesmo com o efeito inativo; amostras válidas passam bit a bit
// intactas quando inativo. Não é o reverb completo: sem pré-atraso, tamanho do ambiente, mistura
// entre canais nem combinação com as reflexões iniciais, que ficam para incrementos próprios.
// Processa só PCM em memória: não abre dispositivo, rota nem arquivo.
public sealed class PlaybackReverbTail
{
    public const double AllpassGain = .7;

    private const int CombCount = 4;
    private const int AllpassCount = 2;
    private const double DenormalFloor = 1e-30;

    private static readonly double[] LeftCombMs = [29.7, 37.1, 41.1, 43.7];
    private static readonly double[] RightCombMs = [31.3, 35.9, 39.7, 45.1];
    private static readonly double[] LeftAllpassMs = [5, 1.7];
    private static readonly double[] RightAllpassMs = [5.3, 1.9];

    private readonly int channels;
    private readonly bool active;
    private readonly double dryGain;
    private readonly double wetGain;
    private readonly bool damping;
    private readonly double dampingCoefficient;
    // Índice de cada pente: canal·4 + k; de cada passa-tudo: canal·2 + k.
    private readonly double[] combFeedbacks;
    private readonly double[][] combLines;
    private readonly int[] combPositions;
    private readonly double[] dampingState;
    private readonly double[][] allpassLines;
    private readonly int[] allpassPositions;

    public PlaybackReverbTail(int sampleRate, int channels, PlaybackReverbTailSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        dryGain = 1 - settings.Mix;
        wetGain = settings.Mix;
        damping = settings.DampingHz is not null;
        dampingCoefficient = settings.DampingHz is double cutoff ? 1 - Math.Exp(-2 * Math.PI * cutoff / sampleRate) : 1;

        int[] leftComb = ToFrames(LeftCombMs, sampleRate);
        int[] rightComb = ToFrames(RightCombMs, sampleRate);
        int[] leftAllpass = ToFrames(LeftAllpassMs, sampleRate);
        int[] rightAllpass = ToFrames(RightAllpassMs, sampleRate);
        double[] leftFeedback = ToFeedbacks(leftComb, sampleRate, settings.DecaySeconds);
        double[] rightFeedback = ToFeedbacks(rightComb, sampleRate, settings.DecaySeconds);
        LeftCombFrames = Array.AsReadOnly(leftComb);
        RightCombFrames = Array.AsReadOnly(rightComb);
        LeftAllpassFrames = Array.AsReadOnly(leftAllpass);
        RightAllpassFrames = Array.AsReadOnly(rightAllpass);
        LeftCombFeedbacks = Array.AsReadOnly(leftFeedback);
        RightCombFeedbacks = Array.AsReadOnly(rightFeedback);

        combFeedbacks = new double[channels * CombCount];
        combLines = new double[channels * CombCount][];
        combPositions = new int[channels * CombCount];
        dampingState = new double[channels * CombCount];
        allpassLines = new double[channels * AllpassCount][];
        allpassPositions = new int[channels * AllpassCount];
        for (int channel = 0; channel < channels; channel++)
        {
            int[] combFrames = channel == 0 ? leftComb : rightComb;
            double[] feedbacks = channel == 0 ? leftFeedback : rightFeedback;
            int[] allpassFrames = channel == 0 ? leftAllpass : rightAllpass;
            for (int comb = 0; comb < CombCount; comb++)
            {
                // Inativo não precisa de linha: o Process retorna antes de usá-la.
                combFeedbacks[channel * CombCount + comb] = feedbacks[comb];
                combLines[channel * CombCount + comb] = new double[active ? combFrames[comb] : 0];
            }
            for (int stage = 0; stage < AllpassCount; stage++)
                allpassLines[channel * AllpassCount + stage] = new double[active ? allpassFrames[stage] : 0];
        }
    }

    // Atrasos efetivos dos pentes e dos passa-tudo em quadros inteiros, já arredondados, e a
    // realimentação g_k de cada pente. Com PCM mono, só os do esquerdo são usados.
    public IReadOnlyList<int> LeftCombFrames { get; }

    public IReadOnlyList<int> RightCombFrames { get; }

    public IReadOnlyList<int> LeftAllpassFrames { get; }

    public IReadOnlyList<int> RightAllpassFrames { get; }

    public IReadOnlyList<double> LeftCombFeedbacks { get; }

    public IReadOnlyList<double> RightCombFeedbacks { get; }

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

        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                double input = sample;

                // Pentes em paralelo: cada linha tem exatamente d_k quadros, então o valor guardado
                // na posição atual é w_k[n − d_k].
                double sum = 0;
                for (int comb = 0; comb < CombCount; comb++)
                {
                    int index = channel * CombCount + comb;
                    double[] combLine = combLines[index];
                    ref int position = ref combPositions[index];
                    double delayed = combLine[position];
                    double feedback = combFeedbacks[index];

                    combLine[position] = Flush((1 - feedback) * input + feedback * Return(index, delayed));
                    position = position + 1 == combLine.Length ? 0 : position + 1;
                    sum += delayed;
                }

                // Passa-tudo em série sobre a média dos pentes.
                double value = sum / CombCount;
                for (int stage = 0; stage < AllpassCount; stage++)
                {
                    int index = channel * AllpassCount + stage;
                    double[] allpassLine = allpassLines[index];
                    ref int position = ref allpassPositions[index];
                    double delayed = allpassLine[position];
                    double stored = Flush(value + AllpassGain * delayed);

                    allpassLine[position] = stored;
                    position = position + 1 == allpassLine.Length ? 0 : position + 1;
                    value = delayed - AllpassGain * stored;
                }

                sample = (float)(dryGain * input + wetGain * value);
            }
        }
    }

    // Esvazia linhas e filtros, como num processador recém-criado.
    public void Reset()
    {
        foreach (double[] combLine in combLines) Array.Clear(combLine);
        foreach (double[] allpassLine in allpassLines) Array.Clear(allpassLine);
        Array.Clear(combPositions);
        Array.Clear(allpassPositions);
        Array.Clear(dampingState);
    }

    // Realimentação do pente: a própria saída da linha sem damping, ou ela filtrada pelo
    // passa-baixas de primeira ordem do pente.
    private double Return(int index, double delayed)
    {
        if (!damping) return delayed;
        ref double state = ref dampingState[index];
        state = Flush(state + dampingCoefficient * (delayed - state));
        return state;
    }

    private static int[] ToFrames(double[] ms, int sampleRate)
    {
        // O menor caso (1,7 ms a 44,1 kHz) já dá 75 quadros, então nenhum atraso é zero.
        var frames = new int[ms.Length];
        for (int index = 0; index < ms.Length; index++)
            frames[index] = (int)Math.Round(ms[index] * sampleRate / 1000, MidpointRounding.AwayFromZero);
        return frames;
    }

    private static double[] ToFeedbacks(int[] combFrames, int sampleRate, double decaySeconds)
    {
        // Com decay entre 0,2 e 10 s e atrasos de 29,7 a 45,1 ms, 0 < g < 1 sempre.
        var feedbacks = new double[combFrames.Length];
        for (int comb = 0; comb < combFrames.Length; comb++)
            feedbacks[comb] = Math.Pow(10, -3.0 * combFrames[comb] / (sampleRate * decaySeconds));
        return feedbacks;
    }

    private static double Flush(double value) => Math.Abs(value) < DenormalFloor ? 0 : value;
}
