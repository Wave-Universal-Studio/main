namespace WaveStudio.Audio.Dsp;

// Ajustes dos graves mono (F10-I5). Desligado por padrão; o corte só vale quando ligado.
public sealed class StereoBassMonoSettings
{
    public const double MinimumCrossoverHz = 40;
    public const double MaximumCrossoverHz = 300;
    public const double DefaultCrossoverHz = 120;

    public static StereoBassMonoSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Corte do passa-altas aplicado só ao lateral (side): abaixo dele a diferença entre os
    // canais cai 24 dB por oitava e os graves ficam centralizados (mono); no corte, −6 dB.
    public double CrossoverHz { get; }

    public bool IsActive => Enabled;

    public StereoBassMonoSettings(bool enabled, double crossoverHz = DefaultCrossoverHz)
    {
        PreviewDsp.ValidateRange(crossoverHz, MinimumCrossoverHz, MaximumCrossoverHz);
        Enabled = enabled;
        CrossoverHz = crossoverHz;
    }
}

// Graves mono sobre PCM estéreo intercalado (L, R) a 44,1/48 kHz: separa central
// M = (L + R)/2 e lateral S = (L − R)/2, passa só o lateral por um passa-altas Linkwitz-Riley
// de quarta ordem (dois biquads Butterworth de segunda ordem iguais, Q = 1/√2, pelas equações de
// Robert Bristow-Johnson já usadas no equalizador paramétrico) e recompõe L' = M + S' e
// R' = M − S'. O central passa intacto em qualquer frequência; o lateral cai 6 dB no corte e 24
// dB por oitava abaixo dele, então graves que só existem num canal ou em antifase saem iguais
// nos dois lados. Acima do corte o lateral volta ao ganho 1, mas com a fase girada pelo filtro
// em relação ao central (perto do corte a imagem muda um pouco; longe dele a rotação some).
// Complementa a largura estéreo (StereoWidthProcessor), que não filtra por frequência: sem
// inversão de polaridade, a ordem entre os dois não muda o resultado (ambos são lineares e só
// escalam ou filtram o lateral); com inversão, a correção de polaridade deve vir antes, então a
// ordem recomendada é largura e depois graves mono. O pico NÃO é limitado: o passa-altas muda a
// forma da onda do lateral (um quadrado só no lateral sai com cerca de 1,9 a 2,2 vezes o pico, e
// a norma L1 da resposta ao impulso do filtro, perto de 2,95, permite mais em sinais
// desfavoráveis), então a ligação futura precisa de teto ou limitador depois. Estados em double, alocados só no
// construtor; sem alocar no Process. Amostras inválidas (NaN, infinito ou fora de ±1e12) viram
// silêncio antes do filtro, mesmo com o efeito inativo; amostras válidas passam bit a bit
// intactas quando inativo. Processa só PCM em memória: não abre dispositivo, rota nem arquivo.
public sealed class StereoBassMonoFilter
{
    private const int Channels = 2;
    private const int Sections = 2;

    private readonly bool active;
    private readonly ParametricBiquad section;
    // Dois estados por seção, só do lateral.
    private readonly double[] states = new double[2 * Sections];

    public StereoBassMonoFilter(int sampleRate, StereoBassMonoSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);

        active = settings.IsActive;
        // Q padrão do equalizador paramétrico (1/√2): duas seções Butterworth iguais em cascata
        // formam o Linkwitz-Riley de quarta ordem.
        section = ParametricBiquad.Design(sampleRate,
            new ParametricFilterSettings(ParametricFilterType.HighPass, settings.CrossoverHz));
    }

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % Channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset += Channels)
            ProcessFrame(ref interleaved[offset], ref interleaved[offset + 1]);
    }

    // Processa um único quadro estéreo (L, R) no lugar, com as mesmas contas e o mesmo estado do
    // Process: chamar quadro a quadro dá o mesmo resultado, bit a bit, que processar o bloco
    // inteiro. Usado pela cadeia de efeitos avançados (F10-I9), que trabalha quadro a quadro.
    internal void ProcessFrame(ref float leftSample, ref float rightSample)
    {
        if (!PreviewDsp.IsValidSample(leftSample)) leftSample = 0;
        if (!PreviewDsp.IsValidSample(rightSample)) rightSample = 0;
        if (!active) return;

        double mid = ((double)leftSample + rightSample) / 2;
        double side = ((double)leftSample - rightSample) / 2;
        for (int i = 0; i < Sections; i++)
        {
            ref double first = ref states[2 * i];
            ref double second = ref states[2 * i + 1];
            // Forma direta II transposta, como no equalizador paramétrico.
            double filtered = section.B0 * side + first;
            first = section.B1 * side - section.A1 * filtered + second;
            second = section.B2 * side - section.A2 * filtered;
            side = filtered;
        }
        leftSample = (float)(mid + side);
        rightSample = (float)(mid - side);
    }

    // Zera os estados do filtro, como num processador recém-criado.
    public void Reset() => Array.Clear(states);
}
