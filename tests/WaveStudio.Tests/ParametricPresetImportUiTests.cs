using System.Text;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// UI de importação de preset do Equalizer APO/AutoEQ no painel avançado (EQ-IMP-2). O seletor de arquivo e a
// confirmação modal são substituídos por delegados; os arquivos são sintéticos, gravados numa pasta temporária
// exclusiva do teste. Nenhum dispositivo, rota ou áudio é usado.
public sealed class ParametricPresetImportUiTests
{
    private const string Preset =
        "# Preset sintético no formato do AutoEQ\n" +
        "Preamp: -4.5 dB\n" +
        "Filter 1: ON LSC Fc 105 Hz Gain 3.5 dB Q 0.7\n" +
        "Filter 2: ON PK Fc 2400 Hz Gain -2.5 dB Q 2.2\n" +
        "Filter 3: OFF HP Fc 20 Hz\n";

    private static readonly ParametricFilterSettings[] PresetFilters =
    [
        new(ParametricFilterType.LowShelf, 105, 3.5, .7),
        new(ParametricFilterType.Peak, 2400, -2.5, 2.2),
        new(ParametricFilterType.HighPass, 20, enabled: false)
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ConfirmedImportReplacesOnlyFiltersAndPreampAndKeepsTheSwitches(bool equalizerOn) =>
        PreferencesUiTests.OnSta(() =>
        {
            using var directory = new TemporarySettingsDirectory();
            string path = Write(directory, "fone.txt", Preset, new UTF8Encoding(false));
            var confirmations = new List<(ParametricEqualizerSettings Preview, string Message)>();
            using var panel = new AdvancedPreviewPanel(() => path, (preview, message) =>
            {
                confirmations.Add((preview, message));
                return true;
            });
            using var host = Show(panel);
            Control<CheckBox>(panel, "EnableEqualizer").Checked = equalizerOn;
            Control<Button>(panel, "AddFilter").PerformClick();
            Control<CheckBox>(panel, "EnableCompressor").Checked = true;
            Control<NumericUpDown>(panel, "Threshold").Value = -30;
            Control<CheckBox>(panel, "EnableLimiter").Checked = true;
            int changes = 0;
            panel.SettingsChanged += (_, _) => changes++;

            Control<Button>(panel, "ImportPreset").PerformClick();

            var (preview, message) = Assert.Single(confirmations);
            Assert.True(preview.Enabled);
            Assert.Equal(PresetFilters, preview.Filters.ToArray());
            Assert.Equal(-4.5, preview.PreampDb);
            Assert.Equal(StudioStrings.Format("AdvancedPreview.ImportConfirm", 3, -4.5, "fone.txt"), message);

            var result = panel.Snapshot();
            Assert.Equal(equalizerOn, result.Equalizer.Enabled);
            Assert.Equal(PresetFilters, result.Equalizer.Filters.ToArray());
            Assert.Equal(-4.5, result.Equalizer.PreampDb);
            Assert.True(result.Compressor.Enabled);
            Assert.Equal(-30, result.Compressor.ThresholdDb);
            Assert.True(result.Limiter.Enabled);
            Assert.Equal(1, changes);
            Assert.Equal(PresetFilters, panel.CapturePreferences().Filters.ToArray());
            Assert.Equal(3, Control<ListView>(panel, "Filters").Items.Count);
            Assert.False(Control<NumericUpDown>(panel, "Frequency").Enabled);
            AssertStatus(panel, StudioStrings.Format("AdvancedPreview.ImportDone", 3));
            return Task.CompletedTask;
        });

    [Fact]
    public Task CanceledImportLeavesTheEqualizerUntouched() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Write(directory, "fone.txt", Preset, new UTF8Encoding(false));
        int asked = 0;
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) =>
        {
            asked++;
            return false;
        });
        using var host = Show(panel);
        Control<CheckBox>(panel, "EnableEqualizer").Checked = true;
        Control<Button>(panel, "AddFilter").PerformClick();
        Control<NumericUpDown>(panel, "Preamp").Value = -2;
        var before = panel.CapturePreferences();
        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;

        Control<Button>(panel, "ImportPreset").PerformClick();

        Assert.Equal(1, asked);
        Assert.True(before.SameAs(panel.CapturePreferences()));
        Assert.Equal(0, changes);
        AssertStatus(panel, StudioStrings.Get("AdvancedPreview.ImportCancelled"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingTheFilePickerDoesNothing() => PreferencesUiTests.OnSta(() =>
    {
        int asked = 0;
        using var panel = new AdvancedPreviewPanel(() => null, (_, _) => ++asked > 0);
        using var host = Show(panel);
        var before = panel.CapturePreferences();
        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;

        Control<Button>(panel, "ImportPreset").PerformClick();

        Assert.Equal(0, asked);
        Assert.Equal(0, changes);
        Assert.True(before.SameAs(panel.CapturePreferences()));
        Assert.DoesNotContain(PreferencesUiTests.Descendants(panel).OfType<Label>(), label =>
            label.Text.Contains(StudioStrings.Get("AdvancedPreview.ImportCancelled"), StringComparison.Ordinal));
        return Task.CompletedTask;
    });

    public static TheoryData<string, int, string> RejectedPresets => new()
    {
        { "Preamp: -3 dB\nInclude: outro.txt\n", 2, "UnsupportedCommand" },
        { "Filter 1: ON LS Fc 100 Hz Gain 3 dB\n", 1, "UnsupportedFilterType" },
        { "Filter 1: ON PK Fc 100 Hz Gain 16 dB Q 1\n", 1, "OutOfRange" },
        { "Filter 1: ON PK Fc 100 Hz Q 1\n", 1, "MissingParameter" },
        { "Filter 1: ON PK Fc 100 Hz Gain 3 dB Q 1 BW 1\n", 1, "UnsupportedParameter" },
        { "Filter 1 ON PK Fc 100 Hz Gain 3 dB Q 1\n", 1, "MalformedLine" },
        { "# só comentários\n\n", 0, "Empty" },
        { string.Concat(Enumerable.Repeat("Filter: ON PK Fc 100 Hz Gain 1 dB Q 1\n", 17)), 17, "TooManyFilters" },
        { new string('#', ParametricPresetImporter.MaximumTextLength + 1), 0, "TooLong" }
    };

    [Theory]
    [MemberData(nameof(RejectedPresets))]
    public Task RejectedPresetNeverAsksAndExplainsWhy(string text, int line, string error) =>
        PreferencesUiTests.OnSta(() =>
        {
            using var directory = new TemporarySettingsDirectory();
            string path = Write(directory, "recusado.txt", text, new UTF8Encoding(false));
            int asked = 0;
            using var panel = new AdvancedPreviewPanel(() => path, (_, _) => ++asked > 0);
            using var host = Show(panel);
            Control<CheckBox>(panel, "EnableEqualizer").Checked = true;
            Control<Button>(panel, "AddFilter").PerformClick();
            var before = panel.CapturePreferences();
            int changes = 0;
            panel.SettingsChanged += (_, _) => changes++;

            Control<Button>(panel, "ImportPreset").PerformClick();

            Assert.Equal(0, asked);
            Assert.Equal(0, changes);
            Assert.True(before.SameAs(panel.CapturePreferences()));
            string reason = StudioStrings.Get("AdvancedPreview.ImportError." + error);
            AssertStatus(panel, line > 0
                ? StudioStrings.Format("AdvancedPreview.ImportFailedAtLine", line, reason)
                : StudioStrings.Format("AdvancedPreview.ImportFailed", reason));
            return Task.CompletedTask;
        });

    [Fact]
    public Task MissingFileIsReportedAsUnreadable() => PreferencesUiTests.OnSta(() =>
    {
        using var directory = new TemporarySettingsDirectory();
        string path = Path.Combine(directory.Path, "nao-existe.txt");
        int asked = 0;
        using var panel = new AdvancedPreviewPanel(() => path, (_, _) => ++asked > 0);
        using var host = Show(panel);
        var before = panel.CapturePreferences();

        Control<Button>(panel, "ImportPreset").PerformClick();

        Assert.Equal(0, asked);
        Assert.True(before.SameAs(panel.CapturePreferences()));
        AssertStatus(panel, StudioStrings.Get("AdvancedPreview.ImportUnreadable"));
        return Task.CompletedTask;
    });

    [Fact]
    public void FileReaderFollowsTheByteOrderMarkAndStopsAtTheLimit()
    {
        using var directory = new TemporarySettingsDirectory();
        foreach (var encoding in new Encoding[]
            { new UTF8Encoding(false), new UTF8Encoding(true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true) })
        {
            string path = Write(directory, "preset.txt", Preset, encoding);
            Assert.Equal(ParametricPresetFileStatus.Read, ParametricPresetFile.TryRead(path, out string text));
            Assert.Equal(Preset, text);
            var result = ParametricPresetImporter.Parse(text);
            Assert.True(result.Succeeded, encoding.WebName);
            Assert.Equal(PresetFilters, result.Filters.ToArray());
        }

        string exact = Write(directory, "limite.txt", new string('#', ParametricPresetImporter.MaximumTextLength),
            new UTF8Encoding(false));
        Assert.Equal(ParametricPresetFileStatus.Read, ParametricPresetFile.TryRead(exact, out string full));
        Assert.Equal(ParametricPresetImporter.MaximumTextLength, full.Length);

        // Um arquivo muito maior que o limite é recusado sem ser carregado inteiro.
        string huge = Write(directory, "enorme.txt", new string('#', 4 * ParametricPresetImporter.MaximumTextLength),
            new UTF8Encoding(false));
        Assert.Equal(ParametricPresetFileStatus.TooLong, ParametricPresetFile.TryRead(huge, out string none));
        Assert.Empty(none);

        Assert.Equal(ParametricPresetFileStatus.Unreadable, ParametricPresetFile.TryRead(directory.Path, out _));
        Assert.Equal(ParametricPresetFileStatus.Unreadable,
            ParametricPresetFile.TryRead(Path.Combine(directory.Path, "ausente.txt"), out _));
    }

    [Fact]
    public Task ImportButtonFitsTheMinimumPreviewWidth() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new AdvancedPreviewPanel(() => null, (_, _) => false);
        using var host = Show(panel);
        host.ClientSize = new Size(480, 620);

        var area = panel.RectangleToScreen(panel.ClientRectangle);
        var button = Control<Button>(panel, "ImportPreset");
        Assert.True(button.Visible);
        Assert.True(button.Enabled);
        Assert.Equal(StudioStrings.Get("AdvancedPreview.ImportPreset"), button.Text);
        Assert.True(area.Contains(button.RectangleToScreen(button.ClientRectangle)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ConfirmationDialogPreviewsTheCurveAndStartsOnCancel() => PreferencesUiTests.OnSta(() =>
    {
        var preview = ParametricPresetImporter.Parse(Preset).CreateSettings(enabled: true);
        string message = StudioStrings.Format("AdvancedPreview.ImportConfirm", 3, -4.5, "fone.txt");
        using var dialog = new ParametricPresetImportDialog(preview, null, message) { Opacity = 0 };
        dialog.Show();

        var controls = PreferencesUiTests.Descendants(dialog).ToArray();
        Assert.Contains(controls.OfType<Label>(), label => label.Text == message);
        var plot = Assert.Single(controls.OfType<ParametricResponsePlot>());
        using var expected = new ParametricResponsePlot();
        expected.ShowResponse(preview, null);
        Assert.Equal(expected.AccessibleDescription, plot.AccessibleDescription);
        Assert.DoesNotContain(StudioStrings.Get("AdvancedPreview.ResponseFlat"), plot.AccessibleDescription);
        Assert.Contains(controls.OfType<Label>(), label => label.Text == plot.AccessibleDescription);

        var cancel = Assert.Single(controls.OfType<Button>(), b => b.Text == StudioStrings.Get("AdvancedPreview.ImportCancel"));
        var replace = Assert.Single(controls.OfType<Button>(), b => b.Text == StudioStrings.Get("AdvancedPreview.ImportReplace"));
        Assert.Same(cancel, dialog.AcceptButton);
        Assert.Same(cancel, dialog.CancelButton);
        Assert.Same(cancel, dialog.ActiveControl);
        Assert.Equal(DialogResult.Yes, replace.DialogResult);
        Assert.Equal(DialogResult.Cancel, cancel.DialogResult);
        var area = dialog.RectangleToScreen(dialog.ClientRectangle);
        foreach (var control in new Control[] { cancel, replace, plot })
            Assert.True(area.Contains(control.RectangleToScreen(control.ClientRectangle)), control.Text);
        dialog.Close();
        return Task.CompletedTask;
    });

    private static void AssertStatus(Control panel, string expected) =>
        Assert.Single(PreferencesUiTests.Descendants(panel).OfType<Label>(), label => label.Text == expected);

    private static string Write(TemporarySettingsDirectory directory, string name, string text, Encoding encoding)
    {
        string path = Path.Combine(directory.Path, name);
        File.WriteAllText(path, text, encoding);
        return path;
    }

    private static T Control<T>(Control root, string key) where T : Control =>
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
