using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

internal sealed class EqualizerPreviewPreferences
{
    public GraphicEqualizerMode Mode { get; }
    public EqualizerPreferences Advanced { get; }

    public EqualizerPreviewPreferences() : this(GraphicEqualizerMode.Basic, new(EqualizerValues.Neutral(GraphicEqualizerMode.Advanced), [])) { }

    [JsonConstructor]
    public EqualizerPreviewPreferences(GraphicEqualizerMode mode, EqualizerPreferences advanced)
    {
        ArgumentNullException.ThrowIfNull(advanced);
        if (!Enum.IsDefined(mode) || advanced.Mode != GraphicEqualizerMode.Advanced)
            throw new ArgumentException(StudioStrings.Get("EqualizerPreferences.IncompatibleMode"));
        Mode = mode;
        Advanced = advanced;
    }

    public bool SameAs(EqualizerPreviewPreferences other) => Mode == other.Mode && Advanced.SameAs(other.Advanced);
}
