namespace WaveStudio.Audio.Dsp;

// Ajustes do delay de reprodução (EFX-I1, primeiro incremento do item 6 de NEXT_TASK: efeitos
// de reprodução; damping e ping-pong no EFX-I2). Desligado por padrão; mix zero também é neutro.
public sealed class PlaybackDelaySettings
{
    public const double MinimumDelayMs = 1;
    public const double MaximumDelayMs = 2000;
    public const double MaximumFeedback = .9;
    public const double MinimumDampingHz = 500;
    public const double MaximumDampingHz = 10000;

    public static PlaybackDelaySettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Tempo entre o som original e cada repetição, arredondado para o quadro inteiro mais próximo.
    public double DelayMs { get; }

    // Fração de cada repetição que volta para a linha de atraso: 0 deixa uma única repetição;
    // perto de 0,9 as repetições demoram a sumir (cada uma 0,9 vezes a anterior, cerca de −0,9 dB).
    public double Feedback { get; }

    // Proporção das repetições: 0 mantém só o original e 1 entrega só as repetições.
    public double Mix { get; }

    // Corte do passa-baixas de primeira ordem na realimentação (damping), de 500 Hz a 10 kHz;
    // nulo (padrão) deixa a realimentação sem filtro, como no EFX-I1. Cada nova repetição passa
    // mais uma vez pelo filtro, então as repetições ficam progressivamente mais abafadas.
    public double? DampingHz { get; }

    // Ping-pong: as repetições alternam entre esquerdo e direito. Só para PCM estéreo.
    public bool PingPong { get; }

    public bool IsActive => Enabled && Mix > 0;

    public PlaybackDelaySettings(bool enabled, double delayMs = 350, double feedback = .35, double mix = .3,
        double? dampingHz = null, bool pingPong = false)
    {
        PreviewDsp.ValidateRange(delayMs, MinimumDelayMs, MaximumDelayMs);
        PreviewDsp.ValidateRange(feedback, 0, MaximumFeedback);
        PreviewDsp.ValidateRange(mix, 0, 1);
        if (dampingHz is double cutoff)
            PreviewDsp.ValidateRange(cutoff, MinimumDampingHz, MaximumDampingHz, nameof(dampingHz));
        Enabled = enabled;
        DelayMs = delayMs;
        Feedback = feedback;
        Mix = mix;
        DampingHz = dampingHz;
        PingPong = pingPong;
    }
}

// Delay de reprodução com realimentação sobre PCM mono ou estéreo intercalado a 44,1/48 kHz.
// Cada canal tem a própria linha de atraso de D quadros inteiros, D = arredondamento de
// DelayMs·taxa/1000 (de 44 a 96.000 quadros). Sem ping-pong, não há mistura entre canais: a
// linha guarda w[n] = x[n] + f·r[n] e a saída é y[n] = (1 − mix)·x[n] + mix·w[n − D], em que
// r[n] é a realimentação. Sem damping, r[n] = w[n − D]: a primeira repetição chega D quadros
// depois com o nível do original e cada nova repetição vale f vezes a anterior (resposta ao
// impulso: 1 − mix em 0 e mix·f^(k−1) em k·D). Com damping (EFX-I2), r[n] é w[n − D] passado
// por um passa-baixas exponencial de primeira ordem, z[n] = z[n − 1] + a·(w[n − D] − z[n − 1]),
// a = 1 − e^(−2π·corte/taxa) (cerca de −3 dB no corte): a primeira repetição continua igual ao
// original e a k-ésima passa k − 1 vezes pelo filtro. A resposta ao impulso do filtro tem
// coeficientes positivos de soma 1 (ganho 1 no contínuo e nunca acima de 1), então o damping
// não aumenta o limite do pico. Com ping-pong (EFX-I2, só estéreo), a média (L + R)/2 entra só
// na linha esquerda e as realimentações se cruzam: w_L[n] = (x_L[n] + x_R[n])/2 + f·r_R[n] e
// w_R[n] = f·r_L[n]; as repetições alternam esquerda (D, 3D, ...) e direita (2D, 4D, ...), cada
// uma f vezes a anterior, e o som original de cada canal continua no próprio lado. Um som só de
// um lado repete com metade do nível (a média), e um som central repete com o nível original.
// Antes de completar o atraso, as repetições leem silêncio. Contas, linha e estados do filtro em
// double, alocados só no construtor; o Process não aloca. Valores da linha e do filtro abaixo de
// 1e-30 viram zero exato, para que as caudas longas não fiquem em números subnormais (lentos no
// processador) e o silêncio volte a ser zero. O pico NÃO é limitado: a soma das repetições chega
// a 1/(1 − f) vezes o pico da entrada (10 vezes com f = 0,9) em sinais que se repetem em fase
// com o atraso, então a ligação futura precisa de teto ou limitador depois. Sem modulação do
// atraso, sincronia com andamento nem ambientes; não é reverb. Amostras inválidas (NaN, infinito
// ou fora de ±1e12) viram silêncio antes da linha, mesmo com o efeito inativo; amostras válidas
// passam bit a bit intactas quando inativo. Ping-pong com PCM mono é recusado no construtor,
// mesmo com o efeito inativo. Processa só PCM em memória: não abre dispositivo, rota nem arquivo.
public sealed class PlaybackDelay
{
    private const double DenormalFloor = 1e-30;

    private readonly int channels;
    private readonly bool active;
    private readonly double dryGain;
    private readonly double wetGain;
    private readonly double feedback;
    private readonly bool damping;
    private readonly double dampingCoefficient;
    private readonly bool pingPong;
    private readonly double[] line;
    private readonly double[] dampingState;
    private int position;

    public PlaybackDelay(int sampleRate, int channels, PlaybackDelaySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();
        // Ping-pong precisa de dois lados.
        if (settings.PingPong && channels != 2) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        dryGain = 1 - settings.Mix;
        wetGain = settings.Mix;
        feedback = settings.Feedback;
        damping = settings.DampingHz is not null;
        dampingCoefficient = settings.DampingHz is double cutoff ? 1 - Math.Exp(-2 * Math.PI * cutoff / sampleRate) : 1;
        pingPong = settings.PingPong;
        // 1 ms a 44,1 kHz já dá 44 quadros, então D nunca é zero.
        DelayFrames = (int)Math.Round(settings.DelayMs * sampleRate / 1000, MidpointRounding.AwayFromZero);
        line = new double[active ? DelayFrames * channels : 0];
        dampingState = new double[channels];
    }

    // Atraso efetivo em quadros inteiros, já arredondado.
    public int DelayFrames { get; }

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
            // A linha tem exatamente D quadros: o valor guardado na posição atual é w[n − D].
            int frameStart = position * channels;
            if (pingPong)
            {
                ref float left = ref interleaved[offset];
                ref float right = ref interleaved[offset + 1];
                double delayedLeft = line[frameStart];
                double delayedRight = line[frameStart + 1];
                double returnLeft = Return(0, delayedLeft);
                double returnRight = Return(1, delayedRight);
                double inputLeft = left;
                double inputRight = right;

                line[frameStart] = Flush((inputLeft + inputRight) * .5 + feedback * returnRight);
                line[frameStart + 1] = Flush(feedback * returnLeft);
                left = (float)(dryGain * inputLeft + wetGain * delayedLeft);
                right = (float)(dryGain * inputRight + wetGain * delayedRight);
            }
            else
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    ref float sample = ref interleaved[offset + channel];
                    ref double stored = ref line[frameStart + channel];
                    double delayed = stored;
                    double input = sample;

                    stored = Flush(input + feedback * Return(channel, delayed));
                    sample = (float)(dryGain * input + wetGain * delayed);
                }
            }
            position = position + 1 == DelayFrames ? 0 : position + 1;
        }
    }

    // Esvazia a linha de atraso e o filtro da realimentação, como num processador recém-criado.
    public void Reset()
    {
        Array.Clear(line);
        Array.Clear(dampingState);
        position = 0;
    }

    // Realimentação do canal: a própria saída da linha sem damping, ou ela filtrada pelo
    // passa-baixas de primeira ordem do canal.
    private double Return(int channel, double delayed)
    {
        if (!damping) return delayed;
        ref double state = ref dampingState[channel];
        state = Flush(state + dampingCoefficient * (delayed - state));
        return state;
    }

    private static double Flush(double value) => Math.Abs(value) < DenormalFloor ? 0 : value;
}
