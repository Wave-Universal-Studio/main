using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

[Collection("MainForm UI")]
public sealed class AdvancedPreviewUiTests
{
    [Fact]
    public Task DefaultSnapshotKeepsAllEffectsOff() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);

        var settings = panel.Snapshot();
        Assert.False(panel.HasEffects);
        Assert.False(settings.Equalizer.Enabled);
        Assert.Empty(settings.Equalizer.Filters);
        Assert.Equal(0, settings.Equalizer.PreampDb);
        Assert.False(settings.Compressor.Enabled);
        Assert.False(settings.Limiter.Enabled);
        Assert.False(ControlByName<Button>(panel, "RemoveFilter").Enabled);
        Assert.False(ControlByName<NumericUpDown>(panel, "Frequency").Enabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FilterEditsSurviveReselectionAndOnlyEnabledStagesContribute() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        var filters = ControlByName<ListView>(panel, "Filters");
        var add = ControlByName<Button>(panel, "AddFilter");
        var remove = ControlByName<Button>(panel, "RemoveFilter");
        var eq = ControlByName<CheckBox>(panel, "EnableEqualizer");
        var enableFilter = ControlByName<CheckBox>(panel, "EnableFilter");
        var type = ControlByName<ComboBox>(panel, "Type");
        var frequency = ControlByName<NumericUpDown>(panel, "Frequency");
        var gain = ControlByName<NumericUpDown>(panel, "Gain");
        var q = ControlByName<NumericUpDown>(panel, "Q");
        eq.Checked = true;
        add.PerformClick();

        Assert.False(panel.HasEffects);
        Assert.False(Assert.Single(panel.Snapshot().Equalizer.Filters).Enabled);
        frequency.Value = 400;
        gain.Value = 6;
        q.Value = 1.2m;
        enableFilter.Checked = true;
        Assert.True(panel.HasEffects);

        add.PerformClick();
        type.SelectedIndex = (int)ParametricFilterType.Notch;
        frequency.Value = 1200;
        enableFilter.Checked = true;
        Assert.False(gain.Enabled);

        var saved = panel.Snapshot();
        filters.Items[0].Selected = true;
        Assert.Equal(400, frequency.Value);
        Assert.Equal(6, gain.Value);
        Assert.Equal(1.2m, q.Value);
        Assert.True(enableFilter.Checked);
        remove.PerformClick();

        Assert.Equal(new ParametricFilterSettings(ParametricFilterType.Peak, 400, 6, 1.2), saved.Equalizer.Filters[0]);
        var notch = Assert.Single(panel.Snapshot().Equalizer.Filters);
        Assert.Equal(ParametricFilterType.Notch, notch.Type);
        Assert.Equal(1200, notch.FrequencyHz);
        Assert.True(notch.Enabled);

        eq.Checked = false;
        Assert.False(panel.HasEffects);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FilterLimitAndDynamicsEditsReachTheSnapshot() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        var add = ControlByName<Button>(panel, "AddFilter");
        for (int i = 0; i < 16; i++) add.PerformClick();
        Assert.False(add.Enabled);
        Assert.Equal(16, panel.Snapshot().Equalizer.Filters.Count);
        ControlByName<Button>(panel, "RemoveFilter").PerformClick();
        Assert.True(add.Enabled);

        ControlByName<NumericUpDown>(panel, "Preamp").Value = -30;
        ControlByName<NumericUpDown>(panel, "Threshold").Value = -60;
        ControlByName<NumericUpDown>(panel, "Ratio").Value = 20;
        ControlByName<NumericUpDown>(panel, "Attack").Value = .1m;
        ControlByName<NumericUpDown>(panel, "CompressorRelease").Value = 1000;
        ControlByName<NumericUpDown>(panel, "Ceiling").Value = -24;
        ControlByName<NumericUpDown>(panel, "LimiterRelease").Value = 500;
        Assert.False(panel.HasEffects);

        ControlByName<CheckBox>(panel, "EnableCompressor").Checked = true;
        Assert.True(panel.HasEffects);
        ControlByName<CheckBox>(panel, "EnableLimiter").Checked = true;
        var result = panel.Snapshot();
        Assert.Equal(-30, result.Equalizer.PreampDb);
        Assert.True(result.Compressor.Enabled);
        Assert.Equal(-60, result.Compressor.ThresholdDb);
        Assert.Equal(20, result.Compressor.Ratio);
        Assert.Equal(.1, result.Compressor.AttackMs);
        Assert.Equal(1000, result.Compressor.ReleaseMs);
        Assert.True(result.Limiter.Enabled);
        Assert.Equal(-24, result.Limiter.CeilingDb);
        Assert.Equal(500, result.Limiter.ReleaseMs);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ControlsFitTheMinimumPreviewWidth() => PreferencesUiTests.OnSta(async () =>
    {
        using var panel = new AdvancedPreviewPanel();
        using var host = Show(panel);
        host.ClientSize = new Size(480, 620);
        ControlByName<Button>(panel, "AddFilter").PerformClick();
        // O painel confere o próprio layout pelo laço de mensagens depois do redimensionamento (CI-T17).
        await Task.Yield();

        var area = panel.RectangleToScreen(panel.ClientRectangle);
        var fields = PreferencesUiTests.Descendants(panel).Where(control =>
            control is Button or CheckBox or NumericUpDown or ComboBox or ListView);
        Assert.All(fields, field =>
        {
            Assert.True(field.Visible);
            var bounds = field.RectangleToScreen(field.ClientRectangle);
            Assert.True(bounds.Width > 0 && bounds.Height > 0);
            Assert.True(area.Contains(bounds),
                LayoutOverflowDiagnostics.Message(field.AccessibleName, field, area, bounds));
        });
    });

    private static T ControlByName<T>(Control root, string key) where T : Control =>
        PreferencesUiTests.Descendants(root).OfType<T>()
            .Single(control => control.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));

    private static Form Show(Control panel)
    {
        var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        // CI-T16: exibe com o layout suspenso, pelo mesmo LayoutBatch que o MicrophoneTestPanel usa para
        // mostrar o painel avançado (CI-T14). Em AdvancedPreviewCostMeasurementTests (CI 49068901801) os
        // Bounds finais ficaram idênticos e a subfase mostrar caiu de ≈2,0–2,4 s para ≈0,14–0,16 s por
        // montagem. Asserções, prazos e critérios não mudam.
        LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
        return host;
    }
}
