using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

public sealed class ParametricResponseUiTests
{
    [Fact]
    public Task NeutralAndEditedResponseAreAvailableWithoutAClip() => MicrophoneTestUiTests.OnSta((panel, backend) =>
    {
        panel.AdvancedControlsToggle.Checked = true;
        var plot = ControlByName<Control>(panel, "ResponsePlot");
        Assert.True(plot.Visible);
        Assert.True(plot.Width > 200 && plot.Height > 100);
        Assert.Equal(AccessibleRole.Graphic, plot.AccessibleRole);
        Assert.False(plot.TabStop);
        Assert.Contains(StudioStrings.Format("AdvancedPreview.ResponseNoClip", 48000), plot.AccessibleDescription);
        Assert.Contains(StudioStrings.Get("AdvancedPreview.ResponseFlat"), plot.AccessibleDescription);

        ControlByName<CheckBox>(panel, "EnableEqualizer").Checked = true;
        ControlByName<Button>(panel, "AddFilter").PerformClick();
        ControlByName<NumericUpDown>(panel, "Gain").Value = 6;
        Assert.Contains(StudioStrings.Get("AdvancedPreview.ResponseFlat"), plot.AccessibleDescription);
        ControlByName<CheckBox>(panel, "EnableFilter").Checked = true;
        Assert.Contains(StudioStrings.Format("AdvancedPreview.ResponseRange", 0, 6), plot.AccessibleDescription);

        ControlByName<CheckBox>(panel, "EnableEqualizer").Checked = false;
        Assert.Contains(StudioStrings.Get("AdvancedPreview.ResponseFlat"), plot.AccessibleDescription);
        Assert.Empty(backend.Calls);
    });

    [Theory]
    [InlineData(44100, true)]
    [InlineData(96000, false)]
    public Task RecordedRateReplacesReferenceUntilClear(int recordedRate, bool supported) =>
        MicrophoneTestUiTests.OnSta(async (panel, backend) =>
        {
            panel.AdvancedControlsToggle.Checked = true;
            var plot = ControlByName<Control>(panel, "ResponsePlot");
            Assert.Contains(StudioStrings.Format("AdvancedPreview.ResponseNoClip", 48000), plot.AccessibleDescription);

            ControlByName<CheckBox>(panel, "EnableEqualizer").Checked = true;
            ControlByName<Button>(panel, "AddFilter").PerformClick();
            ControlByName<ComboBox>(panel, "Type").SelectedIndex = (int)ParametricFilterType.LowPass;
            ControlByName<NumericUpDown>(panel, "Frequency").Value = 15000;
            ControlByName<CheckBox>(panel, "EnableFilter").Checked = true;
            var settings = new ParametricEqualizerSettings(true, [new(ParametricFilterType.LowPass, 15000)]);

            backend.Capture.Format = WaveFormat.CreateIeeeFloatWaveFormat(recordedRate, 1);
            panel.RecordButton.PerformClick();
            await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
            backend.Capture.Emit(400);
            backend.Capture.RequestStop();
            await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled);
            Assert.Equal(recordedRate, panel.Snapshot.RecordedSampleRate);
            Assert.Contains(StudioStrings.Format(
                supported ? "AdvancedPreview.ResponseClip" : "AdvancedPreview.ResponseUnsupported", recordedRate), plot.AccessibleDescription);
            if (supported)
            {
                double attenuation = settings.GetResponseDb(recordedRate, 20000);
                Assert.EndsWith(StudioStrings.Format("AdvancedPreview.ResponseRange", attenuation, 0), plot.AccessibleDescription);
                Assert.DoesNotContain(StudioStrings.Format("AdvancedPreview.ResponseRange",
                    settings.GetResponseDb(48000, 20000), 0), plot.AccessibleDescription);
            }
            else
            {
                Assert.Equal(StudioStrings.Format("AdvancedPreview.ResponseUnsupported", recordedRate), plot.AccessibleDescription);
            }

            PreferencesUiTests.Descendants(panel).OfType<Button>()
                .Single(button => button.Text == StudioStrings.Get("MicrophoneTestPanel.LimparTeste")).PerformClick();
            await PreferencesUiTests.PumpUntilAsync(() => panel.RecordButton.Enabled && !panel.PlayButton.Enabled);
            Assert.Contains(StudioStrings.Format("AdvancedPreview.ResponseNoClip", 48000), plot.AccessibleDescription);
            Assert.Equal(0, backend.Playback.Starts);
        });

    private static T ControlByName<T>(Control root, string key) where T : Control =>
        PreferencesUiTests.Descendants(root).OfType<T>()
            .Single(control => control.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));
}
