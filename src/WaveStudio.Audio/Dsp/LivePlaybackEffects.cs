namespace WaveStudio.Audio.Dsp;

// Uma instância por fluxo. O controle prepara e publica a cadeia, e o owner de áudio detém seus estados.
internal sealed class LivePlaybackEffects
{
    private readonly int fadeFrames;
    private PreparedEffects? pending;
    private PreparedEffects active = PreparedEffects.Bypass;
    private PreparedEffects? destination;
    private int fadeFrame, warmUpFrames, boundToRender;
    private bool started;

    internal int SampleRate { get; }
    internal int Channels { get; }

    internal LivePlaybackEffects(int sampleRate, int channels)
    {
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();
        SampleRate = sampleRate;
        Channels = channels;
        fadeFrames = (int)Math.Ceiling(sampleRate * .005);
    }

    internal bool TryBindToRender() => Interlocked.CompareExchange(ref boundToRender, 1, 0) == 0;

    // Chamada de controle. O owner recebe somente cadeias completas; uma publicação nova substitui a pendente.
    internal void Publish(GraphicEqualizerSettings? graphic, PreviewEffectsSettings? advanced, bool bypass)
    {
        PreparedEffects prepared = PreparedEffects.Bypass;
        if (!bypass)
        {
            GraphicEqualizer? graphicEq = null;
            if (graphic is { Enabled: true })
            {
                if (advanced?.Equalizer.Enabled == true)
                    throw new ArgumentException(null, nameof(advanced));
                graphicEq = new GraphicEqualizer(SampleRate, Channels, graphic);
            }
            var advancedEffects = advanced is { Enabled: true } ? new PreviewEffects(SampleRate, Channels, advanced) : null;
            if (graphicEq is not null || advancedEffects is not null)
                prepared = new PreparedEffects(graphicEq, advancedEffects);
        }
        Interlocked.Exchange(ref pending, prepared);
    }

    // Chamada exclusiva do owner, com frames completos PCM float32 intercalados.
    internal void Process(Span<float> interleaved)
    {
        int channels = Channels;
        if (interleaved.Length % channels != 0)
            throw new ArgumentException(null, nameof(interleaved));
        if (interleaved.IsEmpty) return;

        if (!started)
        {
            // O primeiro pacote já respeita os efeitos selecionados antes de Start.
            active = Interlocked.Exchange(ref pending, null) ?? PreparedEffects.Bypass;
            started = true;
        }
        else StartFadeIfPending();
        bool stereo = channels == 2;
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            float left = SanitizeInput(interleaved[offset]);
            float right = stereo ? SanitizeInput(interleaved[offset + 1]) : 0;
            float outputLeft = left;
            float outputRight = right;
            active.Process(ref outputLeft, ref outputRight, stereo);
            if (destination is { } next)
            {
                next.Process(ref left, ref right, stereo);
                if (warmUpFrames > 0) warmUpFrames--;
                else
                {
                    // O mesmo peso vale para L/R. Os dois extremos da rampa usam uma cadeia inteira.
                    float newWeight = (float)fadeFrame / (fadeFrames - 1);
                    float oldWeight = 1 - newWeight;
                    outputLeft = outputLeft * oldWeight + left * newWeight;
                    outputRight = outputRight * oldWeight + right * newWeight;
                    if (++fadeFrame == fadeFrames)
                    {
                        active = next;
                        destination = null;
                        if (offset + channels < interleaved.Length)
                            StartFadeIfPending();
                    }
                }
            }

            interleaved[offset] = outputLeft;
            if (stereo) interleaved[offset + 1] = outputRight;
        }
    }

    private void StartFadeIfPending()
    {
        // Uma edição durante o preparo ou o fade fica pendente até o fim da transição em curso.
        if (destination is not null || Volatile.Read(ref pending) is null) return;
        var prepared = Interlocked.Exchange(ref pending, null);
        if (ReferenceEquals(prepared, active)) return;
        destination = prepared;
        // O teto com lookahead (EFX-I19) começa com LatencyFrames quadros de silêncio. A cadeia nova recebe
        // esses quadros antes do fade, enquanto só a antiga é ouvida. Com o mesmo atraso nas duas, o fade
        // soma sinais alinhados. Ligar, desligar ou mudar o lookahead desloca o som no tempo (no máximo cerca
        // de 20 ms), e o fade de 5 ms mistura as duas posições: não há clique, mas alinhar exigiria atrasar
        // sempre toda a reprodução.
        warmUpFrames = prepared!.LatencyFrames;
        fadeFrame = 0;
    }

    private static float SanitizeInput(float sample) => PreviewDsp.IsValidSample(sample) ? sample : 0;

    private sealed class PreparedEffects(GraphicEqualizer? graphic, PreviewEffects? advanced)
    {
        internal static PreparedEffects Bypass { get; } = new(null, null);
        internal int LatencyFrames { get; } = advanced?.LatencyFrames ?? 0;

        internal void Process(ref float left, ref float right, bool stereo)
        {
            if (graphic is not null)
            {
                left = graphic.Process(left, 0);
                if (stereo) right = graphic.Process(right, 1);
            }
            advanced?.ProcessSanitized(ref left, ref right, stereo, level: 1);

            // Cada lado do fade já sai protegido. Um pico em uma cadeia não domina toda a transição.
            if (!float.IsFinite(left)) left = 0;
            if (!float.IsFinite(right)) right = 0;
            float peak = MathF.Max(MathF.Abs(left), MathF.Abs(right));
            if (peak > 1)
            {
                left /= peak;
                right /= peak;
            }
        }
    }
}
