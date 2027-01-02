using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Ajustes salvos da aba Surround (F10-I12): só configuração em memória e em arquivos temporários.
public sealed class SurroundPreferencesTests
{
    [Fact]
    public void DefaultsAreOmittedAndChangesRoundTrip()
    {
        Assert.Null(JsonNode.Parse(SettingsJson.Encode(new StudioSettings()))!["surround"]);
        Assert.True(new SurroundPreferences().IsDefault);

        var surround = Changed();
        var decoded = SettingsJson.Decode(SettingsJson.Encode(new StudioSettings { Surround = surround }));

        Assert.False(surround.IsDefault);
        Assert.True(SurroundPreferences.SameAs(surround, decoded.Surround));
    }

    [Theory]
    [InlineData("rotationDegrees", 181)]
    [InlineData("angleDegrees", -181)]
    [InlineData("distanceMeters", 0.5)]
    [InlineData("volumePercent", 101)]
    public void OutOfRangeValuesAreRefused(string field, double value)
    {
        var root = Saved();
        var surround = root["surround"]!.AsObject();
        var target = field == "rotationDegrees" ? surround : surround["surround71"]![2]!.AsObject();
        target[field] = value;

        Assert.Throws<InvalidDataException>(() => Decode(root));
    }

    [Fact]
    public void IncompleteContentAndOlderSchemasAreRefused()
    {
        var missingChannel = Saved();
        missingChannel["surround"]!["surround51"]!.AsArray().RemoveAt(0);
        Assert.Throws<InvalidDataException>(() => Decode(missingChannel));

        var older = Saved();
        older["schemaVersion"] = 7;
        older.Remove("soundboard");
        Assert.Throws<InvalidDataException>(() => Decode(older));

        var missingField = Saved();
        missingField["surround"]!["surround51"]![0]!.AsObject().Remove("muted");
        Assert.NotNull(Record.Exception(() => Decode(missingField)));
    }

    private static SurroundPreferences Changed()
    {
        var channels = SurroundPreferences.DefaultChannels(WaveStudio.Audio.Dsp.SurroundLayout.Surround71);
        channels[2] = channels[2] with { AngleDegrees = 15, DistanceMeters = 2.5, VolumePercent = 40, Muted = true };
        return new() { SevenPointOne = true, RotationDegrees = -30, Surround71 = channels };
    }

    private static JsonObject Saved() =>
        JsonNode.Parse(SettingsJson.Encode(new StudioSettings { Surround = Changed() }))!.AsObject();

    private static StudioSettings Decode(JsonObject root) =>
        SettingsJson.Decode(Encoding.UTF8.GetBytes(root.ToJsonString()));
}
