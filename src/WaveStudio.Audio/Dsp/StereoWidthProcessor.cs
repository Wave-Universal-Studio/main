namespace WaveStudio.Audio.Dsp;

// Ajustes de largura estéreo e controle de fase (F10-I4). O padrão (`Off`) é neutro: largura 1,
// nenhuma polaridade invertida e normalização ligada (que só age com largura acima de 1).
public sealed class StereoWidthSettings
{
    public const double MinimumWidth = 0;
    public const double MaximumWidth = 2;
    public const double NeutralWidth = 1;

    public static StereoWidthSettings Off { get; } = new();

    // Multiplicador do canal lateral (side) em relação ao central (mid): 0 deixa a imagem mono,
    // 1 mantém a original e 2 dobra o lateral (expansão máxima).
    public double Width { get; }

    // Inverte a polaridade (multiplica por −1) do canal esquerdo ou direito antes da largura.
    // É o "controle de fase" dos requisitos; não troca os canais (isso é o StereoImageProcessor).
    public bool InvertLeftPolarity { get; }

    public bool InvertRightPolarity { get; }

    // Divide a saída por max(1, largura), para que o pico de cada quadro nunca passe do maior
    // valor absoluto entre os dois canais recebidos. Com largura até 1 não muda nada.
    public bool Normalize { get; }

    public bool HasWidthChange => Width != NeutralWidth;

    public bool IsActive => HasWidthChange || InvertLeftPolarity || InvertRightPolarity;

    public StereoWidthSettings(
        double width = NeutralWidth,
        bool invertLeftPolarity = false,
        bool invertRightPolarity = false,
        bool normalize = true)
    {
        PreviewDsp.ValidateRange(width, MinimumWidth, MaximumWidth);
        Width = width;
        InvertLeftPolarity = invertLeftPolarity;
        InvertRightPolarity = invertRightPolarity;
        Normalize = normalize;
    }
}

// Largura estéreo por mid/side e inversão de polaridade por canal sobre PCM estéreo intercalado
// (L, R). Primeiro a polaridade de cada canal é invertida, se pedido; depois a imagem é separada
// em central M = (L + R)/2 e lateral S = (L − R)/2 e recomposta como L' = (M + w·S)/g e
// R' = (M − w·S)/g, em que w é a largura e g = max(1, w) com normalização (1 sem ela). Na forma
// direta, L' = d·L + c·R e R' = c·L + d·R, com d = (1 + w)/(2g) e c = (1 − w)/(2g). Como
// |d| + |c| = max(1, w)/g, com normalização o pico de cada quadro de saída nunca passa do maior
// valor absoluto entre os dois canais daquele quadro; sem normalização e com largura acima de 1
// o ganho chega a w (2 no máximo) e não é limitado aqui, então a ligação futura precisa de teto
// ou limitador depois. Com normalização e largura acima de 1, o central cai 20·log10(w) dB (−6 dB
// em 2) enquanto o lateral fica igual: a soma mono L' + R' = 2M/g perde esse mesmo nível. Largura
// 0 é a média (L + R)/2 nos dois lados, igual ao mono do StereoImageProcessor. Não há filtro por
// frequência nesta versão (os graves também são alargados). Sem estado entre quadros e sem alocar
// no Process. Amostras inválidas (NaN, infinito ou fora de ±1e12) viram silêncio antes de tudo,
// mesmo com o processador inativo; amostras válidas passam bit a bit intactas quando inativo, e a
// inversão de polaridade sozinha (largura 1) é a negação exata da amostra. Processa só PCM em
// memória: não abre dispositivo, rota nem arquivo e não é virtualização binaural (HRTF).
public sealed class StereoWidthProcessor
{
    private const int Channels = 2;

    private readonly bool active;
    private readonly bool widthChange;
    private readonly bool invertLeft;
    private readonly bool invertRight;
    private readonly double normalizationGain;
    private readonly double directGain;
    private readonly double crossGain;

    public StereoWidthProcessor(StereoWidthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        active = settings.IsActive;
        widthChange = settings.HasWidthChange;
        invertLeft = settings.InvertLeftPolarity;
        invertRight = settings.InvertRightPolarity;
        normalizationGain = settings.Normalize ? Math.Max(1, settings.Width) : 1;
        directGain = (1 + settings.Width) / (2 * normalizationGain);
        crossGain = (1 - settings.Width) / (2 * normalizationGain);
    }

    // Divisor aplicado à saída: max(1, largura) com normalização, 1 sem ela.
    public double NormalizationGain => normalizationGain;

    // Peso do próprio canal (d) e do canal oposto (c) na forma direta, já normalizados.
    public double DirectGain => directGain;

    public double CrossGain => crossGain;

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % Channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset += Channels)
            ProcessFrame(ref interleaved[offset], ref interleaved[offset + 1]);
    }

    // Processa um único quadro estéreo (L, R) no lugar, com as mesmas contas do Process: chamar
    // quadro a quadro dá o mesmo resultado, bit a bit, que processar o bloco inteiro. Usado pela
    // cadeia de efeitos avançados (F10-I9), que trabalha quadro a quadro. Não há estado.
    internal void ProcessFrame(ref float leftSample, ref float rightSample)
    {
        if (!PreviewDsp.IsValidSample(leftSample)) leftSample = 0;
        if (!PreviewDsp.IsValidSample(rightSample)) rightSample = 0;
        if (!active) return;

        float left = invertLeft ? -leftSample : leftSample;
        float right = invertRight ? -rightSample : rightSample;

        if (widthChange)
        {
            // Forma direta da recomposição mid/side, calculada em double.
            leftSample = (float)(directGain * left + crossGain * right);
            rightSample = (float)(crossGain * left + directGain * right);
        }
        else
        {
            leftSample = left;
            rightSample = right;
        }
    }
}
