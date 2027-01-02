using System.Text.Json.Serialization;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop.Settings;

// Ajustes salvos da aba Surround (F10-I12): formato em uso, giro da cabeça e os canais de cada formato.
// Só configuração, nunca PCM. Campo opcional do esquema 8, gravado apenas quando algo difere do padrão.
internal sealed record SurroundChannelPreferences
{
    [JsonRequired] public double AngleDegrees { get; init; }
    [JsonRequired] public double DistanceMeters { get; init; } = SpeakerPlacement.MinimumDistanceMeters;
    [JsonRequired] public double VolumePercent { get; init; } = 100;
    [JsonRequired] public bool Muted { get; init; }

    [JsonIgnore]
    public bool IsValid => AngleDegrees is >= -180 and <= 180 &&
        DistanceMeters is >= SpeakerPlacement.MinimumDistanceMeters and <= SpeakerPlacement.MaximumDistanceMeters &&
        VolumePercent is >= 0 and <= 100;
}

internal sealed record SurroundPreferences
{
    [JsonRequired] public bool SevenPointOne { get; init; }
    [JsonRequired] public double RotationDegrees { get; init; }
    [JsonRequired] public SurroundChannelPreferences[] Surround51 { get; init; } = DefaultChannels(SurroundLayout.Surround51);
    [JsonRequired] public SurroundChannelPreferences[] Surround71 { get; init; } = DefaultChannels(SurroundLayout.Surround71);

    [JsonIgnore]
    public bool IsDefault => SameAs(this, new SurroundPreferences());

    // Posições padrão do Speaker Shifter, na ordem intercalada do formato.
    public static SurroundChannelPreferences[] DefaultChannels(SurroundLayout layout) =>
        SpeakerShifterSettings.DefaultPlacements(layout).Select(placement => new SurroundChannelPreferences
        {
            AngleDegrees = placement.AzimuthDegrees,
            DistanceMeters = placement.DistanceMeters,
            VolumePercent = placement.Volume * 100,
            Muted = placement.Muted
        }).ToArray();

    // Os arrays não entram na igualdade gerada pelo record.
    public static bool SameAs(SurroundPreferences? first, SurroundPreferences? second) =>
        first is null || second is null
            ? ReferenceEquals(first, second)
            : first.SevenPointOne == second.SevenPointOne && first.RotationDegrees == second.RotationDegrees &&
              first.Surround51.SequenceEqual(second.Surround51) && first.Surround71.SequenceEqual(second.Surround71);

    public void Validate()
    {
        if (RotationDegrees is not (>= -180 and <= 180) ||
            !Complete(Surround51, SurroundLayout.Surround51) || !Complete(Surround71, SurroundLayout.Surround71))
            throw new InvalidDataException(StudioStrings.Get("StudioSettings.InvalidSurround"));

        static bool Complete(SurroundChannelPreferences[]? channels, SurroundLayout layout) =>
            channels is not null && channels.Length == (int)layout && channels.All(channel => channel is { IsValid: true });
    }
}
