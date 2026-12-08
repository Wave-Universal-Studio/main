namespace WaveStudio.Audio.Dsp;

// Ajustes da imagem estéreo de reprodução (F10-I2): troca L/R, crossfeed e mono. Tudo
// desligado por padrão; nível de crossfeed zero também é neutro.
public sealed class StereoImageSettings
{
    public const double MinimumCrossfeedCutoffHz = 300;
    public const double MaximumCrossfeedCutoffHz = 2000;
    public const double DefaultCrossfeedCutoffHz = 700;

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

    public bool HasCrossfeed => CrossfeedLevel > 0 && !Mono;

    public bool IsActive => SwapChannels || Mono || CrossfeedLevel > 0;

    public StereoImageSettings(
        bool swapChannels = false,
        double crossfeedLevel = 0,
        double crossfeedCutoffHz = DefaultCrossfeedCutoffHz,
        bool mono = false)
    {
        PreviewDsp.ValidateRange(crossfeedLevel, 0, 1);
        PreviewDsp.ValidateRange(crossfeedCutoffHz, MinimumCrossfeedCutoffHz, MaximumCrossfeedCutoffHz);
        SwapChannels = swapChannels;
        CrossfeedLevel = crossfeedLevel;
        CrossfeedCutoffHz = crossfeedCutoffHz;
        Mono = mono;
    }
}

// Imagem estéreo para reprodução: troca L/R, crossfeed e mono, nessa ordem, sobre PCM estéreo
// intercalado (L, R) a 44,1 ou 48 kHz. O crossfeed soma a cada lado o canal oposto passado por
// um passa-baixas exponencial de primeira ordem (coeficiente a = 1 − e^(−2π·corte/taxa), cerca
// de −3 dB no corte) e divide o resultado por 1 + nível, de modo que direto e cruzado formam uma
// combinação convexa: o pico da saída nunca passa do maior pico recebido desde a criação ou o
// último Reset, mesmo com os dois canais em fase. Não há atraso no caminho cruzado nesta versão
// (o atraso por canal fica para o Speaker Shifter). O mono é a média dos canais e cancela sinais
// em antifase, como qualquer soma mono. Estados em double, sem alocar no Process; cada estado
// guarda só o próprio canal de entrada. Amostras inválidas (NaN, infinito ou fora de ±1e12)
// viram silêncio antes de tudo, também nos estados, mesmo com o processador inativo; amostras
// válidas passam bit a bit intactas quando inativo. Processa só PCM em memória: não abre
// dispositivo, rota nem arquivo e não é virtualização binaural (HRTF).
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
    private double leftLowPass;
    private double rightLowPass;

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
    }

    // Coeficiente do passa-baixas do caminho cruzado: y += a·(x − y).
    public double CrossfeedCoefficient => coefficient;

    // Ganho do canal direto e do canal cruzado depois da divisão por 1 + nível (somam 1).
    public double DirectGain => directGain;

    public double CrossGain => crossGain;

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % Channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset += Channels)
        {
            ref float leftSample = ref interleaved[offset];
            ref float rightSample = ref interleaved[offset + 1];
            if (!PreviewDsp.IsValidSample(leftSample)) leftSample = 0;
            if (!PreviewDsp.IsValidSample(rightSample)) rightSample = 0;
            if (!active) continue;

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
                leftSample = (float)(directGain * left + crossGain * rightLowPass);
                rightSample = (float)(directGain * right + crossGain * leftLowPass);
            }
            else
            {
                leftSample = left;
                rightSample = right;
            }
        }
    }

    // Zera os estados do crossfeed, como num processador recém-criado.
    public void Reset()
    {
        leftLowPass = 0;
        rightLowPass = 0;
    }
}
