namespace WaveStudio.Audio.Dsp;

// Layouts multicanal aceitos pelo downmix (F10-I1). A ordem intercalada dos canais segue a
// do Windows (WAVEFORMATEXTENSIBLE): 5.1 = FL, FR, C, LFE, SL, SR (no Windows o par
// traseiro de KSAUDIO_SPEAKER_5POINT1 ocupa as mesmas posições); 7.1 = FL, FR, C, LFE,
// BL, BR, SL, SR (KSAUDIO_SPEAKER_7POINT1_SURROUND). O valor de cada item é o número de canais.
public enum SurroundLayout
{
    Surround51 = 6,
    Surround71 = 8
}

// Níveis do downmix para estéreo (F10-I1). Os padrões seguem a matriz da ITU-R BS.775:
// centro e surrounds a −3 dB (1/√2) e LFE descartado (0), com normalização ligada.
public sealed class SurroundDownmixSettings
{
    public static readonly double MinusThreeDecibels = 1 / Math.Sqrt(2);

    public static SurroundDownmixSettings Default { get; } = new();

    // Ganho linear do centro somado igualmente aos dois lados.
    public double CenterLevel { get; }

    // Ganho linear de cada canal surround (laterais e, no 7.1, traseiros) no lado correspondente.
    public double SurroundLevel { get; }

    // Ganho linear do LFE somado igualmente aos dois lados; 0 descarta o canal.
    public double LfeLevel { get; }

    // Divide cada lado pela soma dos ganhos que o compõem. Assim o pico da saída nunca passa
    // do maior pico entre os canais de entrada, mesmo com todos os canais em fase.
    public bool Normalize { get; }

    public SurroundDownmixSettings(
        double? centerLevel = null,
        double? surroundLevel = null,
        double lfeLevel = 0,
        bool normalize = true)
    {
        double center = centerLevel ?? MinusThreeDecibels;
        double surround = surroundLevel ?? MinusThreeDecibels;
        PreviewDsp.ValidateRange(center, 0, 1);
        PreviewDsp.ValidateRange(surround, 0, 1);
        PreviewDsp.ValidateRange(lfeLevel, 0, 1);
        CenterLevel = center;
        SurroundLevel = surround;
        LfeLevel = lfeLevel;
        Normalize = normalize;
    }
}

// Downmix de PCM 5.1 ou 7.1 intercalado para estéreo intercalado. Cada lado recebe o canal
// frontal correspondente com ganho 1, centro e LFE pelos seus níveis e os surrounds do mesmo
// lado pelo nível de surround; nenhum canal de um lado entra no outro. Sem estado entre
// blocos e sem alocar no Process. Amostras inválidas (NaN, infinito ou fora de ±1e12) contam
// como silêncio. Sem normalização o pico pode passar de ±1 e não é limitado aqui. A saída
// pode ser o início do mesmo buffer da entrada, pois cada quadro é lido antes de ser escrito.
// Processa só PCM em memória: não abre dispositivo, rota nem arquivo, não cria canais
// físicos e não é virtualização binaural (HRTF).
public sealed class SurroundDownmixer
{
    private const int FrontLeft = 0;
    private const int FrontRight = 1;
    private const int Center = 2;
    private const int Lfe = 3;

    private readonly int channels;
    private readonly float[] leftWeights;
    private readonly float[] rightWeights;

    public SurroundDownmixer(SurroundLayout layout, SurroundDownmixSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (layout is not (SurroundLayout.Surround51 or SurroundLayout.Surround71))
            throw new NotSupportedException();

        channels = (int)layout;
        Layout = layout;
        double[] left = new double[channels];
        double[] right = new double[channels];
        left[FrontLeft] = 1;
        right[FrontRight] = 1;
        left[Center] = right[Center] = settings.CenterLevel;
        left[Lfe] = right[Lfe] = settings.LfeLevel;
        // Índices pares a partir do 4 são do lado esquerdo (SL ou BL) e ímpares do direito.
        for (int channel = 4; channel < channels; channel += 2)
        {
            left[channel] = settings.SurroundLevel;
            right[channel + 1] = settings.SurroundLevel;
        }

        // Os dois lados têm a mesma soma por simetria; ela vale pelo menos 1 (canal frontal).
        double scale = settings.Normalize ? 1 / left.Sum() : 1;
        leftWeights = new float[channels];
        rightWeights = new float[channels];
        for (int channel = 0; channel < channels; channel++)
        {
            leftWeights[channel] = (float)(left[channel] * scale);
            rightWeights[channel] = (float)(right[channel] * scale);
        }
    }

    public SurroundLayout Layout { get; }

    public int InputChannels => channels;

    // Peso efetivo (já normalizado, se for o caso) de um canal de entrada em cada lado.
    public float LeftWeight(int channel) => leftWeights[channel];

    public float RightWeight(int channel) => rightWeights[channel];

    // Converte input (quadros de InputChannels) em stereoOutput (2 amostras por quadro).
    public void Process(ReadOnlySpan<float> input, Span<float> stereoOutput)
    {
        if (input.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(input));
        int frames = input.Length / channels;
        if (stereoOutput.Length != frames * 2)
            throw new ArgumentException("A saída deve ter dois canais por frame da entrada.", nameof(stereoOutput));

        for (int frame = 0; frame < frames; frame++)
        {
            int offset = frame * channels;
            double left = 0;
            double right = 0;
            for (int channel = 0; channel < channels; channel++)
            {
                float sample = input[offset + channel];
                if (!PreviewDsp.IsValidSample(sample)) continue;
                left += sample * (double)leftWeights[channel];
                right += sample * (double)rightWeights[channel];
            }

            // A escrita vem depois da leitura do quadro inteiro, o que permite a saída no início
            // do mesmo buffer: o quadro f escreve em 2f e 2f+1, nunca adiante do que falta ler.
            stereoOutput[frame * 2] = (float)left;
            stereoOutput[frame * 2 + 1] = (float)right;
        }
    }
}
