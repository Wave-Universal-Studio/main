using System.Collections.ObjectModel;

namespace WaveStudio.Audio.Dsp;

// Canais do Speaker Shifter (F10-I3). A posição de cada canal no quadro intercalado segue a
// ordem do Windows usada pelo downmix (SurroundLayout): 5.1 = FL, FR, C, LFE, SL, SR;
// 7.1 = FL, FR, C, LFE, BL, BR, SL, SR.
public enum SpeakerChannel
{
    FrontLeft,
    FrontRight,
    Center,
    LowFrequency,
    BackLeft,
    BackRight,
    SideLeft,
    SideRight
}

// Posição virtual de um canal em volta do ouvinte. O azimute é medido em graus no plano
// horizontal, visto de cima: 0 = à frente, positivo à direita (sentido horário), ±180 = atrás.
// A distância é virtual, em metros, com referência de 1 m (ganho 1, sem atraso).
public sealed class SpeakerPlacement
{
    public const double MinimumDistanceMeters = 1;
    public const double MaximumDistanceMeters = 10;

    public double AzimuthDegrees { get; }

    public double DistanceMeters { get; }

    // Ganho linear do canal, de 0 a 1.
    public double Volume { get; }

    public bool Muted { get; }

    public SpeakerPlacement(double azimuthDegrees, double distanceMeters = 1, double volume = 1, bool muted = false)
    {
        PreviewDsp.ValidateRange(azimuthDegrees, -180, 180);
        PreviewDsp.ValidateRange(distanceMeters, MinimumDistanceMeters, MaximumDistanceMeters);
        PreviewDsp.ValidateRange(volume, 0, 1);
        AzimuthDegrees = azimuthDegrees;
        DistanceMeters = distanceMeters;
        Volume = volume;
        Muted = muted;
    }
}

// Configuração do Speaker Shifter: uma posição por canal do layout, na ordem intercalada, e a
// rotação do ouvinte. Os padrões seguem a ITU-R BS.775 (5.1: frontais a ±30°, centro a 0°,
// surrounds a ±110°) e a disposição usual do 7.1 (laterais a ±90°, traseiros a ±150°), todos a
// 1 m e volume 1; o LFE fica com volume 0 (descartado), como no downmix.
public sealed class SpeakerShifterSettings
{
    // Listas somente leitura: nem um cast para array permite alterar a ordem compartilhada.
    private static readonly ReadOnlyCollection<SpeakerChannel> Order51 = Array.AsReadOnly<SpeakerChannel>(
    [
        SpeakerChannel.FrontLeft, SpeakerChannel.FrontRight, SpeakerChannel.Center,
        SpeakerChannel.LowFrequency, SpeakerChannel.SideLeft, SpeakerChannel.SideRight
    ]);

    private static readonly ReadOnlyCollection<SpeakerChannel> Order71 = Array.AsReadOnly<SpeakerChannel>(
    [
        SpeakerChannel.FrontLeft, SpeakerChannel.FrontRight, SpeakerChannel.Center,
        SpeakerChannel.LowFrequency, SpeakerChannel.BackLeft, SpeakerChannel.BackRight,
        SpeakerChannel.SideLeft, SpeakerChannel.SideRight
    ]);

    private readonly ReadOnlyCollection<SpeakerPlacement> placements;

    public SurroundLayout Layout { get; }

    public IReadOnlyList<SpeakerPlacement> Placements => placements;

    // Quanto o ouvinte girou a cabeça, em graus, positivo para a direita. Girar para a direita
    // faz todas as fontes parecerem deslocadas para a esquerda pelo mesmo ângulo.
    public double ListenerRotationDegrees { get; }

    // Divide os ganhos de todos os canais pelo maior entre 1 e as somas dos ganhos de cada
    // lado, de modo que o pico da saída nunca passa do maior pico da entrada.
    public bool Normalize { get; }

    public SpeakerShifterSettings(
        SurroundLayout layout,
        IReadOnlyList<SpeakerPlacement>? placements = null,
        double listenerRotationDegrees = 0,
        bool normalize = true)
    {
        RequireLayout(layout);
        PreviewDsp.ValidateRange(listenerRotationDegrees, -180, 180);
        SpeakerPlacement[] copy = placements is null ? DefaultPlacements(layout) : [.. placements];
        if (copy.Length != (int)layout)
            throw new ArgumentException("Deve haver uma posição por canal do layout.", nameof(placements));
        foreach (var placement in copy) ArgumentNullException.ThrowIfNull(placement, nameof(placements));

        Layout = layout;
        this.placements = Array.AsReadOnly(copy);
        ListenerRotationDegrees = listenerRotationDegrees;
        Normalize = normalize;
    }

    // Volta ao padrão do layout (o "reset" do Speaker Shifter).
    public static SpeakerShifterSettings Default(SurroundLayout layout) => new(layout);

    public static IReadOnlyList<SpeakerChannel> ChannelOrder(SurroundLayout layout)
    {
        RequireLayout(layout);
        return layout == SurroundLayout.Surround51 ? Order51 : Order71;
    }

    public static SpeakerPlacement[] DefaultPlacements(SurroundLayout layout)
    {
        RequireLayout(layout);
        bool is51 = layout == SurroundLayout.Surround51;
        var channels = ChannelOrder(layout);
        var result = new SpeakerPlacement[channels.Count];
        for (int index = 0; index < result.Length; index++)
        {
            result[index] = channels[index] switch
            {
                SpeakerChannel.FrontLeft => new SpeakerPlacement(-30),
                SpeakerChannel.FrontRight => new SpeakerPlacement(30),
                SpeakerChannel.Center => new SpeakerPlacement(0),
                SpeakerChannel.LowFrequency => new SpeakerPlacement(0, volume: 0),
                SpeakerChannel.SideLeft => new SpeakerPlacement(is51 ? -110 : -90),
                SpeakerChannel.SideRight => new SpeakerPlacement(is51 ? 110 : 90),
                SpeakerChannel.BackLeft => new SpeakerPlacement(-150),
                _ => new SpeakerPlacement(150)
            };
        }
        return result;
    }

    private static void RequireLayout(SurroundLayout layout)
    {
        if (layout is not (SurroundLayout.Surround51 or SurroundLayout.Surround71))
            throw new NotSupportedException();
    }
}

// Resultado do cálculo para um canal: azimute efetivo (já descontada a rotação do ouvinte),
// ganho de distância e volume, atraso em quadros e ganhos finais em cada lado da saída estéreo.
public sealed class SpeakerShifterChannel
{
    internal SpeakerShifterChannel(SpeakerChannel channel, double effectiveAzimuthDegrees,
        double distanceGain, int delayFrames, double leftGain, double rightGain)
    {
        Channel = channel;
        EffectiveAzimuthDegrees = effectiveAzimuthDegrees;
        DistanceGain = distanceGain;
        DelayFrames = delayFrames;
        LeftGain = leftGain;
        RightGain = rightGain;
    }

    public SpeakerChannel Channel { get; }

    // Em (−180, 180]; −180 vira 180.
    public double EffectiveAzimuthDegrees { get; }

    // Volume / distância (lei do inverso da distância, −6 dB a cada dobro); 0 com mute.
    public double DistanceGain { get; }

    // (distância − 1 m) / 343 m/s, arredondado ao quadro mais próximo.
    public int DelayFrames { get; }

    // Ganho final do canal em cada lado, já com panorama e normalização.
    public double LeftGain { get; }

    public double RightGain { get; }
}

// Speaker Shifter virtual (F10-I3): renderiza PCM 5.1/7.1 intercalado em estéreo intercalado
// conforme a posição de cada canal em volta do ouvinte. Para cada canal: o azimute efetivo é
// o azimute configurado menos a rotação do ouvinte; o panorama é de potência constante, com
// posição p = sen(azimute) e ganhos cos((p + 1)·π/4) à esquerda e sen((p + 1)·π/4) à direita
// (±90° vão inteiros para um lado; L² + R² = 1); o ganho é volume / distância; o atraso é o
// tempo extra de propagação além de 1 m a 343 m/s, em quadros inteiros. O LFE não é direcional:
// fica sempre no centro do panorama, mas obedece a volume, mute e distância. Com normalização
// (padrão), todos os ganhos são divididos por max(1, ΣL, ΣR), então o pico da saída nunca passa
// do maior pico da entrada. Limitação: sem HRTF, um panorama estéreo não distingue frente de
// trás (150° soa como 30°); a virtualização binaural fica para outro incremento. Linhas de
// atraso alocadas no construtor, sem alocar no Process; amostras inválidas (NaN, infinito ou
// fora de ±1e12) contam como silêncio, também nas linhas de atraso. Processa só PCM em
// memória: não abre dispositivo, rota nem arquivo e não cria canais físicos.
public sealed class SpeakerShifter
{
    public const double SpeedOfSoundMetersPerSecond = 343;

    private readonly int channels;
    private readonly ReadOnlyCollection<SpeakerShifterChannel> results;
    private readonly double[] leftGains;
    private readonly double[] rightGains;
    private readonly float[][] delayLines;
    private readonly int[] positions;

    public SpeakerShifter(int sampleRate, SpeakerShifterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);

        Layout = settings.Layout;
        channels = (int)settings.Layout;
        var order = SpeakerShifterSettings.ChannelOrder(settings.Layout);
        var azimuths = new double[channels];
        var distanceGains = new double[channels];
        var delays = new int[channels];
        leftGains = new double[channels];
        rightGains = new double[channels];
        double leftSum = 0;
        double rightSum = 0;
        for (int channel = 0; channel < channels; channel++)
        {
            var placement = settings.Placements[channel];
            azimuths[channel] = WrapDegrees(placement.AzimuthDegrees - settings.ListenerRotationDegrees);
            distanceGains[channel] = placement.Muted ? 0 : placement.Volume / placement.DistanceMeters;
            delays[channel] = DelayFramesFor(placement.DistanceMeters, sampleRate);
            double panAzimuth = order[channel] == SpeakerChannel.LowFrequency ? 0 : azimuths[channel];
            var (left, right) = PanGains(panAzimuth);
            leftGains[channel] = distanceGains[channel] * left;
            rightGains[channel] = distanceGains[channel] * right;
            leftSum += leftGains[channel];
            rightSum += rightGains[channel];
        }

        NormalizationScale = settings.Normalize ? 1 / Math.Max(1, Math.Max(leftSum, rightSum)) : 1;
        var computed = new SpeakerShifterChannel[channels];
        delayLines = new float[channels][];
        positions = new int[channels];
        for (int channel = 0; channel < channels; channel++)
        {
            leftGains[channel] *= NormalizationScale;
            rightGains[channel] *= NormalizationScale;
            computed[channel] = new SpeakerShifterChannel(order[channel], azimuths[channel],
                distanceGains[channel], delays[channel], leftGains[channel], rightGains[channel]);
            delayLines[channel] = new float[delays[channel]];
        }
        results = Array.AsReadOnly(computed);
    }

    public SurroundLayout Layout { get; }

    public int InputChannels => channels;

    // Cálculo por canal, na ordem intercalada do layout.
    public IReadOnlyList<SpeakerShifterChannel> Channels => results;

    // Fator aplicado a todos os ganhos pela normalização (1 quando desligada ou desnecessária).
    public double NormalizationScale { get; }

    // Ângulo em graus levado para (−180, 180].
    public static double WrapDegrees(double degrees)
    {
        double wrapped = Math.IEEERemainder(degrees, 360);
        return wrapped <= -180 ? wrapped + 360 : wrapped;
    }

    // Panorama de potência constante a partir do azimute (ver comentário da classe).
    public static (double Left, double Right) PanGains(double azimuthDegrees)
    {
        double position = Math.Sin(azimuthDegrees * Math.PI / 180);
        double angle = (position + 1) * Math.PI / 4;
        return (Math.Cos(angle), Math.Sin(angle));
    }

    public static int DelayFramesFor(double distanceMeters, int sampleRate) =>
        (int)Math.Round((distanceMeters - SpeakerPlacement.MinimumDistanceMeters)
            / SpeedOfSoundMetersPerSecond * sampleRate, MidpointRounding.AwayFromZero);

    // Converte input (quadros de InputChannels) em stereoOutput (2 amostras por quadro). A saída
    // pode ser o início do mesmo buffer da entrada: cada quadro é lido inteiro antes da escrita.
    public void Process(ReadOnlySpan<float> input, Span<float> stereoOutput)
    {
        if (input.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(input));
        int frames = input.Length / channels;
        if (stereoOutput.Length != frames * 2)
            throw new ArgumentException("A saída deve ter dois canais por frame da entrada.", nameof(stereoOutput));

        for (int frame = 0; frame < frames; frame++)
        {
            int offset = frame * channels;
            double left = 0;
            double right = 0;
            for (int channel = 0; channel < channels; channel++)
            {
                float sample = input[offset + channel];
                if (!PreviewDsp.IsValidSample(sample)) sample = 0;
                float[] line = delayLines[channel];
                if (line.Length > 0)
                {
                    // Linha circular de DelayFrames amostras: devolve a amostra mais antiga.
                    int position = positions[channel];
                    float delayed = line[position];
                    line[position] = sample;
                    positions[channel] = position + 1 == line.Length ? 0 : position + 1;
                    sample = delayed;
                }
                left += sample * leftGains[channel];
                right += sample * rightGains[channel];
            }

            stereoOutput[frame * 2] = (float)left;
            stereoOutput[frame * 2 + 1] = (float)right;
        }
    }

    // Esvazia as linhas de atraso, como num renderizador recém-criado.
    public void Reset()
    {
        for (int channel = 0; channel < channels; channel++)
        {
            Array.Clear(delayLines[channel]);
            positions[channel] = 0;
        }
    }
}
