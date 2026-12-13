namespace WaveStudio.Audio.Dsp;

// A imagem estéreo (F10-I7), a largura estéreo e os graves mono (F10-I9), o delay e o reverb (EFX-I14),
// o virtual bass e a normalização de loudness (EFX-I16) e o teto com lookahead (EFX-I18) são opcionais
// e ficam de fora quando nulos ou inativos; as chamadas existentes, sem esses argumentos, continuam com
// a mesma cadeia de antes.
internal sealed record PreviewEffectsSettings(ParametricEqualizerSettings Equalizer, CompressorSettings Compressor,
    LimiterSettings Limiter, StereoImageSettings? StereoImage = null, StereoWidthSettings? StereoWidth = null,
    StereoBassMonoSettings? StereoBassMono = null, PlaybackDelaySettings? Delay = null,
    PlaybackReverbSettings? Reverb = null, VirtualBassSettings? VirtualBass = null,
    LoudnessNormalizerSettings? Loudness = null, LookaheadCeilingSettings? LookaheadCeiling = null)
{
    internal bool Enabled => Equalizer.Enabled || Compressor.Enabled || Limiter.Enabled || HasStereoImage ||
        HasStereoWidth || HasStereoBassMono || HasDelay || HasReverb || HasVirtualBass || HasLoudness ||
        HasLookaheadCeiling;

    // O teto com lookahead ligado sempre atrasa a saída (o lookahead mínimo, 0,5 ms, ainda é mais de
    // um quadro) e segura o pico, por isso basta o Enabled. Os caminhos de reprodução ainda o recusam:
    // ver a limitação no comentário de `PreviewEffects`.
    internal bool HasLookaheadCeiling => LookaheadCeiling is { Enabled: true };

    // O virtual bass ligado sempre soma harmônicos (a intensidade mínima, −24 dB, ainda é diferente de
    // zero), e a normalização ligada sempre mede e mantém o teto; por isso basta o Enabled de cada uma.
    internal bool HasVirtualBass => VirtualBass is { Enabled: true };

    internal bool HasLoudness => Loudness is { Enabled: true };

    internal bool HasDelay => Delay is { IsActive: true };

    internal bool HasReverb => Reverb is { IsActive: true };

    internal bool HasStereoImage => StereoImage is { IsActive: true };

    internal bool HasStereoWidth => StereoWidth is { IsActive: true };

    internal bool HasStereoBassMono => StereoBassMono is { IsActive: true };
}

// Cada reprodução recebe estado novo. A dinâmica usa um ganho comum para os canais de um mesmo frame.
// Ordem: equalizador, virtual bass (EFX-I16), delay e reverb (EFX-I14, mono ou estéreo), imagem
// estéreo, largura estéreo e graves mono (as três só com dois canais), compressor, normalização de
// loudness (EFX-I16), nível, limitador e teto com lookahead (EFX-I18). O virtual bass vem logo depois do equalizador, como parte do
// som "seco": as repetições e o ambiente já carregam os harmônicos, e os graves mono, depois, não os
// mudam (ele soma os mesmos harmônicos nos dois canais, a partir do central). A normalização vem
// depois do compressor, para medir e ajustar o som já com a dinâmica final, e antes do nível, para que
// o nível digital da prévia continue sendo o último ajuste do usuário sobre um volume já normalizado;
// o teto próprio dela (sempre ligado) segura o pico do ganho que ela aplica, e o limitador final,
// quando ligado, ainda vê o resultado depois do nível. O virtual bass pode aumentar o pico (os
// harmônicos somam-se ao sinal), por isso também fica antes da dinâmica. Delay e reverb vêm logo
// depois do equalizador para que as etapas estéreo ajustem a imagem final, já com as repetições e o
// ambiente (somar em mono ou manter os graves em mono valem também para eles), e ficam antes da
// dinâmica porque podem aumentar muito o pico: as repetições do delay chegam a 1/(1 − realimentação)
// vezes o pico da entrada (10 vezes com 0,9) e a cauda do reverb fica abaixo de 5,76 vezes (ver EFX-I1
// e EFX-I4); o limitador, quando ligado, vê essa soma. Com PCM mono, o ping-pong do delay (que precisa
// de dois lados) é trocado pelo delay comum com os mesmos tempo, realimentação, mix e damping. As
// etapas estéreo vêm antes da dinâmica para que o compressor e o limitador vejam o sinal que de fato
// sai. A imagem não aumenta o pico (troca, crossfeed convexo e média mono), nem a largura com
// normalização; a largura sem normalização (até 2×) e os graves mono (o passa-altas do lateral muda a
// forma da onda) podem aumentá-lo, e por isso ficam antes do limitador. Mesmo sem limitador, cada caminho de reprodução protege a saída (corte em ±1 na prévia,
// normalização do pico do quadro na reprodução ao vivo). A largura vem antes dos graves mono, como
// recomendado na F10-I5: a correção de polaridade precisa acontecer antes de filtrar o lateral.
// Limitação da normalização (EFX-I16): como cada reprodução e cada publicação ao vivo criam a cadeia
// de novo, o histórico do integrado recomeça a cada uma; o primeiro ajuste só acontece depois de
// cerca de 3,3 s de sinal acima do portão (ver `LoudnessNormalizer.MinimumGatedBlocks`), então um
// clipe curto de prévia pode terminar sem ajuste.
// Teto com lookahead (EFX-I18): última etapa, depois do nível e do limitador, para que o teto valha
// sobre o que de fato sai, inclusive com o nível digital; ligado, toda amostra de saída fica dentro de
// ±teto (garantia do `PlaybackLookaheadLimiter`). Ele atrasa a saída de `LatencyFrames` quadros (os
// primeiros saem em silêncio) e, por isso, ainda não é ligado a nenhum caminho de reprodução: a prévia
// (`BoundedTestAudio`) e a reprodução ao vivo (`LivePlaybackEffects`) recusam ajustes com ele ligado
// até existir a compensação de latência — completar o fim do clipe na prévia e alinhar as duas
// cadeias no fade ao vivo, que hoje somaria sinais com atrasos diferentes. Sem ele, `LatencyFrames`
// é 0 e nada muda.
internal sealed class PreviewEffects
{
    private readonly ParametricEqualizer? equalizer;
    private readonly VirtualBass? virtualBass;
    private readonly PlaybackDelay? delay;
    private readonly PlaybackReverb? reverb;
    private readonly LoudnessNormalizer? loudness;
    // Um quadro para o virtual bass, o delay, o reverb, a normalização e o teto com lookahead, que
    // processam blocos intercalados; alocado só no construtor (o Process não aloca). Os cinco mantêm o
    // estado entre chamadas e não dependem do tamanho do bloco (a normalização e o teto medem e ajustam
    // quadro a quadro), então processar um quadro por vez dá o mesmo resultado que processar o bloco
    // inteiro.
    private readonly float[] frame;
    private readonly StereoImageProcessor? stereoImage;
    private readonly StereoWidthProcessor? stereoWidth;
    private readonly StereoBassMonoFilter? stereoBassMono;
    private readonly PeakCompressor? compressor;
    private readonly PeakLimiter? limiter;
    private readonly PlaybackLookaheadLimiter? lookaheadCeiling;
    private long sanitized;
    internal long SanitizedSamples => Volatile.Read(ref sanitized);
    internal long LimiterFrames => limiter?.LimitedFrames ?? 0;
    // Quadros em que o teto próprio da normalização de loudness reduziu o ganho (0 sem ela).
    internal long LoudnessLimitedFrames => loudness?.LimitedFrames ?? 0;
    // Quadros em que o teto com lookahead reduziu o ganho (0 sem ele) e o atraso que ele impõe à saída.
    internal long LookaheadCeilingFrames => lookaheadCeiling?.LimitedFrames ?? 0;
    internal int LatencyFrames => lookaheadCeiling?.LatencyFrames ?? 0;

    internal PreviewEffects(int rate, int channels, PreviewEffectsSettings settings)
    {
        if (settings.Equalizer.Enabled) equalizer = new(rate, channels, settings.Equalizer);
        if (settings.HasVirtualBass) virtualBass = new(rate, channels, settings.VirtualBass!);
        if (settings.HasDelay) delay = new(rate, channels, ForChannels(settings.Delay!, channels));
        if (settings.HasReverb) reverb = new(rate, channels, settings.Reverb!);
        if (settings.HasLoudness) loudness = new(rate, channels, settings.Loudness!);
        if (settings.HasLookaheadCeiling)
        {
            var ceiling = settings.LookaheadCeiling!;
            lookaheadCeiling = new(rate, channels, ceiling.Limiter, ceiling.LookaheadMs, ceiling.TruePeakDetection);
        }
        frame = new float[virtualBass is not null || delay is not null || reverb is not null || loudness is not null ||
            lookaheadCeiling is not null ? channels : 0];
        // Com um canal só não há imagem estéreo a ajustar: a etapa fica de fora e o mono passa igual.
        if (channels == 2 && settings.HasStereoImage) stereoImage = new(rate, settings.StereoImage!);
        if (channels == 2 && settings.HasStereoWidth) stereoWidth = new(settings.StereoWidth!);
        if (channels == 2 && settings.HasStereoBassMono) stereoBassMono = new(rate, settings.StereoBassMono!);
        if (settings.Compressor.Enabled) compressor = new(rate, settings.Compressor);
        if (settings.Limiter.Enabled) limiter = new(rate, settings.Limiter);
    }

    internal void Process(ref float left, ref float right, bool stereo, float level)
    {
        left = Sanitize(left);
        if (stereo) right = Sanitize(right);
        ProcessSanitized(ref left, ref right, stereo, level);
    }

    // O chamador já protegeu a entrada. Uma etapa anterior da cadeia pode ter aplicado ganho.
    internal void ProcessSanitized(ref float left, ref float right, bool stereo, float level)
    {
        if (equalizer is not null)
        {
            left = equalizer.Process(left, 0);
            if (stereo) right = equalizer.Process(right, 1);
        }
        if (virtualBass is not null || delay is not null || reverb is not null)
        {
            frame[0] = left;
            if (frame.Length == 2) frame[1] = right;
            virtualBass?.Process(frame);
            delay?.Process(frame);
            reverb?.Process(frame);
            left = frame[0];
            if (frame.Length == 2) right = frame[1];
        }
        if (stereo)
        {
            stereoImage?.ProcessFrame(ref left, ref right);
            stereoWidth?.ProcessFrame(ref left, ref right);
            stereoBassMono?.ProcessFrame(ref left, ref right);
        }
        compressor?.ProcessFrame(ref left, ref right);
        if (loudness is not null)
        {
            frame[0] = left;
            if (frame.Length == 2) frame[1] = right;
            loudness.Process(frame);
            left = frame[0];
            if (frame.Length == 2) right = frame[1];
        }
        left *= level;
        right *= level;
        limiter?.ProcessFrame(ref left, ref right);
        if (lookaheadCeiling is not null)
        {
            frame[0] = left;
            if (frame.Length == 2) frame[1] = right;
            lookaheadCeiling.Process(frame);
            left = frame[0];
            if (frame.Length == 2) right = frame[1];
        }
    }

    // O ping-pong precisa de dois lados; com um canal, o delay fica comum, com os demais ajustes iguais.
    private static PlaybackDelaySettings ForChannels(PlaybackDelaySettings settings, int channels) =>
        channels == 2 || !settings.PingPong ? settings
            : new(settings.Enabled, settings.DelayMs, settings.Feedback, settings.Mix, settings.DampingHz, pingPong: false);

    private float Sanitize(float sample)
    {
        if (PreviewDsp.IsValidSample(sample)) return sample;
        Interlocked.Increment(ref sanitized);
        return 0;
    }
}
