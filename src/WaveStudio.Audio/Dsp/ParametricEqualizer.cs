namespace WaveStudio.Audio.Dsp;

public enum ParametricFilterType
{
    Peak,
    LowShelf,
    HighShelf,
    HighPass,
    LowPass,
    Notch,
    BandPass
}

public sealed record ParametricFilterSettings
{
    public const double MinimumFrequencyHz = 10;
    public const double MaximumFrequencyHz = 20000;
    public const double MinimumGainDb = -15;
    public const double MaximumGainDb = 15;
    public const double MinimumQ = .1;
    public const double MaximumQ = 10;
    public const double DefaultQ = .7071067811865476;

    public ParametricFilterType Type { get; }
    public double FrequencyHz { get; }
    public double GainDb { get; }
    public double Q { get; }
    public bool Enabled { get; }

    public ParametricFilterSettings(ParametricFilterType type, double frequencyHz, double gainDb = 0,
        double q = DefaultQ, bool enabled = true)
    {
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));
        PreviewDsp.ValidateRange(frequencyHz, MinimumFrequencyHz, MaximumFrequencyHz);
        PreviewDsp.ValidateRange(gainDb, MinimumGainDb, MaximumGainDb);
        PreviewDsp.ValidateRange(q, MinimumQ, MaximumQ);
        Type = type;
        FrequencyHz = frequencyHz;
        GainDb = gainDb;
        Q = q;
        Enabled = enabled;
    }

    public static bool HasGain(ParametricFilterType type) =>
        type is ParametricFilterType.Peak or ParametricFilterType.LowShelf or ParametricFilterType.HighShelf;

    internal bool IsActive => Enabled && (GainDb != 0 || !HasGain(Type));
}

public sealed class ParametricEqualizerSettings
{
    public const int MaxFilters = 16;
    public const double MinimumPreampDb = -30;
    public const double MaximumPreampDb = 0;
    public const double MinimumResponseDb = -240;

    public static ParametricEqualizerSettings Off { get; } = new(false, []);
    public bool Enabled { get; }
    public IReadOnlyList<ParametricFilterSettings> Filters { get; }
    public double PreampDb { get; }

    public ParametricEqualizerSettings(bool enabled, IEnumerable<ParametricFilterSettings> filters, double preampDb = 0)
    {
        ArgumentNullException.ThrowIfNull(filters);
        var copy = filters.Take(MaxFilters + 1).ToArray();
        if (copy.Length > MaxFilters || Array.IndexOf(copy, null) != -1)
            throw new ArgumentException(null, nameof(filters));
        PreviewDsp.ValidateRange(preampDb, MinimumPreampDb, MaximumPreampDb);
        Enabled = enabled;
        Filters = Array.AsReadOnly(copy);
        PreampDb = preampDb;
    }

    public static bool SupportsRate(int sampleRate) => PreviewDsp.SupportsRate(sampleRate);

    /// <summary>Ganho da cascata linear, incluindo pré-amplificação, com piso de exibição em −240 dB.</summary>
    public double GetResponseDb(int sampleRate, double frequencyHz)
    {
        PreviewDsp.RequireSampleRate(sampleRate);
        PreviewDsp.ValidateRange(frequencyHz, 0, sampleRate / 2d);
        if (!Enabled) return 0;

        var (sine, cosine) = Math.SinCos(2 * Math.PI * frequencyHz / sampleRate);
        double response = PreampDb;
        foreach (var filter in Filters)
        {
            if (filter.IsActive)
                response += ParametricBiquad.Design(sampleRate, filter).GetMagnitudeDb(sine, cosine);
        }
        return Math.Max(MinimumResponseDb, response);
    }
}

// Cada reprodução tem sua própria cascata e mantém histórico independente de cada canal.
internal sealed class ParametricEqualizer
{
    private readonly ParametricBiquad[] filters;
    private readonly BiquadState[] states;
    private readonly double preamp;
    private readonly int channels;
    private long sanitizedSamples;

    public long SanitizedSamples => Volatile.Read(ref sanitizedSamples);

    public ParametricEqualizer(int sampleRate, int channels, ParametricEqualizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        preamp = settings.Enabled ? PreviewDsp.ToAmplitude(settings.PreampDb) : 1;
        filters = settings.Enabled
            ? settings.Filters.Where(filter => filter.IsActive).Select(filter => ParametricBiquad.Design(sampleRate, filter)).ToArray()
            : [];
        states = new BiquadState[filters.Length * channels];
    }

    public float Process(float sample, int channel)
    {
        if ((uint)channel >= channels) throw new ArgumentOutOfRangeException(nameof(channel));
        if (!float.IsFinite(sample))
        {
            Interlocked.Increment(ref sanitizedSamples);
            sample = 0;
        }

        double output = sample * preamp;
        int offset = channel * filters.Length;
        for (int i = 0; i < filters.Length; i++)
        {
            ref var state = ref states[offset + i];
            ref readonly var filter = ref filters[i];
            // Forma direta II transposta, com estado em precisão dupla para filtros estreitos de baixa frequência.
            double filtered = filter.B0 * output + state.First;
            state.First = filter.B1 * output - filter.A1 * filtered + state.Second;
            state.Second = filter.B2 * output - filter.A2 * filtered;
            output = filtered;
        }
        return (float)Math.Clamp(output, (double)-float.MaxValue, float.MaxValue);
    }

    private struct BiquadState
    {
        public double First;
        public double Second;
    }
}

internal readonly record struct ParametricBiquad(double B0, double B1, double B2, double A1, double A2)
{
    public static ParametricBiquad Design(int rate, ParametricFilterSettings filter)
    {
        // As formas e o ganho usam as equações de Robert Bristow-Johnson, https://www.w3.org/TR/audio-eq-cookbook/.
        var (sine, cosine) = Math.SinCos(2 * Math.PI * filter.FrequencyHz / rate);
        double alpha = sine / (2 * filter.Q);
        double middle = -2 * cosine;
        double lower = (1 - cosine) / 2;
        double upper = (1 + cosine) / 2;
        double a = Math.Pow(10, filter.GainDb / 40);

        return filter.Type switch
        {
            ParametricFilterType.Peak => Normalize(1 + alpha * a, middle, 1 - alpha * a, 1 + alpha / a, middle, 1 - alpha / a),
            ParametricFilterType.LowPass => Normalize(lower, 2 * lower, lower, 1 + alpha, middle, 1 - alpha),
            ParametricFilterType.HighPass => Normalize(upper, -2 * upper, upper, 1 + alpha, middle, 1 - alpha),
            ParametricFilterType.Notch => Normalize(1, middle, 1, 1 + alpha, middle, 1 - alpha),
            ParametricFilterType.BandPass => Normalize(alpha, 0, -alpha, 1 + alpha, middle, 1 - alpha),
            ParametricFilterType.LowShelf => Shelf(a, alpha, cosine, high: false),
            ParametricFilterType.HighShelf => Shelf(a, alpha, cosine, high: true),
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    public double GetMagnitudeDb(double sine, double cosine)
    {
        // Multiplicar numerador e denominador por z preserva a magnitude da resposta na circunferência unitária.
        double numeratorReal = (B0 + B2) * cosine + B1;
        double numeratorImaginary = (B0 - B2) * sine;
        double denominatorReal = (1 + A2) * cosine + A1;
        double denominatorImaginary = (1 - A2) * sine;
        double numerator = numeratorReal * numeratorReal + numeratorImaginary * numeratorImaginary;
        double denominator = denominatorReal * denominatorReal + denominatorImaginary * denominatorImaginary;
        return 10 * Math.Log10(numerator / denominator);
    }

    private static ParametricBiquad Shelf(double a, double alpha, double cosine, bool high)
    {
        // O Q mantém seu sentido de amortecimento no shelf. Acima de 1/√2, a transição pode ter ressonância.
        double damping = 2 * Math.Sqrt(a) * alpha;
        // O shelf alto reflete o shelf baixo no domínio da frequência.
        double sign = high ? -1 : 1;
        cosine *= sign;
        double b = (a + 1) - (a - 1) * cosine;
        double denominator = (a + 1) + (a - 1) * cosine;
        return Normalize(
            a * (b + damping), sign * 2 * a * ((a - 1) - (a + 1) * cosine), a * (b - damping),
            denominator + damping, -sign * 2 * ((a - 1) + (a + 1) * cosine), denominator - damping);
    }

    private static ParametricBiquad Normalize(double b0, double b1, double b2, double a0, double a1, double a2) =>
        new(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
}
