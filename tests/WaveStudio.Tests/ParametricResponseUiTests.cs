using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// Na coleção serial "MainForm UI" (EFX-I15): os testes montam o painel do teste de microfone com o painel
// avançado, que passou de ≈115 para ≈160 controles com a seção Ambiente (delay e reverb). No CI 48970333582
// (Release, PR #136) as três linhas de ParametricResponseUiTests estouraram o prazo de 20 s do OnSta na fase
// paralela, como no CI 48288093632 de 09/12 (que também pegou MicrophoneTestUiTests e EqualizerPreviewUiTests
// no Pump de 8 s). Prazos, asserções e critérios não mudam; os prazos seguem valendo como guarda contra
// travamento real da UI.
[Collection("MainForm UI")]
public sealed class ParametricResponseUiTests
{
    [Fact]
    public Task NeutralAndEditedResponseAreAvailableWithoutAClip() => MicrophoneTestUiTests.OnSta((panel, backend) =>
    {
        panel.AdvancedControlsToggle.Checked = true;
        var plot = ControlByName<Control>(panel, "ResponsePlot");
        Assert.True(plot.Visible);
        // Diagnóstico da intermitência do run 47893025175 (Release, só esta asserção): a condição
        // é a mesma, mas o tamanho é lido uma vez e a mensagem mostra o gráfico e a cadeia de pais
        // até o formulário, para separar layout ainda não aplicado de outra causa.
        var plotSize = plot.Size;
        Assert.True(plotSize.Width > 200 && plotSize.Height > 100, DescribeLayout(plot, plotSize));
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

    // Descreve o gráfico e cada pai até a raiz: tipo, nome, tamanho, área cliente, Dock, AutoSize,
    // visibilidade e se o identificador já existe. Só lê propriedades; não força layout nem handle.
    private static string DescribeLayout(Control plot, Size measured)
    {
        var lines = new List<string>
        {
            $"Gráfico medido {measured.Width}x{measured.Height} (exige largura > 200 e altura > 100).",
        };
        for (Control? control = plot; control is not null; control = control.Parent)
        {
            lines.Add($"{control.GetType().Name} '{control.Name}': {control.Width}x{control.Height}, " +
                $"cliente {control.ClientSize.Width}x{control.ClientSize.Height}, Dock={control.Dock}, " +
                $"AutoSize={control.AutoSize}, Visible={control.Visible}, Handle={control.IsHandleCreated}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static T ControlByName<T>(Control root, string key) where T : Control =>
        PreferencesUiTests.Descendants(root).OfType<T>()
            .Single(control => control.AccessibleName == StudioStrings.Get("AdvancedPreview." + key));
}
