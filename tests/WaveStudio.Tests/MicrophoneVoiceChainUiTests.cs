using System.Buffers.Binary;
using System.Globalization;
using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Localization;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Controles da cadeia de voz F7 no teste de microfone. Áudio e dispositivos são simulados;
// nenhum teste abre captura ou reprodução física.
[Collection("MainForm UI")]
public sealed class MicrophoneVoiceChainUiTests
{
    [Fact]
    public Task NewPanelStartsBypassedWithEveryStageOff() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);

        var captured = panel.CapturePreferences();
        Assert.True(captured.Bypass);
        Assert.False(captured.IsActive);
        Assert.False(captured.DeEsser.Enabled);
        Assert.False(captured.AutomaticGain.Enabled);
        Assert.False(captured.Dynamics.Gate.Enabled);
        Assert.False(captured.Dynamics.Compressor.Enabled);
        Assert.False(captured.Dynamics.Saturation.Enabled);
        Assert.Equal(0, captured.Dynamics.BoostDb);
        Assert.False(captured.NoiseSuppression.Enabled);
        Assert.Equal(12, captured.NoiseSuppression.MaximumReductionDb);
        Assert.True(new MicrophoneVoiceChainPreferences().SameAs(captured));
        Assert.True(ControlByName<CheckBox>(panel, "Bypass").Checked);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VisibleEditsReachThePreferencesAndHiddenFieldsArePreserved() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);
        var loaded = Custom();
        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        panel.LoadPreferences(loaded);
        Assert.Equal(0, changes);
        Assert.True(loaded.SameAs(panel.CapturePreferences()));

        // A faixa do alvo do AGC acompanha o piso (-60) e o teto (-2) preservados.
        var target = ControlByName<NumericUpDown>(panel, "AutomaticGainTarget");
        Assert.Equal(-57, target.Minimum);
        Assert.Equal(-5, target.Maximum);

        ControlByName<CheckBox>(panel, "Bypass").Checked = false;
        ControlByName<CheckBox>(panel, "EnableNoiseReduction").Checked = true;
        ControlByName<NumericUpDown>(panel, "NoiseReductionMaximum").Value = 15;
        ControlByName<CheckBox>(panel, "EnableDeEsser").Checked = true;
        ControlByName<NumericUpDown>(panel, "DeEsserFrequency").Value = 7_500;
        ControlByName<NumericUpDown>(panel, "DeEsserThreshold").Value = -30;
        ControlByName<NumericUpDown>(panel, "DeEsserReduction").Value = 9;
        ControlByName<CheckBox>(panel, "EnableAutomaticGain").Checked = true;
        target.Value = -20;
        ControlByName<NumericUpDown>(panel, "AutomaticGainBoost").Value = 6;
        ControlByName<CheckBox>(panel, "EnableGate").Checked = true;
        ControlByName<NumericUpDown>(panel, "GateThreshold").Value = -50;
        ControlByName<NumericUpDown>(panel, "Boost").Value = 3;
        ControlByName<CheckBox>(panel, "EnableCompressor").Checked = true;
        ControlByName<NumericUpDown>(panel, "CompressorThreshold").Value = -22;
        ControlByName<NumericUpDown>(panel, "CompressorRatio").Value = 4;
        ControlByName<CheckBox>(panel, "EnableSaturation").Checked = true;
        ControlByName<NumericUpDown>(panel, "SaturationDrive").Value = 10;
        ControlByName<NumericUpDown>(panel, "Ceiling").Value = -3;
        Assert.True(changes > 0);

        var result = panel.CapturePreferences();
        Assert.False(result.Bypass);
        Assert.True(result.IsActive);
        Assert.True(result.NoiseSuppression.Enabled);
        Assert.Equal(15, result.NoiseSuppression.MaximumReductionDb);
        Assert.True(result.DeEsser.Enabled);
        Assert.Equal(7_500, result.DeEsser.FrequencyHz);
        Assert.Equal(-30, result.DeEsser.ThresholdDb);
        Assert.Equal(9, result.DeEsser.MaximumReductionDb);
        Assert.True(result.AutomaticGain.Enabled);
        Assert.Equal(-20, result.AutomaticGain.TargetDb);
        Assert.Equal(6, result.AutomaticGain.MaximumBoostDb);
        Assert.True(result.Dynamics.Gate.Enabled);
        Assert.Equal(-50, result.Dynamics.Gate.ThresholdDb);
        Assert.Equal(3, result.Dynamics.BoostDb);
        Assert.True(result.Dynamics.Compressor.Enabled);
        Assert.Equal(-22, result.Dynamics.Compressor.ThresholdDb);
        Assert.Equal(4, result.Dynamics.Compressor.Ratio);
        Assert.True(result.Dynamics.Saturation.Enabled);
        Assert.Equal(10, result.Dynamics.Saturation.DriveDb);
        Assert.Equal(-3, result.Dynamics.CeilingDb);

        // Campos sem controle visível continuam exatamente como foram carregados.
        Assert.Equal(loaded.DeEsser.Q, result.DeEsser.Q);
        Assert.Equal(loaded.DeEsser.AttackMs, result.DeEsser.AttackMs);
        Assert.Equal(loaded.DeEsser.ReleaseMs, result.DeEsser.ReleaseMs);
        Assert.Equal(loaded.AutomaticGain.ActivityFloorDb, result.AutomaticGain.ActivityFloorDb);
        Assert.Equal(loaded.AutomaticGain.CeilingDb, result.AutomaticGain.CeilingDb);
        Assert.Equal(loaded.AutomaticGain.MaximumAttenuationDb, result.AutomaticGain.MaximumAttenuationDb);
        Assert.Equal(loaded.AutomaticGain.AttenuationMs, result.AutomaticGain.AttenuationMs);
        Assert.Equal(loaded.AutomaticGain.BoostMs, result.AutomaticGain.BoostMs);
        Assert.Equal(loaded.Dynamics.Gate.AttackMs, result.Dynamics.Gate.AttackMs);
        Assert.Equal(loaded.Dynamics.Gate.HoldMs, result.Dynamics.Gate.HoldMs);
        Assert.Equal(loaded.Dynamics.Gate.ReleaseMs, result.Dynamics.Gate.ReleaseMs);
        Assert.Equal(loaded.Dynamics.Gate.HysteresisDb, result.Dynamics.Gate.HysteresisDb);
        Assert.Equal(loaded.Dynamics.Gate.RangeDb, result.Dynamics.Gate.RangeDb);
        Assert.Equal(loaded.Dynamics.Compressor.AttackMs, result.Dynamics.Compressor.AttackMs);
        Assert.Equal(loaded.Dynamics.Compressor.ReleaseMs, result.Dynamics.Compressor.ReleaseMs);
        Assert.Equal(loaded.Dynamics.Compressor.KneeDb, result.Dynamics.Compressor.KneeDb);
        Assert.Equal(loaded.Dynamics.Compressor.MakeupDb, result.Dynamics.Compressor.MakeupDb);
        Assert.Equal(loaded.Dynamics.Saturation.InputDb, result.Dynamics.Saturation.InputDb);
        Assert.Equal(loaded.Dynamics.Saturation.OutputDb, result.Dynamics.Saturation.OutputDb);
        Assert.Equal(loaded.Dynamics.Saturation.Intensity, result.Dynamics.Saturation.Intensity);
        Assert.Equal(loaded.Dynamics.Saturation.Mix, result.Dynamics.Saturation.Mix);
        Assert.Equal(loaded.Dynamics.LimiterReleaseMs, result.Dynamics.LimiterReleaseMs);
        Assert.Equal(loaded.Dynamics.Bypass, result.Dynamics.Bypass);

        // Recarregar não dispara gravação e devolve os mesmos valores.
        int before = changes;
        panel.LoadPreferences(result);
        Assert.Equal(before, changes);
        Assert.True(result.SameAs(panel.CapturePreferences()));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ControlsFitTheMinimumPreviewWidth() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);
        host.ClientSize = new Size(480, 620);

        var area = panel.RectangleToScreen(panel.ClientRectangle);
        var fields = PreferencesUiTests.Descendants(panel).Where(control => control is CheckBox or NumericUpDown);
        Assert.All(fields, field =>
        {
            Assert.True(field.Visible);
            var bounds = field.RectangleToScreen(field.ClientRectangle);
            Assert.True(bounds.Width > 0 && bounds.Height > 0);
            Assert.True(area.Contains(bounds), field.AccessibleName);
        });
        return Task.CompletedTask;
    });

    [Fact]
    public Task VoiceChainPlaysOnlyOnExplicitClickAfterLeavingBypass() => MicrophoneTestUiTests.OnSta(async (panel, backend) =>
    {
        var playVoice = panel.PlayWithVoiceChainButton;
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Play"), playVoice.Text);
        Assert.False(playVoice.Enabled);
        Assert.Empty(PreferencesUiTests.Descendants(panel).OfType<MicrophoneVoiceChainPanel>());
        Assert.True(new MicrophoneVoiceChainPreferences().SameAs(panel.CaptureVoiceChainPreferences()!));

        panel.RecordButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
        backend.Capture.Emit(4800);
        backend.Capture.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled && panel.VoiceChainControlsToggle.Enabled);
        // Gravação pronta, mas a cadeia segue em bypass: nada para ouvir e nenhuma reprodução iniciada.
        Assert.False(playVoice.Enabled);
        Assert.Equal(0, backend.Playback.Starts);

        int notifications = 0;
        MicrophoneVoiceChainPreferences? last = null;
        panel.VoiceChainPreferencesChanged += value => { notifications++; last = value; };
        panel.VoiceChainControlsToggle.Checked = true;
        var editor = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<MicrophoneVoiceChainPanel>());
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Collapse"), panel.VoiceChainControlsToggle.Text);
        ControlByName<CheckBox>(editor, "EnableAutomaticGain").Checked = true;
        Assert.False(playVoice.Enabled);
        ControlByName<CheckBox>(editor, "Bypass").Checked = false;
        Assert.True(playVoice.Enabled);
        Assert.Equal(2, notifications);
        Assert.True(last!.IsActive);
        Assert.True(last.SameAs(panel.CaptureVoiceChainPreferences()!));
        Assert.Equal(0, backend.Playback.Starts);

        playVoice.PerformClick();
        // Durante a reprodução o editor fica bloqueado, como os efeitos avançados.
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing && !editor.Enabled);
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Processed"), panel.Snapshot.PlaybackMode);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled && editor.Enabled);

        // Recolher mantém o painel e os valores; a cadeia volta ao bypass sem tocar áudio.
        panel.VoiceChainControlsToggle.Checked = false;
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Expand"), panel.VoiceChainControlsToggle.Text);
        Assert.True(playVoice.Enabled);
        ControlByName<CheckBox>(editor, "Bypass").Checked = true;
        Assert.False(playVoice.Enabled);
        Assert.Equal(1, backend.Playback.Starts);
    });

    [Fact]
    public Task LoadedPreferencesDriveTheButtonWithoutCreatingTheEditor() => MicrophoneTestUiTests.OnSta(async (panel, backend) =>
    {
        var active = new MicrophoneVoiceChainPreferences(false, new(new MicrophoneDeEsserSettings(true)), new(), new(), new());
        int notifications = 0;
        panel.VoiceChainPreferencesChanged += _ => notifications++;
        panel.LoadVoiceChainPreferences(active, canSave: false);
        Assert.Equal(0, notifications);
        Assert.Same(active, panel.CaptureVoiceChainPreferences());
        Assert.Empty(PreferencesUiTests.Descendants(panel).OfType<MicrophoneVoiceChainPanel>());

        panel.RecordButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
        backend.Capture.Emit(4800);
        backend.Capture.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayWithVoiceChainButton.Enabled);
        Assert.Equal(0, backend.Playback.Starts);

        panel.VoiceChainControlsToggle.Checked = true;
        var editor = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<MicrophoneVoiceChainPanel>());
        Assert.True(active.SameAs(editor.CapturePreferences()));
        Assert.Contains(PreferencesUiTests.Descendants(editor).OfType<Label>(),
            label => label.Text == StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
        Assert.Equal(0, notifications);
        Assert.Equal(0, backend.Playback.Starts);
    });

    [Fact]
    public Task VoiceChainCanBeFollowedByOneChosenStageOnExplicitClick() => MicrophoneTestUiTests.OnSta(async (panel, backend) =>
    {
        var follow = panel.VoiceChainFollowSelector;
        var hint = panel.VoiceChainFollowHint;
        var playVoice = panel.PlayWithVoiceChainButton;
        Assert.Equal(ComboBoxStyle.DropDownList, follow.DropDownStyle);
        Assert.Equal(new[]
            {
                StudioStrings.Get("MicrophoneVoiceChain.FollowNone"),
                StudioStrings.Get("MicrophoneVoiceChain.FollowEqualizer"),
                StudioStrings.Get("MicrophoneVoiceChain.FollowEffects")
            },
            follow.Items.Cast<string>());
        Assert.Equal(0, follow.SelectedIndex);
        Assert.Equal("", hint.Text);

        var active = new MicrophoneVoiceChainPreferences(false, new(new MicrophoneDeEsserSettings(true)), new(), new(), new());
        panel.LoadVoiceChainPreferences(active, canSave: false);
        panel.RecordButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
        backend.Capture.Emit(4800);
        backend.Capture.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => playVoice.Enabled && follow.Enabled);
        Assert.Equal(0, backend.Playback.Starts);

        // EQ gráfico escolhido, mas desligado: botão bloqueado, aviso visível e nenhuma reprodução.
        follow.SelectedIndex = 1;
        Assert.False(playVoice.Enabled);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.FollowInactive"), hint.Text);
        panel.Equalizer.Activate.Checked = true;
        await PreferencesUiTests.PumpUntilAsync(() => playVoice.Enabled);
        Assert.Equal("", hint.Text);
        Assert.Equal(0, backend.Playback.Starts);
        playVoice.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing && !follow.Enabled);
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Equal(StudioStrings.Format("MicrophoneVoiceChain.Combined", StudioStrings.Get("MicrophoneTestEngine.ProcessadoComEQ")),
            panel.Snapshot.PlaybackMode);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled && follow.Enabled);

        // Efeitos avançados exigem efeito ativo; o EQ gráfico ligado não entra na mesma reprodução.
        follow.SelectedIndex = 2;
        Assert.False(playVoice.Enabled);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.FollowInactive"), hint.Text);
        panel.LoadAdvancedPreferences(new AdvancedEffectsPreferences(ParametricEqualizerSettings.Off, CompressorSettings.Off,
            new LimiterSettings(true)), canSave: false);
        Assert.True(playVoice.Enabled);
        Assert.Equal("", hint.Text);
        Assert.Equal(1, backend.Playback.Starts);
        playVoice.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing);
        Assert.Equal(2, backend.Playback.Starts);
        Assert.Equal(StudioStrings.Format("MicrophoneVoiceChain.Combined", StudioStrings.Get("AdvancedPreview.Processed")),
            panel.Snapshot.PlaybackMode);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled && follow.Enabled);

        // De volta a "somente a cadeia": nem o EQ ligado nem os efeitos entram.
        follow.SelectedIndex = 0;
        Assert.True(playVoice.Enabled);
        playVoice.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing);
        Assert.Equal(3, backend.Playback.Starts);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Processed"), panel.Snapshot.PlaybackMode);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled);
    });

    [Fact]
    public Task NoiseReductionStartsOffAndIsSavedWithTheChainButNeverTheProfile() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);
        int preferenceChanges = 0, learnRequests = 0;
        panel.SettingsChanged += (_, _) => preferenceChanges++;
        panel.LearnNoiseProfileRequested += (_, _) => learnRequests++;

        var initial = panel.CapturePreferences().NoiseSuppression;
        Assert.False(initial.Enabled);
        Assert.False(initial.ToDsp().IsActive);
        Assert.Equal(12, initial.MaximumReductionDb);
        var learn = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<Button>(),
            button => button.AccessibleName == StudioStrings.Get("MicrophoneVoiceChain.LearnNoiseProfile"));
        Assert.False(learn.Enabled);
        var status = NoiseStatus(panel);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.NoiseProfileNone"), status.Text);
        Assert.Contains(PreferencesUiTests.Descendants(panel).OfType<Label>(),
            label => label.Text == StudioStrings.Get("MicrophoneVoiceChain.NoiseProfileInstructions"));

        // Ligar e ajustar a redução vai para as preferências da cadeia, como as demais etapas;
        // sem perfil o painel avisa que a etapa fica fora da reprodução.
        ControlByName<CheckBox>(panel, "EnableNoiseReduction").Checked = true;
        ControlByName<NumericUpDown>(panel, "NoiseReductionMaximum").Value = 18;
        Assert.Equal(2, preferenceChanges);
        var edited = panel.CapturePreferences();
        Assert.True(edited.NoiseSuppression.Enabled);
        Assert.Equal(18, edited.NoiseSuppression.MaximumReductionDb);
        // Só a redução mudou: as outras etapas e o bypass continuam no padrão.
        Assert.True(new MicrophoneVoiceChainPreferences(true, new(), new(), new(), new(true, 18)).SameAs(edited));
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.NoiseProfileNone") + Environment.NewLine +
            StudioStrings.Get("MicrophoneNoiseProfile.Missing"), status.Text);

        // O estado do perfil vem do dono do teste; o clique apenas pede o aprendizado e não grava nada.
        panel.SetNoiseProfileState(null, canLearn: true);
        Assert.True(learn.Enabled);
        learn.PerformClick();
        Assert.Equal(1, learnRequests);
        panel.SetNoiseProfileState(TimeSpan.FromSeconds(1.5), canLearn: false);
        Assert.False(learn.Enabled);
        Assert.Equal(StudioStrings.Format("MicrophoneVoiceChain.NoiseProfileReady", 1.5), status.Text);
        Assert.Equal(2, preferenceChanges);

        // Recarregar não dispara gravação e devolve os mesmos valores.
        var reloaded = new MicrophoneVoiceChainPreferences(true, new(), new(), new(), new(false, 6));
        panel.LoadPreferences(reloaded);
        Assert.Equal(2, preferenceChanges);
        Assert.True(reloaded.SameAs(panel.CapturePreferences()));
        Assert.False(ControlByName<CheckBox>(panel, "EnableNoiseReduction").Checked);
        Assert.Equal(6, ControlByName<NumericUpDown>(panel, "NoiseReductionMaximum").Value);

        // Preferências carregadas com a redução ligada e sem perfil mostram o mesmo aviso.
        panel.SetNoiseProfileState(null, canLearn: false);
        panel.LoadPreferences(new MicrophoneVoiceChainPreferences(true, new(), new(), new(), new(true, 9)));
        Assert.Equal(2, preferenceChanges);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.NoiseProfileNone") + Environment.NewLine +
            StudioStrings.Get("MicrophoneNoiseProfile.Missing"), status.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task NoiseProfileIsLearnedOnlyOnExplicitClickAndDiscardedOnClear() => MicrophoneTestUiTests.OnSta(async (panel, backend) =>
    {
        var playVoice = panel.PlayWithVoiceChainButton;
        int notifications = 0;
        panel.VoiceChainPreferencesChanged += _ => notifications++;
        panel.VoiceChainControlsToggle.Checked = true;
        var editor = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<MicrophoneVoiceChainPanel>());
        var learn = Assert.Single(PreferencesUiTests.Descendants(editor).OfType<Button>(),
            button => button.AccessibleName == StudioStrings.Get("MicrophoneVoiceChain.LearnNoiseProfile"));
        var status = NoiseStatus(editor);
        Assert.False(learn.Enabled);

        // Só a redução de ruído, sem perfil: nada para ouvir mesmo fora do bypass.
        // As duas alterações vão para as preferências da cadeia.
        ControlByName<CheckBox>(editor, "EnableNoiseReduction").Checked = true;
        ControlByName<CheckBox>(editor, "Bypass").Checked = false;
        Assert.Equal(2, notifications);

        // Trecho sem fala gravado por clique explícito; o perfil só nasce no clique do botão.
        await RecordAsync(panel, backend, Noise(48_000, .05, 31));
        await PreferencesUiTests.PumpUntilAsync(() => learn.Enabled);
        Assert.False(playVoice.Enabled);
        Assert.False(panel.Snapshot.NoiseProfileDuration.HasValue);
        learn.PerformClick();
        // O Snapshot lê a sessão ao vivo, mas o rótulo só muda no próximo ShowSnapshot da UI:
        // espera os dois, como o passo de limpar abaixo, antes de conferir o texto exibido.
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.NoiseProfileDuration is not null && !learn.Enabled &&
            status.Text == StudioStrings.Format("MicrophoneVoiceChain.NoiseProfileReady", 1.0));
        Assert.Equal(TimeSpan.FromSeconds(1), panel.Snapshot.NoiseProfileDuration);
        Assert.Equal(StudioStrings.Format("MicrophoneNoiseProfile.Ready", 1.0), panel.Snapshot.Message);
        Assert.Equal(StudioStrings.Format("MicrophoneVoiceChain.NoiseProfileReady", 1.0), status.Text);
        // A gravação sem fala foi descartada: não há o que ouvir até gravar a voz.
        Assert.False(panel.PlayButton.Enabled);
        Assert.False(playVoice.Enabled);
        Assert.Equal(0, backend.Playback.Starts);

        // Com o perfil, a redução sozinha já forma uma cadeia ativa para a próxima gravação.
        await RecordAsync(panel, backend, Noise(9_600, .2, 32));
        await PreferencesUiTests.PumpUntilAsync(() => playVoice.Enabled);
        Assert.Equal(0, backend.Playback.Starts);
        playVoice.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing && !learn.Enabled);
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Processed"), panel.Snapshot.PlaybackMode);
        Assert.DoesNotContain(StudioStrings.Get("MicrophoneNoiseProfile.Missing"), panel.Snapshot.Message);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled);

        // Limpar descarta o perfil e volta a bloquear a cadeia formada só pela redução.
        var clear = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<Button>(),
            button => button.Text == StudioStrings.Get("MicrophoneTestPanel.LimparTeste"));
        await PreferencesUiTests.PumpUntilAsync(() => clear.Enabled);
        clear.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.NoiseProfileDuration is null &&
            status.Text.StartsWith(StudioStrings.Get("MicrophoneVoiceChain.NoiseProfileNone"), StringComparison.Ordinal));
        Assert.False(playVoice.Enabled);
        Assert.False(learn.Enabled);
        Assert.Equal(1, backend.Playback.Starts);
        // Aprender, ouvir e limpar o perfil não gravam nada: as preferências guardam só a escolha da redução.
        Assert.Equal(2, notifications);
        Assert.True(new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(true, 12))
            .SameAs(panel.CaptureVoiceChainPreferences()!));
    });

    [Fact]
    public Task VoiceEffectStartsOffAndFollowsThePreferences() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);
        var effect = ControlByName<ComboBox>(panel, "EffectPreset");
        Assert.Equal(ComboBoxStyle.DropDownList, effect.DropDownStyle);
        Assert.Equal(Enum.GetValues<VoiceEffectPreset>().Select(preset => StudioStrings.Get("MicrophoneVoiceChain.Effect" + preset)),
            effect.Items.Cast<string>());
        Assert.Equal((int)VoiceEffectPreset.Off, effect.SelectedIndex);

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        effect.SelectedIndex = (int)VoiceEffectPreset.Telephone;
        Assert.Equal(1, changes);
        Assert.Equal(VoiceEffectPreset.Telephone, panel.CapturePreferences().EffectPreset);

        // Carregar não dispara gravação, nem ao escolher nem ao voltar para nenhum efeito.
        panel.LoadPreferences(new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), VoiceEffectPreset.Megaphone));
        Assert.Equal((int)VoiceEffectPreset.Megaphone, effect.SelectedIndex);
        panel.LoadPreferences(new MicrophoneVoiceChainPreferences());
        Assert.Equal((int)VoiceEffectPreset.Off, effect.SelectedIndex);
        Assert.Null(panel.CapturePreferences().EffectPreset);
        Assert.Equal(1, changes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VoicePitchStartsAtZeroAndFollowsThePreferences() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);
        var pitch = ControlByName<NumericUpDown>(panel, "PitchSemitones");
        Assert.Equal(-12, pitch.Minimum);
        Assert.Equal(12, pitch.Maximum);
        Assert.Equal(0, pitch.Value);

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        pitch.Value = -4;
        Assert.Equal(1, changes);
        Assert.Equal(-4d, panel.CapturePreferences().PitchSemitones);

        panel.LoadPreferences(new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(), pitchSemitones: 7));
        Assert.Equal(7, pitch.Value);
        panel.LoadPreferences(new MicrophoneVoiceChainPreferences());
        Assert.Equal(0, pitch.Value);
        Assert.Null(panel.CapturePreferences().PitchSemitones);
        Assert.Equal(1, changes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VoiceModulationsStartAtZeroAndFollowThePreferences() => PreferencesUiTests.OnSta(() =>
    {
        using var panel = new MicrophoneVoiceChainPanel();
        using var host = Show(panel);
        var chorus = ControlByName<NumericUpDown>(panel, "ChorusMix");
        var flanger = ControlByName<NumericUpDown>(panel, "FlangerMix");
        var phaser = ControlByName<NumericUpDown>(panel, "PhaserMix");
        foreach (var number in new[] { chorus, flanger, phaser })
        {
            Assert.Equal(0, number.Minimum);
            Assert.Equal(100, number.Maximum);
            Assert.Equal(0, number.Value);
        }

        int changes = 0;
        panel.SettingsChanged += (_, _) => changes++;
        chorus.Value = 35;
        flanger.Value = 50;
        phaser.Value = 100;
        Assert.Equal(3, changes);
        var captured = panel.CapturePreferences();
        Assert.Equal(.35, captured.ChorusMix);
        Assert.Equal(.5, captured.FlangerMix);
        Assert.Equal(1d, captured.PhaserMix);

        panel.LoadPreferences(new MicrophoneVoiceChainPreferences(false, new(), new(), new(), new(),
            chorusMix: .07, flangerMix: .2, phaserMix: .45));
        Assert.Equal(7, chorus.Value);
        Assert.Equal(20, flanger.Value);
        Assert.Equal(45, phaser.Value);
        Assert.Equal(.07, panel.CapturePreferences().ChorusMix);
        panel.LoadPreferences(new MicrophoneVoiceChainPreferences());
        Assert.Null(panel.CapturePreferences().ChorusMix);
        Assert.Null(panel.CapturePreferences().FlangerMix);
        Assert.Null(panel.CapturePreferences().PhaserMix);
        Assert.Equal(3, changes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VoiceEffectPlaysOnlyOnExplicitClickOutOfBypass() => MicrophoneTestUiTests.OnSta(async (panel, backend) =>
    {
        panel.RecordButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
        backend.Capture.Emit(4800);
        backend.Capture.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled && panel.VoiceChainControlsToggle.Enabled);

        panel.VoiceChainControlsToggle.Checked = true;
        var editor = Assert.Single(PreferencesUiTests.Descendants(panel).OfType<MicrophoneVoiceChainPanel>());
        ControlByName<ComboBox>(editor, "EffectPreset").SelectedIndex = (int)VoiceEffectPreset.Robot;
        Assert.False(panel.PlayWithVoiceChainButton.Enabled);
        ControlByName<CheckBox>(editor, "Bypass").Checked = false;
        Assert.True(panel.PlayWithVoiceChainButton.Enabled);
        Assert.Equal(0, backend.Playback.Starts);

        panel.PlayWithVoiceChainButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Playing);
        Assert.Equal(1, backend.Playback.Starts);
        Assert.Equal(StudioStrings.Get("MicrophoneVoiceChain.Processed"), panel.Snapshot.PlaybackMode);
        backend.Playback.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled);
    });

    [Fact]
    public Task VoiceEffectFitsTheMinimumPreviewWidthInEveryLanguage() => PreferencesUiTests.OnSta(() =>
    {
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            foreach (string language in new[] { "pt-BR", "en-US", "es-ES" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                using var panel = new MicrophoneVoiceChainPanel();
                using var host = Show(panel);
                host.ClientSize = new Size(480, 620);

                var area = panel.RectangleToScreen(panel.ClientRectangle);
                foreach (Control control in new Control[]
                         {
                             ControlByName<NumericUpDown>(panel, "PitchSemitones"),
                             ControlByName<ComboBox>(panel, "EffectPreset"),
                             ControlByName<NumericUpDown>(panel, "ChorusMix"),
                             ControlByName<NumericUpDown>(panel, "FlangerMix"),
                             ControlByName<NumericUpDown>(panel, "PhaserMix")
                         })
                {
                    Assert.True(control.Visible);
                    var bounds = control.RectangleToScreen(control.ClientRectangle);
                    Assert.True(bounds.Width > 0 && bounds.Height > 0 && area.Contains(bounds), language);
                }
            }
        }
        finally { CultureInfo.CurrentUICulture = previousUiCulture; }
        return Task.CompletedTask;
    });

    private static async Task RecordAsync(MicrophoneTestPanel panel, MicrophoneTestTests.FakeBackend backend, float[] samples)
    {
        await PreferencesUiTests.PumpUntilAsync(() => panel.RecordButton.Enabled);
        // A captura simulada é a mesma em todas as gravações: rearma antes de iniciar a próxima.
        backend.Capture.Completed = false;
        panel.RecordButton.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => panel.Snapshot.State == MicrophoneTestState.Recording);
        var bytes = new byte[samples.Length * sizeof(float)];
        for (int index = 0; index < samples.Length; index++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(index * sizeof(float)), samples[index]);
        backend.Capture.Receive!(bytes);
        backend.Capture.RequestStop();
        await PreferencesUiTests.PumpUntilAsync(() => panel.PlayButton.Enabled);
    }

    private static float[] Noise(int samples, double amplitude, int seed)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, samples).Select(_ => (float)((random.NextDouble() * 2 - 1) * amplitude)).ToArray();
    }

    private static Label NoiseStatus(Control root) => Assert.Single(PreferencesUiTests.Descendants(root).OfType<Label>(),
        label => label.Text.StartsWith(StudioStrings.Get("MicrophoneVoiceChain.NoiseProfileNone"), StringComparison.Ordinal) ||
            label.Text == StudioStrings.Format("MicrophoneVoiceChain.NoiseProfileReady", 1.0));

    private static MicrophoneVoiceChainPreferences Custom() => new(true,
        new(new MicrophoneDeEsserSettings(false, 5_000, 3, -20, 10, 4, 90)),
        new(new MicrophoneAutomaticGainSettings(false, -24, -60, 9, 20, -2, 60, 400)),
        new(new MicrophoneDynamicsSettings(
            new MicrophoneGateSettings(false, -40, 2, 120, 150, 4, 40),
            0,
            new MicrophoneCompressorSettings(false, -16, 2.5, 12, 140, 3, 2),
            new MicrophoneSaturationSettings(false, 8, 1, -1, .6, .5),
            -1.5, 120)),
        new(false, 9));

    private static T ControlByName<T>(Control root, string key) where T : Control =>
        PreferencesUiTests.Descendants(root).OfType<T>()
            .Single(control => control.AccessibleName == StudioStrings.Get("MicrophoneVoiceChain." + key));

    private static Form Show(Control panel)
    {
        var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        host.Show();
        return host;
    }
}
