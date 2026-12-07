using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio.Soundboard;

// Edição não destrutiva dos sons dos pads (F8-I3). Cada operação devolve um novo
// SoundboardClip e nunca altera o original nem o arquivo de onde ele veio; a interface
// decide se substitui o som do pad. Posições e durações são em quadros para não haver
// arredondamento escondido; a conversão de tempo fica com quem chama.
public static class SoundboardClipEditing
{
    // Teto da normalização: o pico nunca passa de 0 dBFS e não desce abaixo de -24 dBFS.
    public const double MinimumNormalizeDb = -24;

    // Maior valor absoluto entre as amostras já saneadas do som.
    public static float Peak(SoundboardClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        float peak = 0;
        foreach (float sample in clip.Samples) peak = Math.Max(peak, Math.Abs(sample));
        return peak;
    }

    // Mantém só os quadros [startFrame, startFrame + frameCount).
    public static SoundboardClip Trim(SoundboardClip clip, int startFrame, int frameCount)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if ((uint)startFrame >= (uint)clip.Frames) throw new ArgumentOutOfRangeException(nameof(startFrame));
        if (frameCount < 1 || frameCount > clip.Frames - startFrame)
            throw new ArgumentOutOfRangeException(nameof(frameCount));
        var trimmed = clip.Samples.Slice(startFrame * clip.Channels, frameCount * clip.Channels).ToArray();
        return SoundboardClip.FromOwned(trimmed, clip.SampleRate, clip.Channels);
    }

    // Rampas lineares: a entrada começa em silêncio e a saída termina em silêncio.
    // As duas rampas não podem se sobrepor; zero quadros desliga a rampa correspondente.
    public static SoundboardClip ApplyFades(SoundboardClip clip, int fadeInFrames, int fadeOutFrames)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (fadeInFrames < 0 || fadeInFrames > clip.Frames) throw new ArgumentOutOfRangeException(nameof(fadeInFrames));
        if (fadeOutFrames < 0 || fadeOutFrames > clip.Frames - fadeInFrames)
            throw new ArgumentOutOfRangeException(nameof(fadeOutFrames));

        var samples = clip.Samples.ToArray();
        int channels = clip.Channels;
        for (int frame = 0; frame < fadeInFrames; frame++)
        {
            float gain = (float)frame / fadeInFrames;
            for (int channel = 0; channel < channels; channel++) samples[frame * channels + channel] *= gain;
        }
        int fadeOutStart = clip.Frames - fadeOutFrames;
        for (int step = 0; step < fadeOutFrames; step++)
        {
            float gain = (float)(fadeOutFrames - 1 - step) / fadeOutFrames;
            int offset = (fadeOutStart + step) * channels;
            for (int channel = 0; channel < channels; channel++) samples[offset + channel] *= gain;
        }
        return SoundboardClip.FromOwned(samples, clip.SampleRate, channels);
    }

    // Ajusta o ganho para que o pico fique exatamente no alvo (ação explícita do usuário,
    // por isso pode aumentar o nível). Som totalmente silencioso volta inalterado.
    public static SoundboardClip NormalizePeak(SoundboardClip clip, double targetDb = -1)
    {
        ArgumentNullException.ThrowIfNull(clip);
        PreviewDsp.ValidateRange(targetDb, MinimumNormalizeDb, 0);
        float peak = Peak(clip);
        if (peak == 0) return clip;

        float target = (float)PreviewDsp.ToAmplitude(targetDb);
        float gain = target / peak;
        var samples = clip.Samples.ToArray();
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Math.Clamp(samples[i] * gain, -target, target);
        return SoundboardClip.FromOwned(samples, clip.SampleRate, clip.Channels);
    }
}
