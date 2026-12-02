using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;
using Xunit;
using static WaveStudio.Tests.MicrophoneTestUiTests;

namespace WaveStudio.Tests;

public sealed class AdvancedGraphicEqualizerTests
{
    private static readonly double[] OneThirdOctaveCenters =
    [
        20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630,
        800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000
    ];

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void EachAdvancedBandAppliesItsCenterGainWithoutChangingTheOtherChannel(int sampleRate)
    {
        foreach (double gain in new[] { -15d, 15d })
        {
            for (int band = 0; band < OneThirdOctaveCenters.Length; band++)
            {
                var gains = new double[31];
                gains[band] = gain;
                var settings = new GraphicEqualizerSettings(true, gains, -3, GraphicEqualizerMode.Advanced);
                var filter = new GraphicEqualizer(sampleRate, 2, settings);
                double inputPower = 0, outputPower = 0;
                float otherChannelPeak = 0;
                for (int frame = 0; frame < sampleRate * 2; frame++)
                {
                    float input = (float)(.1 * Math.Sin(Math.Tau * OneThirdOctaveCenters[band] * frame / sampleRate));
                    float output = filter.Process(input, 0);
                    otherChannelPeak = Math.Max(otherChannelPeak, Math.Abs(filter.Process(0, 1)));
                    if (frame < sampleRate) continue;
                    inputPower += input * (double)input;
                    outputPower += output * (double)output;
                }

                Assert.Equal(0, otherChannelPeak);
                double expectedDb = gain > 0 ? -3 : -18;
                Assert.InRange(10 * Math.Log10(outputPower / inputPower), expectedDb - .15, expectedDb + .15);
            }
        }
    }


    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void AllBoostedAdvancedBandsRetainAnAudiblePcm16SignalWithHeadroom(int sampleRate)
    {
        var settings = new GraphicEqualizerSettings(true, Enumerable.Repeat(15d, 31), 0, GraphicEqualizerMode.Advanced);
        using var clip = new BoundedTestAudio(new NAudio.Wave.WaveFormat(sampleRate, 16, 1));
        var samples = new byte[sampleRate * sizeof(short)];
        for (int i = 0; i < sampleRate; i++)
        {
            var sample = (short)(30000 * Math.Sin(Math.Tau * 1000 * i / sampleRate));
            BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(i * sizeof(short)), sample);
        }
        clip.Append(samples);
        var provider = clip.CreatePlayback(1, () => true, settings);
        Assert.Equal(samples.Length, provider.Read(samples));
        int peak = 0;
        for (int i = samples.Length / 2; i < samples.Length; i += sizeof(short))
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(samples.AsSpan(i))));
        Assert.InRange(peak, 1000, 30000);
        Assert.Equal(0, provider.LimitedSamples);
        Assert.InRange(settings.HeadroomDb, 25, 40);
    }


    [Fact]
    public void AdvancedPlaybackStillLimitsOutOfRangeSamplesAndSanitizesNonFiniteInput()
    {
        using var clip = new BoundedTestAudio(NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        var settings = new GraphicEqualizerSettings(true, Enumerable.Repeat(15d, 31), 0, GraphicEqualizerMode.Advanced);
        var samples = new byte[4096 * sizeof(float)];
        BinaryPrimitives.WriteSingleLittleEndian(samples, float.NaN);
        for (int i = 1; i < samples.Length / sizeof(float); i++)
        {
            float sample = (float)(8 * Math.Sin(Math.Tau * 1000 * i / 48000));
            BinaryPrimitives.WriteSingleLittleEndian(samples.AsSpan(i * sizeof(float)), sample);
        }
        clip.Append(samples);
        var provider = clip.CreatePlayback(1, () => true, settings);

        Assert.Equal(samples.Length, provider.Read(samples));
        Assert.Equal(1, provider.SanitizedSamples);
        Assert.True(provider.LimitedSamples > 0);
        Assert.InRange(Peak(samples), 0, 1);
    }

    [Fact]
    public async Task V3LoadsAndV4RoundTripKeepsBothDraftsAndNamedProfiles()
    {
        byte[] version3 = Encoding.UTF8.GetBytes("""
            {
              "schemaVersion": 3,
              "language": "es-ES",
              "equalizer": {
                "current": { "enabled": true, "gainsDb": [0,0,0,0,0,-5,0,0,0,0], "preampDb": -2.5 },
                "profiles": [{
                  "id": "11223344556677889900112233445566",
                  "name": "Voz",
                  "values": { "enabled": true, "gainsDb": [0,0,0,0,0,-9,0,0,0,0], "preampDb": -2.5 }
                }],
                "selectedProfileId": "11223344556677889900112233445566"
              }
            }
            """);
        using var directory = new TemporarySettingsDirectory();
        File.WriteAllBytes(directory.FilePath, version3);
        var store = new SettingsStore(directory.FilePath);
        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SettingsFileState.Ready, loaded.State);
        Assert.Equal(version3, File.ReadAllBytes(directory.FilePath));
        var migrated = loaded.Settings;
        Assert.Equal(GraphicEqualizerMode.Basic, migrated.EqualizerPreview.Mode);
        Assert.Equal("es-ES", migrated.Language);
        Assert.False(migrated.EqualizerPreview.Advanced.Current.Enabled);
        Assert.Equal(31, migrated.EqualizerPreview.Advanced.Current.GainsDb.Count);
        var bands = new double[31];
        bands[30] = 7;
        var advanced = migrated.EqualizerPreview.Advanced.WithCurrent(new(true, bands, -3)).Create("Fones");
        bands[30] = -4;
        advanced = advanced.WithCurrent(new(true, bands, -3));
        var next = migrated with { EqualizerPreview = new(GraphicEqualizerMode.Advanced, advanced) };

        Assert.True((await store.SaveAsync(next, TestContext.Current.CancellationToken)).Success);
        Assert.Equal(version3, File.ReadAllBytes(directory.FilePath + ".bak"));
        byte[] currentVersion = File.ReadAllBytes(directory.FilePath);
        var restored = SettingsJson.Decode(currentVersion);
        Assert.Equal(StudioSettings.CurrentVersion, restored.SchemaVersion);
        Assert.Equal(GraphicEqualizerMode.Advanced, restored.EqualizerPreview.Mode);
        Assert.Equal(-5, restored.Equalizer.Current.GainsDb[5]);
        Assert.Equal(-9, restored.Equalizer.Profiles.Single().Values.GainsDb[5]);
        Assert.Equal("11223344556677889900112233445566", restored.Equalizer.SelectedProfileId);
        Assert.Equal(-4, restored.EqualizerPreview.Advanced.Current.GainsDb[30]);
        Assert.Equal(7, restored.EqualizerPreview.Advanced.Profiles.Single().Values.GainsDb[30]);
        Assert.Equal(advanced.SelectedProfileId, restored.EqualizerPreview.Advanced.SelectedProfileId);
        var misplaced = JsonNode.Parse(currentVersion)!.AsObject();
        misplaced["equalizer"] = misplaced["equalizerPreview"]!["advanced"]!.DeepClone();
        Assert.Throws<InvalidDataException>(() => SettingsJson.Decode(Encoding.UTF8.GetBytes(misplaced.ToJsonString())));
    }

    [Fact]
    public Task AdvancedPresetAndBandPreviewUseTheOriginalClipAndFreezeMode() => OnSta(async (panel, backend) =>
    {
        var equalizer = panel.Equalizer;
        equalizer.Activate.Checked = true;
        equalizer.Bands[5].Value = -3;
        equalizer.ModeList.SelectedIndex = 1;
        Assert.False(equalizer.Activate.Checked);
        Assert.Equal(31, equalizer.AdvancedBands.Length);
        Assert.False(equalizer.Bands[5].Visible);
        Assert.True(equalizer.AdvancedBands[^1].Parent!.Top > equalizer.AdvancedBands[0].Parent!.Top);
        equalizer.PresetList.SelectedIndex = 1;
        equalizer.ApplyPresetButton.PerformClick();
        Assert.True(equalizer.AdvancedBands[7].Value > 0);
        Assert.False(equalizer.Activate.Checked);
        Assert.Empty(backend.Calls);
        equalizer.Activate.Checked = true;
        equalizer.ResetButton.PerformClick();
        equalizer.AdvancedBands[17].Value = -15;

        panel.RecordButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
        int rate = backend.Capture.Format.SampleRate;
        var signal = new byte[8192 * backend.Capture.Format.BlockAlign];
        for (int i = 0; i < signal.Length / 4; i++)
            BinaryPrimitives.WriteSingleLittleEndian(signal.AsSpan(i * 4), (float)(.45 * Math.Sin(Math.Tau * 1000 * i / rate)));
        backend.Capture.Receive!(signal);
        backend.Capture.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayEqualizedButton.Enabled);
        panel.PlayEqualizedButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing && !equalizer.ModeList.Enabled);
        Assert.False(equalizer.ModeList.Enabled);
        Assert.False(equalizer.ApplyPresetButton.Enabled);
        var processed = new byte[signal.Length];
        Assert.Equal(processed.Length, backend.Source!.Read(processed));

        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled);
        panel.PlayButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing && !equalizer.ModeList.Enabled);
        var original = new byte[signal.Length];
        Assert.Equal(original.Length, backend.Source!.Read(original));
        Assert.Equal(1, backend.Capture.Starts);
        Assert.InRange(Peak(processed) / Peak(original), .16f, .20f);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => equalizer.ModeList.Enabled);
        equalizer.ModeList.SelectedIndex = 0;
        Assert.True(equalizer.Activate.Checked);
        Assert.Equal(-3, equalizer.Bands[5].Value);
        equalizer.ModeList.SelectedIndex = 1;
        Assert.True(equalizer.Activate.Checked);
        Assert.Equal(-15, equalizer.AdvancedBands[17].Value);
    });

    private static float Peak(byte[] samples)
    {
        float peak = 0;
        for (int i = samples.Length / 2; i < samples.Length; i += 4)
            peak = Math.Max(peak, Math.Abs(BinaryPrimitives.ReadSingleLittleEndian(samples.AsSpan(i))));
        return peak;
    }
}
