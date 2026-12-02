using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

internal sealed class AdvancedEffectsPreferences
{
    private readonly PreviewEffectsSettings settings;
    public bool EqualizerEnabled => settings.Equalizer.Enabled;
    public double PreampDb => settings.Equalizer.PreampDb;
    public IReadOnlyList<ParametricFilterSettings> Filters => settings.Equalizer.Filters;
    public CompressorSettings Compressor => settings.Compressor;
    public LimiterSettings Limiter => settings.Limiter;

    internal bool HasEffects => (EqualizerEnabled && (PreampDb != 0 || Filters.Any(filter => filter.IsActive))) ||
        (Compressor.Enabled && Compressor.Ratio > 1) || Limiter.Enabled;

    internal AdvancedEffectsPreferences() : this(ParametricEqualizerSettings.Off, CompressorSettings.Off, LimiterSettings.Off) { }

    [JsonConstructor]
    public AdvancedEffectsPreferences(bool equalizerEnabled, double preampDb, IReadOnlyList<ParametricFilterSettings> filters,
        CompressorSettings compressor, LimiterSettings limiter)
        : this(new(equalizerEnabled, filters, preampDb), compressor, limiter) { }

    internal AdvancedEffectsPreferences(ParametricEqualizerSettings equalizer, CompressorSettings compressor, LimiterSettings limiter)
    {
        ArgumentNullException.ThrowIfNull(equalizer);
        ArgumentNullException.ThrowIfNull(compressor);
        ArgumentNullException.ThrowIfNull(limiter);
        settings = new(equalizer, compressor, limiter);
    }

    internal PreviewEffectsSettings ToDsp() => settings;

    internal bool SameAs(AdvancedEffectsPreferences other) =>
        EqualizerEnabled == other.EqualizerEnabled && PreampDb == other.PreampDb && Filters.SequenceEqual(other.Filters) &&
        Compressor.Enabled == other.Compressor.Enabled && Compressor.ThresholdDb == other.Compressor.ThresholdDb &&
        Compressor.Ratio == other.Compressor.Ratio && Compressor.AttackMs == other.Compressor.AttackMs &&
        Compressor.ReleaseMs == other.Compressor.ReleaseMs && Limiter.Enabled == other.Limiter.Enabled &&
        Limiter.CeilingDb == other.Limiter.CeilingDb && Limiter.ReleaseMs == other.Limiter.ReleaseMs;
}
