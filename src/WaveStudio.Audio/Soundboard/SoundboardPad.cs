using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio.Soundboard;

// Como um pad reage ao clique ou atalho.
public enum SoundboardPlaybackMode
{
    // Cada disparo recomeça o som do início e ele toca até o fim.
    OneShot,
    // Repete sem pausa até um novo disparo, Stop ou Stop All.
    Loop,
    // Toca enquanto o botão ou atalho estiver pressionado; soltar interrompe com rampa.
    Hold,
    // Primeiro disparo inicia, o seguinte interrompe; termina sozinho no fim do som.
    Toggle,
}

// Estado visível de um pad para a interface.
public enum SoundboardPadState
{
    Empty,
    Idle,
    Playing,
    Paused,
}

// Resultado de cada comando; nenhum comando lança exceção por estado, só por argumento inválido.
public enum SoundboardCommandResult
{
    Ignored,
    Started,
    Restarted,
    Stopped,
    Paused,
    Resumed,
    VoiceLimit,
}

// Configuração imutável de um pad. Volume só atenua (0 dB é neutro, sem boost), como os
// demais controles de reprodução do projeto; grupo exclusivo nulo significa sem grupo.
public sealed class SoundboardPad
{
    public const double MinimumVolumeDb = -60;
    public const int MaximumExclusiveGroup = 64;

    public SoundboardClip Clip { get; }
    public SoundboardPlaybackMode Mode { get; }
    public double VolumeDb { get; }
    public int? ExclusiveGroup { get; }

    internal float Gain { get; }

    public SoundboardPad(SoundboardClip clip, SoundboardPlaybackMode mode = SoundboardPlaybackMode.OneShot,
        double volumeDb = 0, int? exclusiveGroup = null)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        PreviewDsp.ValidateRange(volumeDb, MinimumVolumeDb, 0);
        if (exclusiveGroup is < 1 or > MaximumExclusiveGroup)
            throw new ArgumentOutOfRangeException(nameof(exclusiveGroup));

        Clip = clip;
        Mode = mode;
        VolumeDb = volumeDb;
        ExclusiveGroup = exclusiveGroup;
        Gain = (float)PreviewDsp.ToAmplitude(volumeDb);
    }
}

// Medidores de um bloco renderizado: pico após o teto, amostras limitadas pelo teto
// e vozes que produziram som no bloco (inclusive as que estavam em rampa de saída).
public readonly record struct SoundboardRenderMeters(float Peak, int ClippedSamples, int PlayingVoices);
