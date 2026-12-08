namespace WaveStudio.Audio.Dsp;

// Teto de saída dos efeitos de reprodução (EFX-I6 do item 6 de NEXT_TASK): limitador de pico
// sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, para ficar depois do delay (EFX-I1/I2) e
// do reverb (EFX-I3 a I5), cujo pico não é limitado. Reaproveita os ajustes públicos
// `LimiterSettings` (teto de −24 a 0 dBFS, padrão −1; release de 1 a 500 ms, padrão 80) e o
// `PeakLimiter` já testado na prévia e no microfone: ataque imediato (sem lookahead) e release
// exponencial, g[n] = min(teto/pico[n], 1 + (g[n − 1] − 1)·e^(−1/(release·taxa))), com pico[n] o
// maior valor absoluto do quadro atual. Em estéreo o ganho é o mesmo nos dois canais (ligado),
// então a imagem não se desloca quando um lado passa do teto; em mono só o próprio canal conta.
// Garantia: com o limitador ligado, toda amostra de saída fica dentro de ±`Ceiling` (o teto
// convertido para float, diferença relativa abaixo de 6e-8); uma trava final em ±`Ceiling` só
// absorve arredondamento de float e nunca atua de outra forma. Enquanto o sinal nunca passou do
// teto (desde a criação ou o último Reset), o ganho fica 1 e as amostras saem bit a bit intactas;
// depois de uma redução, o ganho volta a 1 só aos poucos, pelo release. Limitação: sem lookahead, o ataque
// imediato corta a forma de onda do quadro que passa do teto (pode gerar distorção audível em
// excessos grandes); o ajuste de nível dos efeitos continua sendo o caminho principal, e o teto é
// a proteção contra clipping. Amostras inválidas (NaN, infinito ou fora de ±1e12) viram silêncio
// antes do limitador, mesmo desligado; desligado, amostras válidas passam bit a bit intactas. Não
// aloca no Process nem no Reset. Processa só PCM em memória: não abre dispositivo, rota nem
// arquivo; sem UI, preferência ou ligação ao motor.
public sealed class PlaybackOutputLimiter
{
    private readonly int channels;
    private readonly bool enabled;
    private readonly PeakLimiter limiter;

    public PlaybackOutputLimiter(int sampleRate, int channels, LimiterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        enabled = settings.Enabled;
        Ceiling = (float)PreviewDsp.ToAmplitude(settings.CeilingDb);
        limiter = new PeakLimiter(sampleRate, settings);
    }

    // Teto efetivo em amplitude linear, já convertido para float.
    public float Ceiling { get; }

    // Quadros que exigiram redução pelo teto desde a criação ou o último Reset.
    public long LimitedFrames => limiter.LimitedFrames;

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
            // Em mono o segundo canal do limitador fica em silêncio e não influencia o pico.
            float left = interleaved[offset];
            float right = channels == 2 ? interleaved[offset + 1] : 0;
            limiter.ProcessFrame(ref left, ref right);
            interleaved[offset] = Clamp(left);
            if (channels == 2) interleaved[offset + 1] = Clamp(right);
        }
    }

    // Esvazia o estado (ganho volta a 1 e o contador zera), como num limitador recém-criado.
    public void Reset() => limiter.Reset();

    private float Clamp(float sample) => MathF.Abs(sample) > Ceiling ? MathF.CopySign(Ceiling, sample) : sample;
}
