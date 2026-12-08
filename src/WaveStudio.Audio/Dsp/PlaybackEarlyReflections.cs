namespace WaveStudio.Audio.Dsp;

// Ajustes das reflexões iniciais do reverb de reprodução (EFX-I3, primeiro incremento do reverb
// com ambientes do item 6 de NEXT_TASK). Desligado por padrão; mix zero também é neutro.
public sealed class PlaybackEarlyReflectionsSettings
{
    public const double MinimumRoomSize = .5;
    public const double MaximumRoomSize = 2;

    public static PlaybackEarlyReflectionsSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Tamanho do ambiente: multiplica os tempos-base de todas as reflexões (0,5 a 2; 1 usa os
    // tempos-base de 7 a 71 ms).
    public double RoomSize { get; }

    // Proporção das reflexões: 0 mantém só o original e 1 entrega só as reflexões.
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public PlaybackEarlyReflectionsSettings(bool enabled, double roomSize = 1, double mix = .3)
    {
        PreviewDsp.ValidateRange(roomSize, MinimumRoomSize, MaximumRoomSize);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        RoomSize = roomSize;
        Mix = mix;
    }
}

// Reflexões iniciais do reverb de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz.
// Cada canal soma oito cópias atrasadas do próprio sinal (filtro FIR esparso, sem
// realimentação): y[n] = (1 − mix)·x[n] + mix·Σ g_k·x[n − d_k]. Os tempos-base, em ms com
// tamanho 1, são 7, 11, 17, 23, 31, 41, 53 e 67 no esquerdo e 9, 13, 19, 29, 37, 47, 59 e 71 no
// direito (tempos diferentes por lado para as reflexões não chegarem juntas nos dois ouvidos);
// d_k = arredondamento de tempo·tamanho·taxa/1000 quadros, meio para longe do zero. Com PCM mono
// só os tempos do esquerdo são usados. Os níveis-base 1; 0,84; 0,71; 0,6; 0,5; 0,42; 0,35 e 0,3
// (iguais nos dois lados, decrescentes com o tempo) são normalizados pela soma (4,72), então
// Σ g_k = 1: um contínuo sai com o mesmo nível e, como os ganhos são positivos e não há mistura
// entre canais, o pico de saída de cada canal nunca passa do maior valor absoluto que esse canal
// teve nos últimos 71·tamanho ms (a soma dos pesos (1 − mix) + mix·Σ g_k é 1). Antes de completar
// cada atraso, as reflexões leem silêncio; depois que a entrada vira silêncio, a saída é zero
// exato após a reflexão mais longa (não há cauda recursiva nem números subnormais acumulados).
// Contas e linha em double, alocadas só no construtor; o Process não aloca. Amostras inválidas
// (NaN, infinito ou fora de ±1e12) viram silêncio antes da linha, mesmo com o efeito inativo;
// amostras válidas passam bit a bit intactas quando inativo. Não é o reverb completo: sem cauda
// difusa (decay), damping, pré-atraso nem mistura entre canais, que ficam para incrementos
// próprios. Processa só PCM em memória: não abre dispositivo, rota nem arquivo.
public sealed class PlaybackEarlyReflections
{
    private static readonly double[] LeftTapMs = [7, 11, 17, 23, 31, 41, 53, 67];
    private static readonly double[] RightTapMs = [9, 13, 19, 29, 37, 47, 59, 71];
    private static readonly double[] TapLevels = [1, .84, .71, .6, .5, .42, .35, .3];

    private readonly int channels;
    private readonly bool active;
    private readonly double dryGain;
    private readonly double[] wetGains;
    private readonly int[][] channelTapFrames;
    private readonly int lineFrames;
    private readonly double[] line;
    private int position;

    public PlaybackEarlyReflections(int sampleRate, int channels, PlaybackEarlyReflectionsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        dryGain = 1 - settings.Mix;

        double levelSum = 0;
        for (int tap = 0; tap < TapLevels.Length; tap++) levelSum += TapLevels[tap];
        wetGains = new double[TapLevels.Length];
        for (int tap = 0; tap < TapLevels.Length; tap++) wetGains[tap] = settings.Mix * TapLevels[tap] / levelSum;

        int[] left = ToFrames(LeftTapMs, settings.RoomSize, sampleRate);
        int[] right = ToFrames(RightTapMs, settings.RoomSize, sampleRate);
        LeftTapFrames = Array.AsReadOnly(left);
        RightTapFrames = Array.AsReadOnly(right);
        channelTapFrames = channels == 2 ? new[] { left, right } : new[] { left };

        // A linha de cada canal guarda o quadro atual e os d quadros anteriores do atraso mais
        // longo usado, então cada leitura cai sempre numa posição já escrita (ou em silêncio).
        int longest = 0;
        foreach (int[] frames in channelTapFrames) longest = Math.Max(longest, frames[^1]);
        lineFrames = longest + 1;
        line = new double[active ? lineFrames * channels : 0];
    }

    // Atrasos efetivos em quadros inteiros, já arredondados, do primeiro ao último reflexo de
    // cada lado. Com PCM mono, só os do esquerdo são usados.
    public IReadOnlyList<int> LeftTapFrames { get; }

    public IReadOnlyList<int> RightTapFrames { get; }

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
                int channelStart = channel * lineFrames;
                int[] frames = channelTapFrames[channel];
                line[channelStart + position] = input;

                double wet = 0;
                for (int tap = 0; tap < frames.Length; tap++)
                {
                    // 1 ≤ d ≤ lineFrames − 1, então uma volta basta para cair dentro da linha.
                    int index = position - frames[tap];
                    if (index < 0) index += lineFrames;
                    wet += wetGains[tap] * line[channelStart + index];
                }
                sample = (float)(dryGain * input + wet);
            }
            position = position + 1 == lineFrames ? 0 : position + 1;
        }
    }

    // Esvazia a linha, como num processador recém-criado.
    public void Reset()
    {
        Array.Clear(line);
        position = 0;
    }

    private static int[] ToFrames(double[] tapMs, double roomSize, int sampleRate)
    {
        // O menor caso (7 ms × 0,5 a 44,1 kHz) já dá 154 quadros, então nenhum atraso é zero.
        var frames = new int[tapMs.Length];
        for (int tap = 0; tap < tapMs.Length; tap++)
            frames[tap] = (int)Math.Round(tapMs[tap] * roomSize * sampleRate / 1000, MidpointRounding.AwayFromZero);
        return frames;
    }
}
