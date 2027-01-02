using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

// Controles da cadeia de voz F7 do teste de microfone. O painel só edita ajustes: nada é
// capturado nem reproduzido por ele. A cadeia começa em bypass e cada etapa começa desligada.
// Os ajustes que não aparecem aqui (ataques, releases, Q, histerese, faixa do gate, piso e teto
// do AGC e demais campos do esquema 7) são preservados a partir das últimas preferências carregadas.
// A redução de ruído (ativada e redução máxima) é gravada com a cadeia desde o esquema 7 e começa
// desligada; o perfil de ruído nunca é gravado. O botão do perfil apenas pede ao dono do teste que
// transforme a gravação atual, feita sem fala, em perfil em memória; o painel não lê áudio.
internal sealed class MicrophoneVoiceChainPanel : UserControl
{
    private readonly CheckBox bypass = Toggle("Bypass");
    private readonly CheckBox noiseReduction = Toggle("EnableNoiseReduction");
    private readonly NumericUpDown noiseReductionMaximum = Number("NoiseReductionMaximum", 0, 24, 12);
    private readonly Button learnNoiseProfile = new()
    {
        AutoSize = true, Text = TextFor("LearnNoiseProfile"), AccessibleName = TextFor("LearnNoiseProfile"), Enabled = false
    };
    private readonly Label noiseProfileStatus = new() { AutoSize = true, Dock = DockStyle.Top, MaximumSize = new Size(440, 0) };
    private readonly CheckBox deEsser = Toggle("EnableDeEsser");
    private readonly NumericUpDown deEsserFrequency = Number("DeEsserFrequency", 2_000, 16_000, 6_000, 0, 100);
    private readonly NumericUpDown deEsserThreshold = Number("DeEsserThreshold", -60, 0, -24);
    private readonly NumericUpDown deEsserReduction = Number("DeEsserReduction", 0, 24, 12);
    private readonly CheckBox automaticGain = Toggle("EnableAutomaticGain");
    // Limites atualizados a cada carga a partir do piso de atividade e do teto preservados.
    private readonly NumericUpDown automaticGainTarget = Number("AutomaticGainTarget", -47, -4, -18);
    private readonly NumericUpDown automaticGainBoost = Number("AutomaticGainBoost", 0, 24, 12);
    // Itens na mesma ordem de VoiceEffectPreset: o índice escolhido é o valor do preset.
    private readonly ComboBox effect = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, AccessibleName = TextFor("EffectPreset")
    };
    // Zero mantém o tom original.
    private readonly NumericUpDown pitch = Number("PitchSemitones", -12, 12, 0, 1, 1);
    // Mistura em porcentagem; zero deixa a modulação desligada.
    private readonly NumericUpDown chorus = Number("ChorusMix", 0, 100, 0, 0, 5);
    private readonly NumericUpDown flanger = Number("FlangerMix", 0, 100, 0, 0, 5);
    private readonly NumericUpDown phaser = Number("PhaserMix", 0, 100, 0, 0, 5);
    private readonly CheckBox gate = Toggle("EnableGate");
    private readonly NumericUpDown gateThreshold = Number("GateThreshold", -80, 0, -45);
    private readonly NumericUpDown boost = Number("Boost", 0, 30, 0);
    private readonly CheckBox compressor = Toggle("EnableCompressor");
    private readonly NumericUpDown compressorThreshold = Number("CompressorThreshold", -60, 0, -18);
    private readonly NumericUpDown compressorRatio = Number("CompressorRatio", 1, 20, 3);
    private readonly CheckBox saturation = Toggle("EnableSaturation");
    private readonly NumericUpDown saturationDrive = Number("SaturationDrive", 0, 36, 6);
    private readonly NumericUpDown ceiling = Number("Ceiling", -24, 0, -1);
    private readonly Label saveStatus = new() { AutoSize = true, Dock = DockStyle.Top, MaximumSize = new Size(440, 0) };
    private MicrophoneVoiceChainPreferences baseline = new();
    private bool loadingPreferences;
    private TimeSpan? noiseProfileDuration;

    internal MicrophoneVoiceChainPanel()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        AccessibleName = TextFor("Title");
        SuspendLayout();

        var order = new Label { Text = TextFor("Order"), AutoSize = true, MaximumSize = new Size(440, 0), Dock = DockStyle.Top };
        var noiseInstructions = new Label
        {
            Text = TextFor("NoiseProfileInstructions"), AutoSize = true, MaximumSize = new Size(440, 0), Dock = DockStyle.Top
        };
        var noiseSection = Section("NoiseReduction",
            Flow(noiseReduction, Field(noiseReductionMaximum)), noiseInstructions, Flow(learnNoiseProfile), noiseProfileStatus);
        var deEsserSection = Section("DeEsser",
            Flow(deEsser, Field(deEsserFrequency), Field(deEsserThreshold), Field(deEsserReduction)));
        var automaticGainSection = Section("AutomaticGain",
            Flow(automaticGain, Field(automaticGainTarget), Field(automaticGainBoost)));
        foreach (var preset in Enum.GetValues<VoiceEffectPreset>()) effect.Items.Add(TextFor("Effect" + preset));
        effect.SelectedIndex = (int)VoiceEffectPreset.Off;
        var effectHint = new Label
        {
            Text = TextFor("EffectHint"), AutoSize = true, MaximumSize = new Size(440, 0), Dock = DockStyle.Top
        };
        var effectSection = Section("VoiceEffect", Flow(Field(pitch), Field(effect)),
            Flow(Field(chorus), Field(flanger), Field(phaser)), effectHint);
        var dynamicsSection = Section("Dynamics",
            Flow(gate, Field(gateThreshold), Field(boost)),
            Flow(compressor, Field(compressorThreshold), Field(compressorRatio)),
            Flow(saturation, Field(saturationDrive), Field(ceiling)));
        Controls.Add(Stack(bypass, order, noiseSection, deEsserSection, automaticGainSection, effectSection,
            dynamicsSection, saveStatus));

        foreach (var toggle in new[] { bypass, noiseReduction, deEsser, automaticGain, gate, compressor, saturation })
            toggle.CheckedChanged += (_, _) => NotifySettingsChanged();
        foreach (var number in new[]
                 {
                     noiseReductionMaximum, deEsserFrequency, deEsserThreshold, deEsserReduction, automaticGainTarget,
                     automaticGainBoost, pitch, chorus, flanger, phaser, gateThreshold, boost, compressorThreshold, compressorRatio, saturationDrive, ceiling
                 })
            number.ValueChanged += (_, _) => NotifySettingsChanged();
        effect.SelectedIndexChanged += (_, _) => NotifySettingsChanged();
        // O aviso de etapa sem perfil acompanha a caixa, inclusive ao carregar preferências.
        noiseReduction.CheckedChanged += (_, _) => ShowNoiseProfile();
        learnNoiseProfile.Click += (_, _) => LearnNoiseProfileRequested?.Invoke(this, EventArgs.Empty);

        LoadPreferences(baseline);
        ShowNoiseProfile();
        ResumeLayout(true);
    }

    internal event EventHandler? SettingsChanged;
    internal event EventHandler? LearnNoiseProfileRequested;

    // Estado vindo do dono do teste: duração do perfil em memória e se a gravação atual pode virar perfil.
    internal void SetNoiseProfileState(TimeSpan? duration, bool canLearn)
    {
        learnNoiseProfile.Enabled = canLearn;
        if (noiseProfileDuration == duration) return;
        noiseProfileDuration = duration;
        ShowNoiseProfile();
    }

    private void ShowNoiseProfile()
    {
        string text = noiseProfileDuration is { } duration
            ? StudioStrings.Format("MicrophoneVoiceChain.NoiseProfileReady", duration.TotalSeconds)
            : TextFor("NoiseProfileNone");
        // Ligada sem perfil, a etapa fica fora da reprodução; o aviso é o mesmo da mensagem do motor.
        if (noiseProfileDuration is null && noiseReduction.Checked)
            text += Environment.NewLine + StudioStrings.Get("MicrophoneNoiseProfile.Missing");
        noiseProfileStatus.Text = text;
    }

    internal void LoadPreferences(MicrophoneVoiceChainPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        loadingPreferences = true;
        try
        {
            baseline = preferences;
            bypass.Checked = preferences.Bypass;
            noiseReduction.Checked = preferences.NoiseSuppression.Enabled;
            noiseReductionMaximum.Value = (decimal)preferences.NoiseSuppression.MaximumReductionDb;

            var deEsserValues = preferences.DeEsser;
            deEsser.Checked = deEsserValues.Enabled;
            deEsserFrequency.Value = (decimal)deEsserValues.FrequencyHz;
            deEsserThreshold.Value = (decimal)deEsserValues.ThresholdDb;
            deEsserReduction.Value = (decimal)deEsserValues.MaximumReductionDb;

            var gain = preferences.AutomaticGain;
            automaticGain.Checked = gain.Enabled;
            // O alvo precisa ficar 3 dB acima do piso e 3 dB abaixo do teto preservados; as preferências
            // carregadas já foram validadas pelo componente, então o valor cabe na nova faixa.
            automaticGainTarget.Minimum = (decimal)(gain.ActivityFloorDb + 3);
            automaticGainTarget.Maximum = (decimal)(gain.CeilingDb - 3);
            automaticGainTarget.Value = (decimal)gain.TargetDb;
            automaticGainBoost.Value = (decimal)gain.MaximumBoostDb;

            effect.SelectedIndex = (int)(preferences.EffectPreset ?? VoiceEffectPreset.Off);
            pitch.Value = (decimal)(preferences.PitchSemitones ?? 0);
            chorus.Value = (decimal)(preferences.ChorusMix ?? 0) * 100;
            flanger.Value = (decimal)(preferences.FlangerMix ?? 0) * 100;
            phaser.Value = (decimal)(preferences.PhaserMix ?? 0) * 100;

            var dynamics = preferences.Dynamics;
            gate.Checked = dynamics.Gate.Enabled;
            gateThreshold.Value = (decimal)dynamics.Gate.ThresholdDb;
            boost.Value = (decimal)dynamics.BoostDb;
            compressor.Checked = dynamics.Compressor.Enabled;
            compressorThreshold.Value = (decimal)dynamics.Compressor.ThresholdDb;
            compressorRatio.Value = (decimal)dynamics.Compressor.Ratio;
            saturation.Checked = dynamics.Saturation.Enabled;
            saturationDrive.Value = (decimal)dynamics.Saturation.DriveDb;
            ceiling.Value = (decimal)dynamics.CeilingDb;
        }
        finally { loadingPreferences = false; }
    }

    // Combina os valores visíveis com os campos preservados. Os construtores DSP revalidam as faixas.
    internal MicrophoneVoiceChainPreferences CapturePreferences()
    {
        var oldDeEsser = baseline.DeEsser;
        var newDeEsser = new MicrophoneDeEsserSettings(deEsser.Checked, (double)deEsserFrequency.Value, oldDeEsser.Q,
            (double)deEsserThreshold.Value, (double)deEsserReduction.Value, oldDeEsser.AttackMs, oldDeEsser.ReleaseMs);

        var oldGain = baseline.AutomaticGain;
        var newGain = new MicrophoneAutomaticGainSettings(automaticGain.Checked, (double)automaticGainTarget.Value,
            oldGain.ActivityFloorDb, (double)automaticGainBoost.Value, oldGain.MaximumAttenuationDb, oldGain.CeilingDb,
            oldGain.AttenuationMs, oldGain.BoostMs);

        var oldDynamics = baseline.Dynamics;
        var oldGate = oldDynamics.Gate;
        var oldCompressor = oldDynamics.Compressor;
        var oldSaturation = oldDynamics.Saturation;
        var newDynamics = new MicrophoneDynamicsSettings(
            new MicrophoneGateSettings(gate.Checked, (double)gateThreshold.Value, oldGate.AttackMs, oldGate.HoldMs,
                oldGate.ReleaseMs, oldGate.HysteresisDb, oldGate.RangeDb),
            (double)boost.Value,
            new MicrophoneCompressorSettings(compressor.Checked, (double)compressorThreshold.Value,
                (double)compressorRatio.Value, oldCompressor.AttackMs, oldCompressor.ReleaseMs, oldCompressor.KneeDb,
                oldCompressor.MakeupDb),
            new MicrophoneSaturationSettings(saturation.Checked, (double)saturationDrive.Value, oldSaturation.InputDb,
                oldSaturation.OutputDb, oldSaturation.Intensity, oldSaturation.Mix),
            (double)ceiling.Value, oldDynamics.LimiterReleaseMs, oldDynamics.Bypass);

        return new(bypass.Checked, new MicrophoneDeEsserPreferences(newDeEsser),
            new MicrophoneAutomaticGainPreferences(newGain), new MicrophoneDynamicsPreferences(newDynamics),
            new MicrophoneNoiseSuppressionPreferences(noiseReduction.Checked, (double)noiseReductionMaximum.Value),
            (VoiceEffectPreset)effect.SelectedIndex, (double)pitch.Value,
            (double)(chorus.Value / 100), (double)(flanger.Value / 100), (double)(phaser.Value / 100));
    }

    internal void SetSaveStatus(string message) => saveStatus.Text = message;

    private void NotifySettingsChanged()
    {
        if (!loadingPreferences) SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string TextFor(string key) => StudioStrings.Get("MicrophoneVoiceChain." + key);

    private static CheckBox Toggle(string key) => new() { AutoSize = true, Text = TextFor(key), AccessibleName = TextFor(key) };

    private static NumericUpDown Number(string key, decimal min, decimal max, decimal value,
        int decimalPlaces = 1, decimal increment = .5m) => new()
    {
        AccessibleName = TextFor(key), Width = 84, Minimum = min, Maximum = max, Value = value,
        DecimalPlaces = decimalPlaces, Increment = increment
    };

    private static Control Field(Control input)
    {
        var field = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty
        };
        field.Controls.Add(new Label { Text = input.AccessibleName, AutoSize = true });
        field.Controls.Add(input);
        return field;
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        row.Controls.AddRange(controls);
        return row;
    }

    private static GroupBox Section(string key, params Control[] controls)
    {
        var section = new GroupBox { Text = TextFor(key), AutoSize = true, Dock = DockStyle.Top };
        section.Controls.Add(Stack(controls));
        return section;
    }

    private static TableLayoutPanel Stack(params Control[] controls)
    {
        var stack = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = controls.Length, Dock = DockStyle.Top
        };
        stack.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < controls.Length; i++)
            stack.Controls.Add(controls[i], 0, i);
        return stack;
    }
}
