namespace WaveStudio.Audio.Dsp;

// Ajustes da imagem estéreo de reprodução (F10-I2): troca L/R, crossfeed e mono. Tudo
// desligado por padrão; nível de crossfeed zero também é neutro. O atraso do caminho cruzado
// (F10-I6) é opcional e zero por padrão.
public sealed class StereoImageSettings
{
    public const double MinimumCrossfeedCutoffHz = 300;
    public const double MaximumCrossfeedCutoffHz = 2000;
    public const double DefaultCrossfeedCutoffHz = 700;

    // Atraso do caminho cruzado em microssegundos: de 0 (sem atraso, como na F10-I2) até 700 µs,
    // ordem da maior diferença de tempo entre as orelhas para um som vindo de um lado.
    public const double MinimumCrossfeedDelayMicroseconds = 0;
    public const double MaximumCrossfeedDelayMicroseconds = 700;
    public const double DefaultCrossfeedDelayMicroseconds = 0;

    public static StereoImageSettings Off { get; } = new();

    // Troca os canais: o que entra na esquerda sai na direita e vice-versa. É a "inversão
    // L/R" do plano; não inverte a polaridade (fase) de nenhum canal.
    public bool SwapChannels { get; }

    // Ganho linear, de 0 a 1, do canal oposto filtrado em relação ao canal direto. 0 desliga.
    public double CrossfeedLevel { get; }

    // Corte do passa-baixas de primeira ordem aplicado ao sinal que cruza para o outro lado:
    // só os graves e médios-graves cruzam, como acontece com alto-falantes no ambiente.
    public double CrossfeedCutoffHz { get; }

    // Soma os dois canais em mono, (L + R) / 2, nos dois lados. Com mono ligado, o crossfeed
    // não é aplicado (os dois lados já são iguais) e a troca L/R não muda o resultado.
    public bool Mono { get; }

    // Atraso do sinal que cruza para o outro lado, em microssegundos (F10-I6). Só vale com o
    // crossfeed ativo; sozinho, não liga o processador.
    public double CrossfeedDelayMicroseconds { get; }

    public bool HasCrossfeed => CrossfeedLevel > 0 && !Mono;

    public bool IsActive => SwapChannels || Mono || CrossfeedLevel > 0;

    public StereoImageSettings(
        bool swapChannels = false,
        double crossfeedLevel = 0,
        double crossfeedCutoffHz = DefaultCrossfeedCutoffHz,
        bool mono = false,
        double crossfeedDelayMicroseconds = DefaultCrossfeedDelayMicroseconds)
    {
        PreviewDsp.ValidateRange(crossfeedLevel, 0, 1);
        PreviewDsp.ValidateRange(crossfeedCutoffHz, MinimumCrossfeedCutoffHz, MaximumCrossfeedCutoffHz);
        PreviewDsp.ValidateRange(crossfeedDelayMicroseconds, MinimumCrossfeedDelayMicroseconds, MaximumCrossfeedDelayMicroseconds);
        SwapChannels = swapChannels;
        CrossfeedLevel = crossfeedLevel;
        CrossfeedCutoffHz = crossfeedCutoffHz;
        Mono = mono;
        CrossfeedDelayMicroseconds = crossfeedDelayMicroseconds;
    }
}

// Imagem estéreo para reprodução: troca L/R, crossfeed e mono, nessa ordem, sobre PCM estéreo
// intercalado (L, R) a 44,1 ou 48 kHz. O crossfeed soma a cada lado o canal oposto passado por
// um passa-baixas exponencial de primeira ordem (coeficiente a = 1 − e^(−2π·corte/taxa), cerca
// de −3 dB no corte) e divide o resultado por 1 + nível, de modo que direto e cruzado formam uma
// combinação convexa: o pico da saída nunca passa do maior pico recebido desde a criação ou o
// último Reset, mesmo com os dois canais em fase. Opcionalmente (F10-I6), o sinal cruzado chega
// atrasado de D quadros inteiros (o atraso em microssegundos convertido pela taxa e arredondado,
// meio para longe do zero): saída esquerda[n] = (L[n] + nível·PB(R)[n − D]) / (1 + nível), com
// silêncio antes do início; com D = 0 as contas são as mesmas da F10-I2, bit a bit. O atraso só
// adia valores já limitados pelo pico recebido, então a garantia do pico continua valendo. O mono
// é a média dos canais e cancela sinais em antifase, como qualquer soma mono. Estados em double,
// linhas de atraso alocadas no construtor, sem alocar no Process nem no Reset; cada estado guarda
// só o próprio canal de entrada. Amostras inválidas (NaN, infinito ou fora de ±1e12) viram
// silêncio antes de tudo, também nos estados, mesmo com o processador inativo; amostras válidas
// passam bit a bit intactas quando inativo. Processa só PCM em memória: não abre dispositivo,
// rota nem arquivo e não é virtualização binaural (HRTF): o atraso é o mesmo em todas as
// frequências e não há distinção frente/trás nem elevação.
public sealed class StereoImageProcessor
{
    private const int Channels = 2;

    private readonly bool active;
    private readonly bool swap;
    private readonly bool mono;
    private readonly bool crossfeed;
    private readonly double coefficient;
    private readonly double directGain;
    private readonly double crossGain;
    private readonly int delayFrames;
    private readonly double[] leftDelayLine;
    private readonly double[] rightDelayLine;
    private double leftLowPass;
    private double rightLowPass;
    private int delayIndex;

    public StereoImageProcessor(int sampleRate, StereoImageSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);

        active = settings.IsActive;
        swap = settings.SwapChannels;
        mono = settings.Mono;
        crossfeed = settings.HasCrossfeed;
        coefficient = 1 - Math.Exp(-2 * Math.PI * settings.CrossfeedCutoffHz / sampleRate);
        directGain = 1 / (1 + settings.CrossfeedLevel);
        crossGain = settings.CrossfeedLevel / (1 + settings.CrossfeedLevel);

        // O atraso só existe no caminho cruzado; sem crossfeed ativo não há linha de atraso.
        delayFrames = crossfeed
            ? (int)Math.Round(settings.CrossfeedDelayMicroseconds * sampleRate / 1_000_000, MidpointRounding.AwayFromZero)
            : 0;
        leftDelayLine = new double[delayFrames];
        rightDelayLine = new double[delayFrames];
    }

    // Coeficiente do passa-baixas do caminho cruzado: y += a·(x − y).
    public double CrossfeedCoefficient => coefficient;

    // Ganho do canal direto e do canal cruzado depois da divisão por 1 + nível (somam 1).
    public double DirectGain => directGain;

    public double CrossGain => crossGain;

    // Atraso do caminho cruzado em quadros inteiros (0 sem crossfeed ativo). O canal direto não
    // é atrasado.
    public int CrossfeedDelayFrames => delayFrames;

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % Channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset += Channels)
            ProcessFrame(ref interleaved[offset], ref interleaved[offset + 1]);
    }

    // Processa um único quadro estéreo (L, R) no lugar, com as mesmas contas e o mesmo estado do
    // Process: chamar quadro a quadro dá o mesmo resultado, bit a bit, que processar o bloco
    // inteiro. Usado pela cadeia de efeitos avançados (F10-I7), que trabalha quadro a quadro.
    internal void ProcessFrame(ref float leftSample, ref float rightSample)
    {
        if (!PreviewDsp.IsValidSample(leftSample)) leftSample = 0;
        if (!PreviewDsp.IsValidSample(rightSample)) rightSample = 0;
        if (!active) return;

        float left = swap ? rightSample : leftSample;
        float right = swap ? leftSample : rightSample;

        if (mono)
        {
            float sum = (float)(.5 * left + .5 * right);
            leftSample = sum;
            rightSample = sum;
        }
        else if (crossfeed)
        {
            // Cada estado acompanha só o próprio canal; o lado oposto o recebe filtrado.
            leftLowPass += coefficient * (left - leftLowPass);
            rightLowPass += coefficient * (right - rightLowPass);
            double crossToLeft = rightLowPass;
            double crossToRight = leftLowPass;
            if (delayFrames > 0)
            {
                // Linha circular: lê o valor filtrado de D quadros atrás antes de guardar o
                // atual na mesma posição.
                crossToLeft = rightDelayLine[delayIndex];
                crossToRight = leftDelayLine[delayIndex];
                rightDelayLine[delayIndex] = rightLowPass;
                leftDelayLine[delayIndex] = leftLowPass;
                if (++delayIndex == delayFrames) delayIndex = 0;
            }
            leftSample = (float)(directGain * left + crossGain * crossToLeft);
            rightSample = (float)(directGain * right + crossGain * crossToRight);
        }
        else
        {
            leftSample = left;
            rightSample = right;
        }
    }

    // Zera os estados do crossfeed e as linhas de atraso, como num processador recém-criado.
    public void Reset()
    {
        leftLowPass = 0;
        rightLowPass = 0;
        Array.Clear(leftDelayLine);
        Array.Clear(rightDelayLine);
        delayIndex = 0;
    }
}
