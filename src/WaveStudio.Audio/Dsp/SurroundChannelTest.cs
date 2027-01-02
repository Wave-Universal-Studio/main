using WaveStudio.Audio.Soundboard;

namespace WaveStudio.Audio.Dsp;

// Som de teste de um canal do surround virtual (F10-I11): um sinal sintético entra só no canal
// pedido e passa pelo Speaker Shifter, de modo que ângulo, distância, volume, mute e rotação
// mudam de fato o que se ouve. Nos canais direcionais são três rajadas de ruído; no LFE, um tom
// grave de 60 Hz. A geração é determinística e acontece em memória: não abre dispositivo nem arquivo.
public static class SurroundChannelTest
{
    public const int SampleRate = SoundboardSession.SampleRate;
    public const float NoiseAmplitude = .25f;
    public const float LowToneAmplitude = .4f;
    private const double LowToneHertz = 60;
    private const int Bursts = 3;
    private const int BurstFrames = SampleRate * 18 / 100;
    private const int GapFrames = SampleRate * 9 / 100;
    private const int FadeFrames = SampleRate / 100;

    // Devolve nulo quando o canal está mudo ou com volume zero: não há o que tocar.
    public static SoundboardClip? Create(SpeakerShifterSettings settings, int channel)
    {
        ArgumentNullException.ThrowIfNull(settings);
        int channels = (int)settings.Layout;
        if ((uint)channel >= (uint)channels) throw new ArgumentOutOfRangeException(nameof(channel));

        // Sem normalização: ela divide pela soma de todos os canais e faria o volume de um canal
        // mudar o nível do teste de outro. Com um só canal soando, os ganhos (até 1) não saturam.
        var shifter = new SpeakerShifter(SampleRate,
            new SpeakerShifterSettings(settings.Layout, settings.Placements, settings.ListenerRotationDegrees, normalize: false));
        var target = shifter.Channels[channel];
        if (target.DistanceGain == 0) return null;

        bool low = target.Channel == SpeakerChannel.LowFrequency;
        // Os quadros a mais deixam a rajada atrasada pela distância sair inteira.
        int frames = Bursts * (BurstFrames + GapFrames) + target.DelayFrames;
        var input = new float[frames * channels];
        var noise = new Random(1); // Semente fixa: o teste soa sempre igual.
        for (int burst = 0; burst < Bursts; burst++)
        {
            int start = burst * (BurstFrames + GapFrames);
            for (int frame = 0; frame < BurstFrames; frame++)
            {
                float envelope = Math.Min(1f, Math.Min(frame, BurstFrames - 1 - frame) / (float)FadeFrames);
                float value = low
                    ? LowToneAmplitude * (float)Math.Sin(2 * Math.PI * LowToneHertz * frame / SampleRate)
                    : NoiseAmplitude * (noise.NextSingle() * 2 - 1);
                input[(start + frame) * channels + channel] = value * envelope;
            }
        }

        var stereo = new float[frames * 2];
        shifter.Process(input, stereo);
        return SoundboardClip.FromOwned(stereo, SampleRate, 2);
    }
}
