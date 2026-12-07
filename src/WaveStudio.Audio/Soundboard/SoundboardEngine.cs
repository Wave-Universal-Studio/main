using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio.Soundboard;

// Núcleo de reprodução dos pads (Fase 8, F8-I1). Mistura os sons disparados num bloco
// PCM float intercalado, sem dispositivo, rota ou interface: a ligação com o barramento
// AUX/SOUNDBOARD e com destinos escolhidos fica para incrementos seguintes.
//
// Garantias:
// - vozes pré-alocadas; Render e os comandos não alocam memória;
// - interromper, pausar e retomar usam rampa linear de 5 ms para evitar cliques;
// - volume dos pads e master só atenuam (0 dB neutro) e a saída passa por um teto
//   digital com contagem das amostras limitadas, sem esconder saturação;
// - motor parado ou sem pads produz silêncio exato.
//
// Não é seguro entre threads: o chamador serializa comandos e Render, como nos demais
// processadores DSP do projeto. A ponte com a thread de áudio vem com o roteamento.
public sealed class SoundboardEngine
{
    public const int MaximumPads = 64;
    public const int MaximumVoices = 32;
    public const int MaximumChannels = 8;
    public const double RampMilliseconds = 5;

    private readonly SoundboardPad?[] pads;
    private readonly bool[] held;
    private readonly Voice[] voices;
    private readonly float ceiling;
    private float masterCurrent = 1;
    private float masterTarget = 1;
    private float masterStep;
    private int masterRemaining;

    public int SampleRate { get; }
    public int Channels { get; }
    public int PadCount => pads.Length;
    public int VoiceCapacity => voices.Length;
    public int RampFrames { get; }
    public double MasterVolumeDb { get; private set; }

    // Vozes ocupadas, inclusive pausadas e em rampa de saída.
    public int ActiveVoices
    {
        get
        {
            int count = 0;
            foreach (var voice in voices)
                if (voice.Pad is not null) count++;
            return count;
        }
    }

    public SoundboardEngine(int sampleRate, int channels, int padCount = 16, int voiceCapacity = 16,
        double outputCeilingDb = 0)
    {
        PreviewDsp.ValidateRange(sampleRate, 8_000, 192_000);
        if (channels is < 1 or > MaximumChannels) throw new ArgumentOutOfRangeException(nameof(channels));
        if (padCount is < 1 or > MaximumPads) throw new ArgumentOutOfRangeException(nameof(padCount));
        if (voiceCapacity is < 1 or > MaximumVoices) throw new ArgumentOutOfRangeException(nameof(voiceCapacity));
        PreviewDsp.ValidateRange(outputCeilingDb, -24, 0);

        SampleRate = sampleRate;
        Channels = channels;
        RampFrames = Math.Max(1, (int)Math.Round(sampleRate * RampMilliseconds / 1000));
        pads = new SoundboardPad?[padCount];
        held = new bool[padCount];
        voices = new Voice[voiceCapacity];
        for (int i = 0; i < voices.Length; i++) voices[i] = new Voice();
        ceiling = (float)PreviewDsp.ToAmplitude(outputCeilingDb);
    }

    // Confere se o som pode tocar neste motor sem conversão: mesma taxa e canais iguais,
    // som mono (copiado para todos os canais) ou saída mono (média dos canais do som).
    public bool CanPlay(SoundboardClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return clip.SampleRate == SampleRate
            && (clip.Channels == Channels || clip.Channels == 1 || Channels == 1);
    }

    public SoundboardPad? GetPad(int index) => pads[ValidateIndex(index)];

    // Troca ou remove o pad. Se o anterior estava tocando, ele sai com rampa.
    public void SetPad(int index, SoundboardPad? pad)
    {
        ValidateIndex(index);
        if (pad is not null && !CanPlay(pad.Clip))
            throw new ArgumentException("O som precisa da mesma taxa do motor e de canais compatíveis.", nameof(pad));
        Stop(index);
        pads[index] = pad;
    }

    public SoundboardPadState GetState(int index)
    {
        if (pads[ValidateIndex(index)] is null) return SoundboardPadState.Empty;
        var primary = FindPrimary(index);
        if (primary is null) return SoundboardPadState.Idle;
        return primary.Paused || primary.PauseAtEnd ? SoundboardPadState.Paused : SoundboardPadState.Playing;
    }

    // Disparo (clique ou atalho pressionado). O efeito depende do modo do pad.
    public SoundboardCommandResult Press(int index)
    {
        var pad = pads[ValidateIndex(index)];
        if (pad is null) return SoundboardCommandResult.Ignored;
        var primary = FindPrimary(index);
        switch (pad.Mode)
        {
            case SoundboardPlaybackMode.Hold:
                // Repetição automática da tecla não reinicia o som enquanto ele toca.
                if (primary is not null && !primary.Paused && !primary.PauseAtEnd)
                {
                    held[index] = true;
                    return SoundboardCommandResult.Ignored;
                }
                break;
            case SoundboardPlaybackMode.Loop:
            case SoundboardPlaybackMode.Toggle:
                if (primary is not null)
                {
                    BeginStop(primary);
                    held[index] = false;
                    return SoundboardCommandResult.Stopped;
                }
                break;
        }

        var voice = AcquireVoice();
        if (voice is null) return SoundboardCommandResult.VoiceLimit;
        if (primary is not null) BeginStop(primary);
        if (pad.ExclusiveGroup is int group)
        {
            for (int other = 0; other < pads.Length; other++)
            {
                if (other == index || pads[other]?.ExclusiveGroup != group) continue;
                if (FindPrimary(other) is { } otherVoice) BeginStop(otherVoice);
                held[other] = false;
            }
        }
        voice.Start(index, pad, RampFrames);
        held[index] = pad.Mode == SoundboardPlaybackMode.Hold;
        return primary is null ? SoundboardCommandResult.Started : SoundboardCommandResult.Restarted;
    }

    // Soltura do botão ou atalho. Só tem efeito no modo Hold.
    public SoundboardCommandResult Release(int index)
    {
        var pad = pads[ValidateIndex(index)];
        bool wasHeld = held[index];
        held[index] = false;
        if (pad?.Mode != SoundboardPlaybackMode.Hold || !wasHeld) return SoundboardCommandResult.Ignored;
        var primary = FindPrimary(index);
        if (primary is null || primary.Paused || primary.PauseAtEnd) return SoundboardCommandResult.Ignored;
        BeginStop(primary);
        return SoundboardCommandResult.Stopped;
    }

    public SoundboardCommandResult Stop(int index)
    {
        ValidateIndex(index);
        held[index] = false;
        var primary = FindPrimary(index);
        if (primary is null) return SoundboardCommandResult.Ignored;
        BeginStop(primary);
        return SoundboardCommandResult.Stopped;
    }

    public SoundboardCommandResult Pause(int index)
    {
        ValidateIndex(index);
        var primary = FindPrimary(index);
        if (primary is null || primary.Paused || primary.PauseAtEnd) return SoundboardCommandResult.Ignored;
        primary.BeginFadeOut(pauseAtEnd: true);
        return SoundboardCommandResult.Paused;
    }

    public SoundboardCommandResult Resume(int index)
    {
        ValidateIndex(index);
        var primary = FindPrimary(index);
        if (primary is null || !(primary.Paused || primary.PauseAtEnd)) return SoundboardCommandResult.Ignored;
        primary.BeginFadeIn();
        return SoundboardCommandResult.Resumed;
    }

    // Interrompe todos os pads com rampa; pausados são descartados de imediato (já estão mudos).
    public void StopAll()
    {
        Array.Clear(held);
        foreach (var voice in voices)
            if (voice.Pad is not null) BeginStop(voice);
    }

    // Volume master do soundboard, só atenuação, aplicado com rampa para não gerar clique.
    public void SetMasterVolume(double volumeDb)
    {
        PreviewDsp.ValidateRange(volumeDb, SoundboardPad.MinimumVolumeDb, 0);
        MasterVolumeDb = volumeDb;
        masterTarget = (float)PreviewDsp.ToAmplitude(volumeDb);
        masterRemaining = RampFrames;
        masterStep = (masterTarget - masterCurrent) / RampFrames;
    }

    // Preenche o bloco (sobrescreve) com a mistura dos pads ativos.
    public SoundboardRenderMeters Render(Span<float> destination)
    {
        if (destination.Length % Channels != 0)
            throw new ArgumentException("O bloco precisa ter quadros completos.", nameof(destination));
        destination.Clear();
        int frames = destination.Length / Channels;
        int playing = 0;
        foreach (var voice in voices)
        {
            if (voice.Pad is null || voice.Paused) continue;
            if (voice.Mix(destination, frames, Channels) > 0) playing++;
        }

        float peak = 0;
        int clipped = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            if (masterRemaining > 0)
            {
                masterCurrent = --masterRemaining == 0 ? masterTarget : masterCurrent + masterStep;
            }
            var block = destination.Slice(frame * Channels, Channels);
            foreach (ref float sample in block)
            {
                float value = sample * masterCurrent;
                if (value > ceiling) { value = ceiling; clipped++; }
                else if (value < -ceiling) { value = -ceiling; clipped++; }
                sample = value;
                peak = Math.Max(peak, Math.Abs(value));
            }
        }
        return new SoundboardRenderMeters(peak, clipped, playing);
    }

    private int ValidateIndex(int index)
    {
        if ((uint)index >= (uint)pads.Length) throw new ArgumentOutOfRangeException(nameof(index));
        return index;
    }

    // Voz principal do pad: a que ainda não está saindo (tocando, pausada ou em rampa de pausa).
    private Voice? FindPrimary(int index)
    {
        foreach (var voice in voices)
            if (voice.Pad is not null && voice.PadIndex == index && !voice.Releasing) return voice;
        return null;
    }

    // Prefere voz livre; sem nenhuma, reaproveita a voz em rampa de saída mais baixa.
    private Voice? AcquireVoice()
    {
        Voice? quietestReleasing = null;
        foreach (var voice in voices)
        {
            if (voice.Pad is null) return voice;
            if (voice.Releasing && (quietestReleasing is null || voice.RampPosition < quietestReleasing.RampPosition))
                quietestReleasing = voice;
        }
        quietestReleasing?.Free();
        return quietestReleasing;
    }

    private static void BeginStop(Voice voice)
    {
        if (voice.Paused) voice.Free();
        else voice.BeginFadeOut(pauseAtEnd: false);
    }

    private sealed class Voice
    {
        private int rampFrames;
        private int rampDirection;

        public SoundboardPad? Pad { get; private set; }
        public int PadIndex { get; private set; } = -1;
        public int Position { get; private set; }
        public int RampPosition { get; private set; }
        public bool Paused { get; private set; }
        public bool PauseAtEnd { get; private set; }
        public bool Releasing => rampDirection < 0 && !PauseAtEnd;

        public void Start(int padIndex, SoundboardPad pad, int frames)
        {
            Pad = pad;
            PadIndex = padIndex;
            Position = 0;
            rampFrames = frames;
            RampPosition = frames;
            rampDirection = 0;
            Paused = false;
            PauseAtEnd = false;
        }

        public void BeginFadeOut(bool pauseAtEnd)
        {
            rampDirection = -1;
            PauseAtEnd = pauseAtEnd;
        }

        public void BeginFadeIn()
        {
            Paused = false;
            PauseAtEnd = false;
            rampDirection = 1;
        }

        public void Free()
        {
            Pad = null;
            PadIndex = -1;
            Paused = false;
            PauseAtEnd = false;
            rampDirection = 0;
        }

        // Soma a voz ao bloco; devolve quantos quadros produziu antes de terminar ou pausar.
        public int Mix(Span<float> destination, int frames, int channels)
        {
            var pad = Pad!;
            var clip = pad.Clip;
            var source = clip.Samples;
            int sourceChannels = clip.Channels;
            bool loop = pad.Mode == SoundboardPlaybackMode.Loop;
            int produced = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                // Fora de rampa o ganho é exatamente o do pad (0 dB preserva o PCM bit a bit).
                float gain = RampPosition == rampFrames ? pad.Gain : pad.Gain * RampPosition / rampFrames;
                int input = Position * sourceChannels;
                int output = frame * channels;
                if (sourceChannels == channels)
                {
                    for (int channel = 0; channel < channels; channel++)
                        destination[output + channel] += source[input + channel] * gain;
                }
                else if (sourceChannels == 1)
                {
                    float value = source[input] * gain;
                    for (int channel = 0; channel < channels; channel++)
                        destination[output + channel] += value;
                }
                else
                {
                    // Saída mono: média dos canais do som, sem somar acima do nível original.
                    float sum = 0;
                    for (int channel = 0; channel < sourceChannels; channel++) sum += source[input + channel];
                    destination[output] += sum / sourceChannels * gain;
                }
                produced++;
                Position++;

                if (rampDirection != 0)
                {
                    RampPosition += rampDirection;
                    if (RampPosition >= rampFrames)
                    {
                        RampPosition = rampFrames;
                        rampDirection = 0;
                    }
                    else if (RampPosition <= 0)
                    {
                        RampPosition = 0;
                        rampDirection = 0;
                        if (!PauseAtEnd || (Position >= clip.Frames && !loop))
                        {
                            // Parada pedida, ou a pausa coincidiu com o fim de um som que não repete.
                            Free();
                        }
                        else
                        {
                            PauseAtEnd = false;
                            Paused = true;
                            if (Position >= clip.Frames) Position = 0;
                        }
                        return produced;
                    }
                }

                if (Position >= clip.Frames)
                {
                    if (!loop)
                    {
                        Free();
                        return produced;
                    }
                    Position = 0;
                }
            }
            return produced;
        }
    }
}
