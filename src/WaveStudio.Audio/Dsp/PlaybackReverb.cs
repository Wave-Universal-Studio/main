namespace WaveStudio.Audio.Dsp;

// Ajustes do reverb completo de reprodução (EFX-I5, terceiro incremento do reverb com ambientes
// do item 6 de NEXT_TASK): pré-atraso, reflexões iniciais (EFX-I3) e cauda difusa (EFX-I4)
// combinadas. Desligado por padrão; mix zero também é neutro.
public sealed class PlaybackReverbSettings
{
    public const double MinimumPreDelayMs = 0;
    public const double MaximumPreDelayMs = 100;

    public static PlaybackReverbSettings Off { get; } = new(false);

    public bool Enabled { get; }

    // Pré-atraso: tempo entre o som original e a chegada do reverb (reflexões e cauda), de 0 a
    // 100 ms (padrão 10 ms). Separa o original do ambiente, como a distância até as paredes.
    public double PreDelayMs { get; }

    // Tamanho do ambiente das reflexões iniciais (0,5 a 2; padrão 1), com o mesmo significado do
    // EFX-I3: multiplica os tempos das oito reflexões de cada lado.
    public double RoomSize { get; }

    // Tempo de decaimento (RT60) da cauda, de 0,2 a 10 s (padrão 1,5), como no EFX-I4.
    public double DecaySeconds { get; }

    // Damping opcional da cauda, de 500 Hz a 10 kHz (nulo por padrão), como no EFX-I4.
    public double? DampingHz { get; }

    // Equilíbrio de nível entre reflexões e cauda dentro do reverb: 0 só reflexões, 1 só cauda
    // (padrão 0,5, metade de cada).
    public double TailBalance { get; }

    // Proporção do reverb: 0 mantém só o original e 1 entrega só o reverb (padrão 0,25).
    public double Mix { get; }

    public bool IsActive => Enabled && Mix > 0;

    public PlaybackReverbSettings(bool enabled, double preDelayMs = 10, double roomSize = 1, double decaySeconds = 1.5,
        double? dampingHz = null, double tailBalance = .5, double mix = .25)
    {
        PreviewDsp.ValidateRange(preDelayMs, MinimumPreDelayMs, MaximumPreDelayMs);
        PreviewDsp.ValidateRange(roomSize, PlaybackEarlyReflectionsSettings.MinimumRoomSize, PlaybackEarlyReflectionsSettings.MaximumRoomSize);
        PreviewDsp.ValidateRange(decaySeconds, PlaybackReverbTailSettings.MinimumDecaySeconds, PlaybackReverbTailSettings.MaximumDecaySeconds);
        if (dampingHz is double cutoff)
            PreviewDsp.ValidateRange(cutoff, PlaybackReverbTailSettings.MinimumDampingHz, PlaybackReverbTailSettings.MaximumDampingHz, nameof(dampingHz));
        PreviewDsp.ValidateRange(tailBalance, 0, 1);
        PreviewDsp.ValidateRange(mix, 0, 1);
        Enabled = enabled;
        PreDelayMs = preDelayMs;
        RoomSize = roomSize;
        DecaySeconds = decaySeconds;
        DampingHz = dampingHz;
        TailBalance = tailBalance;
        Mix = mix;
    }
}

// Reverb completo de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, por canal e
// sem mistura entre canais. O original atrasado pelo pré-atraso, p[n] = x[n − P] com
// P = arredondamento de ms·taxa/1000 quadros (meio para longe do zero; P = 0 não atrasa), alimenta
// em paralelo as reflexões iniciais do EFX-I3 (só o sinal refletido, mix interno 1, com o tamanho
// do ambiente) e a cauda difusa do EFX-I4 (só a cauda, mix interno 1, com decay e damping). A
// saída é y[n] = (1 − mix)·x[n] + mix·((1 − b)·R[n] + b·C[n]), com b = `TailBalance`, R as
// reflexões e C a cauda de p.
// Equilíbrio de nível: reflexões e cauda têm ganho 1 no contínuo, então um contínuo sai com o
// mesmo nível depois que o reverb se forma, qualquer que seja o equilíbrio. Não há compensação
// automática do nível da cauda pelo decay: compensar a energia de um som curto (que cai com
// decays longos, ver EFX-I4) exigiria ganho maior que 1 no contínuo e pioraria o limite de pico
// abaixo; o equilíbrio fica explícito no ajuste `TailBalance`.
// Pico: com P o maior valor absoluto que o canal já teve, a saída fica abaixo de
// (1 − mix)·P + mix·((1 − b)·P + b·5,76·P) (as reflexões não passam do pico e a cauda fica abaixo
// de 5,76 vezes, ver EFX-I4); a ligação futura à reprodução precisa de teto ou limitador depois.
// Implementação: reaproveita os dois processadores já testados, sobre blocos internos de até 256
// quadros em buffers alocados só no construtor; o Process não aloca. As saídas intermediárias de
// reflexões e cauda são arredondadas para float antes da soma final (erro relativo da ordem de
// 1e-7). Depois que a entrada vira silêncio, a saída volta a zero exato (as reflexões zeram após
// a mais longa e a cauda zera valores abaixo de 1e-30, sem subnormais). Amostras inválidas (NaN,
// infinito ou fora de ±1e12) viram silêncio antes do pré-atraso, mesmo com o efeito inativo;
// amostras válidas passam bit a bit intactas quando inativo. O tamanho do ambiente muda só as
// reflexões; os tempos da cauda são fixos (o decay controla a duração dela). Processa só PCM em
// memória: não abre dispositivo, rota nem arquivo.
public sealed class PlaybackReverb
{
    private const int BlockFrames = 256;

    private readonly int channels;
    private readonly bool active;
    private readonly double dryGain;
    private readonly double reflectionsGain;
    private readonly double tailGain;
    private readonly PlaybackEarlyReflections reflections;
    private readonly PlaybackReverbTail tail;
    // Linha do pré-atraso, intercalada como o PCM: guarda os últimos P quadros.
    private readonly float[] preDelayLine;
    private readonly float[] reflectionsBlock;
    private readonly float[] tailBlock;
    private int preDelayPosition;

    public PlaybackReverb(int sampleRate, int channels, PlaybackReverbSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        active = settings.IsActive;
        dryGain = 1 - settings.Mix;
        reflectionsGain = settings.Mix * (1 - settings.TailBalance);
        tailGain = settings.Mix * settings.TailBalance;
        PreDelayFrames = (int)Math.Round(settings.PreDelayMs * sampleRate / 1000, MidpointRounding.AwayFromZero);

        // Inativo, os processadores internos ficam desligados (sem linhas) e os buffers vazios: o
        // Process retorna antes de usá-los.
        reflections = new PlaybackEarlyReflections(sampleRate, channels,
            active ? new PlaybackEarlyReflectionsSettings(true, settings.RoomSize, 1) : PlaybackEarlyReflectionsSettings.Off);
        tail = new PlaybackReverbTail(sampleRate, channels,
            active ? new PlaybackReverbTailSettings(true, settings.DecaySeconds, 1, settings.DampingHz) : PlaybackReverbTailSettings.Off);
        preDelayLine = new float[active ? PreDelayFrames * channels : 0];
        reflectionsBlock = new float[active ? BlockFrames * channels : 0];
        tailBlock = new float[active ? BlockFrames * channels : 0];
    }

    // Pré-atraso efetivo em quadros inteiros, já arredondado.
    public int PreDelayFrames { get; }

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

        int blockSamples = BlockFrames * channels;
        for (int start = 0; start < interleaved.Length; start += blockSamples)
        {
            Span<float> dry = interleaved.Slice(start, Math.Min(blockSamples, interleaved.Length - start));
            Span<float> reflected = reflectionsBlock.AsSpan(0, dry.Length);
            Span<float> diffuse = tailBlock.AsSpan(0, dry.Length);

            // Pré-atraso: a linha tem exatamente P quadros, então o quadro guardado na posição
            // atual é x[n − P]; o mesmo sinal atrasado vai para reflexões e cauda.
            for (int offset = 0; offset < dry.Length; offset += channels)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    float input = dry[offset + channel];
                    float delayed = input;
                    if (PreDelayFrames > 0)
                    {
                        int index = preDelayPosition * channels + channel;
                        delayed = preDelayLine[index];
                        preDelayLine[index] = input;
                    }
                    reflected[offset + channel] = delayed;
                    diffuse[offset + channel] = delayed;
                }
                if (PreDelayFrames > 0) preDelayPosition = preDelayPosition + 1 == PreDelayFrames ? 0 : preDelayPosition + 1;
            }

            reflections.Process(reflected);
            tail.Process(diffuse);

            for (int offset = 0; offset < dry.Length; offset++)
                dry[offset] = (float)(dryGain * dry[offset] + reflectionsGain * reflected[offset] + tailGain * diffuse[offset]);
        }
    }

    // Esvazia o pré-atraso, as reflexões e a cauda, como num processador recém-criado.
    public void Reset()
    {
        Array.Clear(preDelayLine);
        preDelayPosition = 0;
        reflections.Reset();
        tail.Reset();
    }
}
