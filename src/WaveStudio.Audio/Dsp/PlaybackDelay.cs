namespace WaveStudio.Audio.Dsp;

// Ajustes do delay de reprodução (EFX-I1, primeiro incremento do item 6 de NEXT_TASK: efeitos
// de reprodução). Desligado por padrão; mix zero também é neutro.
public sealed class PlaybackDelaySettings
{
    public const double MinimumDelayMs = 1;
    public const double MaximumDelayMs = 2000;
    public const double MaximumFeedback = .9;

    public static PlaybackDelaySettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Tempo entre o som original e cada repetição, arredondado para o quadro inteiro mais próximo.
    public double DelayMs { get; }

    // Fração de cada repetição que volta para a linha de atraso: 0 deixa uma única repetição;
    // perto de 0,9 as repetições demoram a sumir (cada uma 0,9 vezes a anterior, cerca de −0,9 dB).
    public double Feedback { get; }

    // Proporção das repetições: 0 mantém só o original e 1 entrega só as repetições.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public PlaybackDelaySettings(bool enabled, double delayMs = 350, double feedback = .35, double mix = .3)
    {
        PreviewDsp.ValidateRange(delayMs, MinimumDelayMs, MaximumDelayMs);
        PreviewDsp.ValidateRange(feedback, 0, MaximumFeedback);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        DelayMs = delayMs;
        Feedback = feedback;
        Mix = mix;
    }
}

// Delay de reprodução com realimentação sobre PCM mono ou estéreo intercalado a 44,1/48 kHz.
// Cada canal tem a própria linha de atraso de D quadros inteiros, D = arredondamento de
// DelayMs·taxa/1000 (de 44 a 96.000 quadros), sem mistura entre canais. A linha guarda
// w[n] = x[n] + f·w[n − D] e a saída é y[n] = (1 − mix)·x[n] + mix·w[n − D]: a primeira
// repetição chega D quadros depois com o nível do original e cada nova repetição vale f vezes a
// anterior (resposta ao impulso: 1 − mix em 0 e mix·f^(k−1) em k·D). Antes de completar o
// atraso, as repetições leem silêncio. Contas e linha em double, alocada só no construtor; o
// Process não aloca. Valores da linha abaixo de 1e-30 viram zero exato, para que as caudas
// longas não fiquem em números subnormais (lentos no processador) e o silêncio volte a ser zero.
// O pico NÃO é limitado: a soma das repetições chega a 1/(1 − f) vezes o pico da entrada
// (10 vezes com f = 0,9) em sinais que se repetem em fase com o atraso, então a ligação futura
// precisa de teto ou limitador depois. Sem filtro na realimentação (damping), ping-pong entre
// canais, modulação do atraso nem ambientes; não é reverb. Amostras inválidas (NaN, infinito ou
// fora de ±1e12) viram silêncio antes da linha, mesmo com o efeito inativo; amostras válidas
// passam bit a bit intactas quando inativo. Processa só PCM em memória: não abre dispositivo,
// rota nem arquivo.
public sealed class PlaybackDelay
{
    private const double DenormalFloor = 1e-30;

    private readonly int channels;
    private readonly bool active;
    private readonly double dryGain;
    private readonly double wetGain;
    private readonly double feedback;
    private readonly double[] line;
    private int position;

    public PlaybackDelay(int sampleRate, int channels, PlaybackDelaySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        dryGain = 1 - settings.Mix;
        wetGain = settings.Mix;
        feedback = settings.Feedback;
        // 1 ms a 44,1 kHz já dá 44 quadros, então D nunca é zero.
        DelayFrames = (int)Math.Round(settings.DelayMs * sampleRate / 1000, MidpointRounding.AwayFromZero);
        line = new double[active ? DelayFrames * channels : 0];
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
            for (int channel = 0; channel < channels; channel++)
            {
                ref float sample = ref interleaved[offset + channel];
                ref double stored = ref line[frameStart + channel];
                double delayed = stored;
                double input = sample;

                double next = input + feedback * delayed;
                stored = Math.Abs(next) < DenormalFloor ? 0 : next;
                sample = (float)(dryGain * input + wetGain * delayed);
            }
            position = position + 1 == DelayFrames ? 0 : position + 1;
        }
    }

    // Esvazia a linha de atraso, como num processador recém-criado.
    public void Reset()
    {
        Array.Clear(line);
        position = 0;
    }
}
