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

    // Faixas de tom e velocidade por pad (F8-I18).
    public const int MaximumPitchSemitones = 12;
    public const int MinimumSpeedPercent = 50;
    public const int MaximumSpeedPercent = 200;
    // Janela do deslocador de tom; o atraso médio dele (meia janela) é descontado.
    private const double PitchWindowMs = 50;
    // Meia largura do filtro de velocidade, em quadros de entrada quando o som não é acelerado.
    private const int SpeedHalfTaps = 16;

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

    // Muda o tom em semitons sem mudar a duração, com o VoicePitchShifter: só em 44,1 e 48 kHz,
    // mono ou estéreo (fora disso, NotSupportedException). O método pode deixar o som levemente
    // tremido e não preserva formantes. Zero semitom devolve o próprio som.
    public static SoundboardClip ShiftPitch(SoundboardClip clip, int semitones)
    {
        ArgumentNullException.ThrowIfNull(clip);
        PreviewDsp.ValidateRange(semitones, -MaximumPitchSemitones, MaximumPitchSemitones);
        if (semitones == 0) return clip;

        var shifter = new VoicePitchShifter(clip.SampleRate, clip.Channels,
            new PitchShiftSettings(true, semitones, PitchWindowMs));
        // Silêncio no fim empurra para fora o atraso médio, que depois é descartado do começo.
        int delay = (int)Math.Round(PitchWindowMs / 2 * clip.SampleRate / 1000) * clip.Channels;
        var work = new float[clip.SampleCount + delay];
        clip.Samples.CopyTo(work);
        shifter.Process(work);
        return SoundboardClip.FromOwned(work.AsSpan(delay).ToArray(), clip.SampleRate, clip.Channels);
    }

    // Muda a velocidade como numa fita: a duração e o tom mudam juntos. 100% devolve o próprio som.
    // Devolve nulo quando o resultado passaria da duração máxima de um pad. A leitura usa um filtro
    // sinc com janela de Hann; ao acelerar, o corte do filtro desce para não criar frequências falsas.
    // Como a velocidade é um percentual inteiro, só existem 100 posições fracionárias: os
    // coeficientes são calculados uma vez por posição, sem aproximar a fase.
    public static SoundboardClip? ChangeSpeed(SoundboardClip clip, int percent)
    {
        ArgumentNullException.ThrowIfNull(clip);
        PreviewDsp.ValidateRange(percent, MinimumSpeedPercent, MaximumSpeedPercent);
        if (percent == 100) return clip;

        int channels = clip.Channels;
        long frames = (clip.Frames * 100L + percent - 1) / percent;
        if (frames > (long)clip.SampleRate * SoundboardClip.MaximumSeconds) return null;

        double cutoff = .95 * Math.Min(1.0, 100.0 / percent);
        int half = (int)Math.Ceiling(SpeedHalfTaps / cutoff);
        int taps = half * 2;
        var table = new float[100 * taps];
        for (int phase = 0; phase < 100; phase++)
        {
            double sum = 0;
            var row = table.AsSpan(phase * taps, taps);
            for (int tap = 0; tap < taps; tap++)
            {
                double distance = tap - half + 1 - phase / 100.0;
                double angle = Math.PI * cutoff * distance;
                double sinc = angle == 0 ? 1 : Math.Sin(angle) / angle;
                double value = sinc * (.5 + .5 * Math.Cos(Math.PI * distance / half));
                row[tap] = (float)value;
                sum += value;
            }
            // Soma 1 em cada posição: um nível constante continua com o mesmo valor.
            for (int tap = 0; tap < taps; tap++) row[tap] = (float)(row[tap] / sum);
        }

        var input = clip.Samples;
        var result = new float[checked((int)frames * channels)];
        for (int frame = 0; frame < frames; frame++)
        {
            long position = (long)frame * percent;
            int first = (int)(position / 100) - half + 1;
            var row = table.AsSpan((int)(position % 100) * taps, taps);
            // Fora do som há silêncio: só os coeficientes que caem dentro dele entram na soma.
            int start = Math.Max(0, -first);
            int end = Math.Min(taps, clip.Frames - first);
            for (int channel = 0; channel < channels; channel++)
            {
                float total = 0;
                for (int tap = start; tap < end; tap++) total += row[tap] * input[(first + tap) * channels + channel];
                result[frame * channels + channel] = total;
            }
        }
        return SoundboardClip.FromOwned(result, clip.SampleRate, channels);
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
