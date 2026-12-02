using NAudio.Dsp;

namespace WaveStudio.Audio.Dsp;

public enum GraphicEqualizerMode { Basic, Advanced }

// Dados imutáveis, copiados no envio do comando. Sem persistência ou alteração das configurações do dispositivo.
public sealed class GraphicEqualizerSettings
{
    public static IReadOnlyList<int> Frequencies { get; } = Array.AsReadOnly(new[] { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 });
    private static readonly IReadOnlyList<double> BasicCenters = Array.AsReadOnly(Frequencies.Select(frequency => (double)frequency).ToArray());
    public static IReadOnlyList<double> AdvancedFrequencies { get; } = Array.AsReadOnly(new double[]
    {
        20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800,
        1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000
    });
    public static GraphicEqualizerSettings Off { get; } = new(false, new double[10]);
    public GraphicEqualizerMode Mode { get; }
    public IReadOnlyList<double> CenterFrequenciesHz { get; }
    public bool Enabled { get; }
    public IReadOnlyList<double> GainsDb { get; }
    public double PreampDb { get; }
    public double HeadroomDb { get; }
    public double EffectivePreampDb => Enabled ? PreampDb - HeadroomDb : 0;
    public static bool SupportsRate(int rate) => rate is 44100 or 48000;

    public GraphicEqualizerSettings(bool enabled, IEnumerable<double> gainsDb, double preampDb = 0)
        : this(enabled, gainsDb, preampDb, GraphicEqualizerMode.Basic) { }

    public GraphicEqualizerSettings(bool enabled, IEnumerable<double> gainsDb, double preampDb, GraphicEqualizerMode mode)
    {
        ArgumentNullException.ThrowIfNull(gainsDb);
        CenterFrequenciesHz = mode switch
        {
            GraphicEqualizerMode.Basic => BasicCenters,
            GraphicEqualizerMode.Advanced => AdvancedFrequencies,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
        var values = gainsDb.Take(CenterFrequenciesHz.Count + 1).ToArray();
        if (values.Length != CenterFrequenciesHz.Count || values.Any(v => !double.IsFinite(v) || v is < -15 or > 15))
            throw new ArgumentException(StudioStrings.Format("GraphicEqualizer.InvalidBands", CenterFrequenciesHz.Count), nameof(gainsDb));
        if (!double.IsFinite(preampDb) || preampDb is < -30 or > 0) throw new ArgumentOutOfRangeException(nameof(preampDb));
        Mode = mode;
        Enabled = enabled;
        GainsDb = Array.AsReadOnly(values);
        PreampDb = preampDb;
        HeadroomDb = values.Sum(v => Math.Max(0, v));
    }
}

// Processamento serial por reprodução. Biquads paramétricos públicos da NAudio, em cascatas independentes por canal.
// Pré-amplificação e margem dinâmica precedem a cascata. O provedor aplica o nível digital final e protege a representação.
internal sealed class GraphicEqualizer
{
    private readonly BiQuadFilter[] filters;
    private readonly int filtersPerChannel;
    private readonly float preamp;
    private readonly int channels;
    private long sanitized;
    public long SanitizedSamples => Volatile.Read(ref sanitized);

    public GraphicEqualizer(int sampleRate, int channels, GraphicEqualizerSettings settings)
    {
        if (!GraphicEqualizerSettings.SupportsRate(sampleRate) || channels is not (1 or 2) ||
            settings.CenterFrequenciesHz.Any(f => f <= 0 || f >= sampleRate / 2d))
            throw new NotSupportedException(StudioStrings.Get("GraphicEqualizer.UnsupportedFormat"));

        this.channels = channels;
        preamp = (float)Math.Pow(10, settings.EffectivePreampDb / 20);
        if (!settings.Enabled)
        {
            filters = [];
            return;
        }

        int[] activeBands = Enumerable.Range(0, settings.GainsDb.Count).Where(band => settings.GainsDb[band] != 0).ToArray();
        filtersPerChannel = activeBands.Length;
        filters = new BiQuadFilter[filtersPerChannel * channels];
        // Q nominal de um terço de oitava. O modo básico mantém o Q original.
        float q = settings.Mode == GraphicEqualizerMode.Advanced
            ? (float)(1 / (Math.Pow(2, 1d / 6) - Math.Pow(2, -1d / 6)))
            : (float)Math.Sqrt(2);
        for (int channel = 0; channel < channels; channel++)
        {
            for (int index = 0; index < filtersPerChannel; index++)
            {
                int band = activeBands[index];
                filters[channel * filtersPerChannel + index] = BiQuadFilter.PeakingEQ(sampleRate,
                    (float)settings.CenterFrequenciesHz[band], q, (float)settings.GainsDb[band]);
            }
        }
    }

    public float Process(float sample, int channel)
    {
        if ((uint)channel >= channels) throw new ArgumentOutOfRangeException(nameof(channel));
        // Rejeita valores fora da faixa de representação como entrada corrompida, sem clipping rígido do áudio normal antes dos filtros.
        if (!float.IsFinite(sample) || Math.Abs(sample) > 1e12f) { Interlocked.Increment(ref sanitized); sample = 0; }
        sample *= preamp;
        int firstFilter = channel * filtersPerChannel;
        for (int index = firstFilter; index < firstFilter + filtersPerChannel; index++)
            sample = filters[index].Transform(sample);
        if (!float.IsFinite(sample)) throw new InvalidOperationException(StudioStrings.Get("GraphicEqualizer.NonFinite"));
        return sample;
    }
}
