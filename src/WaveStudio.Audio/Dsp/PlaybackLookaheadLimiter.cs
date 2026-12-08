namespace WaveStudio.Audio.Dsp;

// Teto de saída com lookahead (EFX-I12 do item 6 de NEXT_TASK): limitador de pico sobre PCM mono
// ou estéreo intercalado a 44,1/48 kHz que atrasa o áudio em L quadros (lookahead de 0,5 a 20 ms,
// padrão 5, arredondado para quadros inteiros, meio para longe do zero) para começar a reduzir o
// ganho antes do pico chegar, em vez de cortar a forma de onda no próprio quadro como o
// `PlaybackOutputLimiter` (EFX-I6), que continua igual e sem latência. Reaproveita os ajustes
// públicos `LimiterSettings` (teto de −24 a 0 dBFS, padrão −1; release de 1 a 500 ms, padrão 80).
//
// Cálculo, com x[i] o quadro de entrada i e y[j] o quadro de saída j (y sai L quadros depois):
//   r[i] = min(1, teto/pico[i]), pico[i] = maior valor absoluto do quadro (estéreo ligado);
//   h[k] = min(r[k], …, r[k + L])  (mínimo deslizante que olha L quadros à frente);
//   b[j] = média de h[j − L], …, h[j]  (média móvel de L + 1 valores: rampa suave);
//   g[j] = min(b[j], 1 + (g[j − 1] − 1)·e^(−1/(release·taxa)), r[j]);  y[j] = x[j]·g[j].
// Cada h[k] da média cobre o quadro j (k ≤ j ≤ k + L), então b[j] ≤ r[j]: o ganho já chega ao
// valor necessário no próprio quadro do pico, e o mínimo com r[j] só torna essa garantia exata em
// double. A queda do ganho por quadro é no máximo (1 − menor h)/(L + 1) (rampa em L + 1 quadros),
// e a volta segue o release exponencial (ou a média, se ela subir mais devagar). Em estéreo o
// ganho é o mesmo nos dois canais, então a imagem não se desloca; em mono só o próprio canal
// conta. Garantia: ligado, toda amostra de saída fica dentro de ±`Ceiling`; uma trava final em
// ±`Ceiling` só absorve o arredondamento para float. Enquanto o sinal nunca passou do teto (desde
// a criação ou o último Reset), o ganho fica 1 exato e a saída é a entrada atrasada de L quadros,
// bit a bit (os L primeiros quadros saem em silêncio). A soma da média separa os valores iguais a
// 1 dos demais e volta a 1 exato quando a janela inteira volta a 1, sem deriva acumulada.
// Limitações: o pico é por amostra (picos entre amostras não são controlados; o `TruePeakMeter`
// pode servir de detector depois); a latência de L quadros precisa ser compensada por quem ligar o
// teto à reprodução. Amostras inválidas (NaN, infinito ou fora de ±1e12) viram silêncio antes do
// limitador, mesmo desligado; desligado, não há atraso (`LatencyFrames` = 0) e amostras válidas
// passam bit a bit intactas. Não aloca no Process nem no Reset. Processa só PCM em memória: não
// abre dispositivo, rota nem arquivo; sem UI, preferência ou ligação ao motor.
public sealed class PlaybackLookaheadLimiter
{
    public const double MinimumLookaheadMs = .5;
    public const double MaximumLookaheadMs = 20;
    public const double DefaultLookaheadMs = 5;

    private readonly int channels;
    private readonly bool enabled;
    private readonly double ceiling;
    private readonly double releaseCoefficient;
    private readonly int lookahead;

    // Linha de atraso do áudio (L quadros intercalados) e de r[i] dos mesmos quadros.
    private readonly float[] delayedSamples;
    private readonly double[] delayedRequired;
    private int delayPosition;

    // Fila monotônica (valores crescentes) para o mínimo deslizante de L + 1 valores de r.
    private readonly double[] minimumValues;
    private readonly long[] minimumFrames;
    private int minimumHead;
    private int minimumCount;

    // Janela circular de L + 1 valores de h para a média móvel; a soma guarda só os valores
    // diferentes de 1, com a contagem deles.
    private readonly double[] averageWindow;
    private int averagePosition;
    private int nonUnitCount;
    private double nonUnitSum;

    private long inputFrames;
    private double gain = 1;
    private long limitedFrames;

    public PlaybackLookaheadLimiter(int sampleRate, int channels, LimiterSettings settings,
        double lookaheadMs = DefaultLookaheadMs)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();
        PreviewDsp.ValidateRange(lookaheadMs, MinimumLookaheadMs, MaximumLookaheadMs);

        this.channels = channels;
        enabled = settings.Enabled;
        ceiling = PreviewDsp.ToAmplitude(settings.CeilingDb);
        Ceiling = (float)ceiling;
        releaseCoefficient = Math.Exp(-1 / (settings.ReleaseMs * .001 * sampleRate));
        lookahead = (int)Math.Round(lookaheadMs * .001 * sampleRate, MidpointRounding.AwayFromZero);

        delayedSamples = new float[lookahead * channels];
        delayedRequired = new double[lookahead];
        minimumValues = new double[lookahead + 1];
        minimumFrames = new long[lookahead + 1];
        averageWindow = new double[lookahead + 1];
        Reset();
    }

    // Teto efetivo em amplitude linear, já convertido para float.
    public float Ceiling { get; }

    // Atraso da saída em quadros: L com o limitador ligado, 0 desligado.
    public int LatencyFrames => enabled ? lookahead : 0;

    // Quadros de entrada que passaram do teto desde a criação ou o último Reset.
    public long LimitedFrames => Volatile.Read(ref limitedFrames);

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (!PreviewDsp.IsValidSample(sample)) sample = 0;
        }
        if (!enabled) return;

        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            float left = interleaved[offset];
            float right = channels == 2 ? interleaved[offset + 1] : 0;

            double peak = Math.Max(Math.Abs(left), Math.Abs(right));
            double required = 1;
            if (peak > ceiling)
            {
                required = ceiling / peak;
                Interlocked.Increment(ref limitedFrames);
            }

            double lookaheadMinimum = PushMinimum(required);
            double average = PushAverage(lookaheadMinimum);

            // Quadro que sai agora (entrou L quadros antes) e o r dele.
            int sampleIndex = delayPosition * channels;
            float outLeft = delayedSamples[sampleIndex];
            float outRight = channels == 2 ? delayedSamples[sampleIndex + 1] : 0;
            double outRequired = delayedRequired[delayPosition];
            delayedSamples[sampleIndex] = left;
            if (channels == 2) delayedSamples[sampleIndex + 1] = right;
            delayedRequired[delayPosition] = required;
            if (++delayPosition == lookahead) delayPosition = 0;

            gain = Math.Min(Math.Min(average, 1 + (gain - 1) * releaseCoefficient), outRequired);
            interleaved[offset] = Clamp((float)(outLeft * gain));
            if (channels == 2) interleaved[offset + 1] = Clamp((float)(outRight * gain));
            inputFrames++;
        }
    }

    // Esvazia o estado (linha de atraso em silêncio, ganho 1, contador zerado), como num limitador
    // recém-criado, sem alocar.
    public void Reset()
    {
        Array.Clear(delayedSamples);
        Array.Fill(delayedRequired, 1d);
        delayPosition = 0;
        minimumHead = 0;
        minimumCount = 0;
        Array.Fill(averageWindow, 1d);
        averagePosition = 0;
        nonUnitCount = 0;
        nonUnitSum = 0;
        inputFrames = 0;
        gain = 1;
        Interlocked.Exchange(ref limitedFrames, 0);
    }

    // Insere r[i] e devolve min(r[i − L], …, r[i]) = h[i − L]; quadros anteriores ao início valem 1
    // e nunca baixam o mínimo, porque r ≤ 1.
    private double PushMinimum(double required)
    {
        int capacity = minimumValues.Length;

        // Antes de inserir, sai da janela o quadro com índice ≤ i − (L + 1); os índices na fila
        // crescem um a um no máximo, então sai no máximo um por quadro e a fila nunca passa de
        // L + 1 valores.
        if (minimumCount > 0 && minimumFrames[minimumHead] <= inputFrames - capacity)
        {
            minimumHead = (minimumHead + 1) % capacity;
            minimumCount--;
        }
        while (minimumCount > 0)
        {
            int tail = (minimumHead + minimumCount - 1) % capacity;
            if (minimumValues[tail] < required) break;
            minimumCount--;
        }
        int slot = (minimumHead + minimumCount) % capacity;
        minimumValues[slot] = required;
        minimumFrames[slot] = inputFrames;
        minimumCount++;
        return minimumValues[minimumHead];
    }

    // Insere h e devolve a média dos últimos L + 1 valores; com a janela inteira em 1, devolve 1
    // exato.
    private double PushAverage(double value)
    {
        double removed = averageWindow[averagePosition];
        averageWindow[averagePosition] = value;
        if (++averagePosition == averageWindow.Length) averagePosition = 0;

        if (removed != 1)
        {
            nonUnitCount--;
            nonUnitSum -= removed;
        }
        if (value != 1)
        {
            nonUnitCount++;
            nonUnitSum += value;
        }
        if (nonUnitCount == 0)
        {
            nonUnitSum = 0;
            return 1;
        }
        // O arredondamento da soma corrente nunca leva a média abaixo de 0.
        return Math.Max(0, ((averageWindow.Length - nonUnitCount) + nonUnitSum) / averageWindow.Length);
    }

    private float Clamp(float sample) => MathF.Abs(sample) > Ceiling ? MathF.CopySign(Ceiling, sample) : sample;
}
