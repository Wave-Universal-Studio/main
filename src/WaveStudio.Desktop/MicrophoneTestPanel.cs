using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

internal sealed class MicrophoneTestPanel : UserControl
{
    private readonly MicrophoneTestSession session;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private readonly Label devices = new() { AutoSize = true, Dock = DockStyle.Fill };
    private readonly Label status = new() { AutoSize = true, Dock = DockStyle.Fill, AccessibleName = StudioStrings.Get("MicrophoneTestPanel.EstadoDoTesteDeMicrofone") };
    private readonly Label time = new() { AutoSize = true, Dock = DockStyle.Fill };
    private readonly Button record = new() { Text = StudioStrings.Get("MicrophoneTestPanel.GravarTeste"), AutoSize = true };
    private readonly Button stop = new() { Text = StudioStrings.Get("MicrophoneTestPanel.StopRecording"), AutoSize = true };
    private readonly Button play = new() { Text = StudioStrings.Get("MicrophoneTestPanel.OuvirGravacao"), AutoSize = true };
    private readonly Button playEqualized = new() { Text = StudioStrings.Get("MicrophoneTestPanel.OuvirComEQ"), AutoSize = true };
    private readonly Button playWithEffects = new() { Text = StudioStrings.Get("AdvancedPreview.Play"), AutoSize = true };
    private readonly Button playWithVoiceChain = new() { Text = StudioStrings.Get("MicrophoneVoiceChain.Play"), AutoSize = true };
    private readonly EqualizerPreviewPanel equalizer = new();
    private readonly CheckBox advancedControls = new()
    {
        Text = StudioStrings.Get("AdvancedPreview.Expand"), AutoSize = true, Appearance = Appearance.Button
    };
    private readonly Panel advancedHost = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Dock = DockStyle.Top, Visible = false };
    private AdvancedPreviewPanel? advanced;
    private AdvancedEffectsPreferences advancedPreferences = new();
    private string advancedSaveStatus = "";
    // Cadeia de voz F7: painel criado só ao expandir, preferências em bypass até serem carregadas.
    private readonly CheckBox voiceChainControls = new()
    {
        Text = StudioStrings.Get("MicrophoneVoiceChain.Expand"), AutoSize = true, Appearance = Appearance.Button
    };
    private readonly Panel voiceChainHost = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Dock = DockStyle.Top, Visible = false };
    private MicrophoneVoiceChainPanel? voiceChain;
    private MicrophoneVoiceChainPreferences voiceChainPreferences = new();
    private string voiceChainSaveStatus = "";
    // Redução de ruído da cadeia: desligada a cada abertura e ainda fora das preferências gravadas.
    // Só atua com o perfil em memória aprendido de uma gravação sem fala, por clique explícito.
    private MicrophoneNoiseSuppressionSettings noiseReduction = MicrophoneNoiseSuppressionSettings.Off;
    // Etapa opcional depois da cadeia de voz na mesma reprodução. Começa em "somente a cadeia", vale
    // apenas nesta abertura (não é gravada nas preferências) e só é lida no clique explícito.
    private readonly ComboBox voiceChainFollow = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 260,
        AccessibleName = StudioStrings.Get("MicrophoneVoiceChain.Follow")
    };
    private readonly Label voiceChainFollowHint = new() { AutoSize = true, MaximumSize = new Size(700, 0) };
    private readonly Label protection = new() { AutoSize = true, MaximumSize = new Size(700, 0) };
    private readonly Button stopPlayback = new() { Text = StudioStrings.Get("MicrophoneTestPanel.PararReproducao"), AutoSize = true };
    private readonly Button clear = new() { Text = StudioStrings.Get("MicrophoneTestPanel.LimparTeste"), AutoSize = true };
    private readonly TrackBar level = new() { Minimum = 0, Maximum = 100, Value = 20, TickFrequency = 10, Width = 270, AccessibleName = StudioStrings.Get("MicrophoneTestPanel.NivelDigitalDaReproducaoDo") };
    private readonly Label levelValue = new() { Text = StudioStrings.Get("MicrophoneTestPanel.20"), AutoSize = true };
    private readonly MicrophoneInputMeter inputMeter = new();
    private string? inputId;
    private string? outputId;
    private bool stopped;
    private bool timerDisposed;
    private int pending;
    private MixFormatSnapshot? inputFormat;
    private MixFormatSnapshot? outputFormat;
    internal MicrophoneTestSnapshot Snapshot => session.Latest;
    internal Button RecordButton => record;
    internal Button PlayButton => play;
    internal TrackBar TestLevel => level;
    internal Button PlayEqualizedButton => playEqualized;
    internal EqualizerPreviewPanel Equalizer => equalizer;
    internal CheckBox AdvancedControlsToggle => advancedControls;
    internal CheckBox VoiceChainControlsToggle => voiceChainControls;
    internal Button PlayWithVoiceChainButton => playWithVoiceChain;
    internal ComboBox VoiceChainFollowSelector => voiceChainFollow;
    internal Label VoiceChainFollowHint => voiceChainFollowHint;
    internal MicrophoneInputMeter InputMeter => inputMeter;
    internal event Action<AdvancedEffectsPreferences>? AdvancedPreferencesChanged;
    internal event Action<MicrophoneVoiceChainPreferences>? VoiceChainPreferencesChanged;

    public MicrophoneTestPanel(MicrophoneTestSession? session = null)
    {
        this.session = session ?? new MicrophoneTestSession();
        Dock = DockStyle.Fill;
        AutoScroll = true;
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(18), ColumnCount = 1, MinimumSize = new Size(480, 0) };
        SuspendLayout();
        layout.SuspendLayout();
        void Add(Control control) => layout.Controls.Add(control, 0, layout.RowCount++);
        Add(new Label { Text = StudioStrings.Get("MicrophoneTestPanel.TestarMicrofone"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        Add(new Label { Text = StudioStrings.Get("MicrophoneTestPanel.UseFonesEVolumeBaixo"), AutoSize = true, MaximumSize = new Size(700, 0), Margin = new Padding(3, 14, 3, 14) });
        Add(devices);
        Add(inputMeter);
        Add(new Label { Text = StudioStrings.Get("MicrophoneTestPanel.EscolhaEntradaESaidaNa"), AutoSize = true, MaximumSize = new Size(700, 0), Margin = new Padding(3, 10, 3, 10) });
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        buttons.Controls.AddRange([record, stop, play, playEqualized, playWithEffects, playWithVoiceChain, stopPlayback, clear]);
        Add(buttons);
        // A ordem dos itens segue VoiceChainFollow: nada, EQ gráfico, efeitos avançados.
        voiceChainFollow.Items.AddRange([StudioStrings.Get("MicrophoneVoiceChain.FollowNone"),
            StudioStrings.Get("MicrophoneVoiceChain.FollowEqualizer"), StudioStrings.Get("MicrophoneVoiceChain.FollowEffects")]);
        voiceChainFollow.SelectedIndex = (int)VoiceChainFollow.None;
        var follow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        follow.Controls.AddRange([
            new Label { Text = StudioStrings.Get("MicrophoneVoiceChain.Follow"), AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 7, 3, 3) },
            voiceChainFollow, voiceChainFollowHint]);
        Add(follow);
        Add(new Label { Text = StudioStrings.Get("MicrophoneTestPanel.OuvirGravacaoOriginalSemEQ"), AutoSize = true, MaximumSize = new Size(700, 0) });
        Add(new Label { Text = StudioStrings.Get("MicrophoneTestPanel.NivelDigitalParaOuvirO"), AutoSize = true, MaximumSize = new Size(700, 0), Margin = new Padding(3, 16, 3, 3) });
        var levels = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        levels.Controls.AddRange([level, levelValue]);
        Add(levels);
        Add(time);
        Add(status);
        Add(protection);
        Add(equalizer);
        Add(advancedControls);
        Add(advancedHost);
        Add(voiceChainControls);
        Add(voiceChainHost);
        Add(new Label { Text = StudioStrings.Get("MicrophoneTestPanel.AudioSomenteEmMemoriaApagado"), AutoSize = true, MaximumSize = new Size(700, 0), Margin = new Padding(3, 20, 3, 3) });
        Controls.Add(layout);
        record.Click += async (_, _) => await RunAsync(this.session.RecordAsync);
        stop.Click += async (_, _) => await RunAsync(this.session.StopAsync);
        play.Click += async (_, _) => await RunAsync(() => this.session.PlayAsync(level.Value / 100f));
        playEqualized.Click += async (_, _) =>
        {
            var settings = equalizer.Settings;
            await RunAsync(() => this.session.PlayEqualizedAsync(level.Value / 100f, settings));
        };
        playWithEffects.Click += async (_, _) =>
        {
            var settings = (advanced?.CapturePreferences() ?? advancedPreferences).ToDsp();
            await RunAsync(() => this.session.PlayWithEffectsAsync(level.Value / 100f, settings));
        };
        // A cadeia de voz vem primeiro; depois, no máximo uma etapa escolhida (EQ gráfico ou efeitos
        // avançados), nunca as duas. Tudo é lido no clique, que é sempre explícito.
        playWithVoiceChain.Click += async (_, _) =>
        {
            // Sem perfil compatível o motor retira a redução de ruído e avisa; as demais etapas seguem.
            var settings = VoiceChainSettings(voiceChain?.CapturePreferences() ?? voiceChainPreferences,
                voiceChain?.CaptureNoiseReduction() ?? noiseReduction);
            var next = SelectedVoiceChainFollow;
            var graphic = next == VoiceChainFollow.Equalizer ? equalizer.Settings : null;
            var effects = next == VoiceChainFollow.Effects ? (advanced?.CapturePreferences() ?? advancedPreferences).ToDsp() : null;
            await RunAsync(() => this.session.PlayWithVoiceChainAsync(level.Value / 100f, settings, graphic, effects));
        };
        voiceChainFollow.SelectedIndexChanged += (_, _) => ShowSnapshot();
        advancedControls.CheckedChanged += (_, _) => SetAdvancedVisibility();
        voiceChainControls.CheckedChanged += (_, _) => SetVoiceChainVisibility();
        stopPlayback.Click += async (_, _) => await RunAsync(this.session.StopAsync);
        clear.Click += async (_, _) => await RunAsync(this.session.ClearAsync);
        level.ValueChanged += (_, _) => levelValue.Text = $"{level.Value}%";
        timer.Tick += (_, _) => { ShowSnapshot(); inputMeter.RefreshInvalidation(); };
        ShowSnapshot();
        layout.ResumeLayout(false);
        ResumeLayout(true);
        timer.Start();
    }

    internal void BeginEqualizerLoad()
    {
        equalizer.BeginLoad();
        ShowSnapshot();
    }

    internal AdvancedEffectsPreferences? CaptureAdvancedPreferences() =>
        equalizer.PreferencesLoaded ? advanced?.CapturePreferences() ?? advancedPreferences : null;

    internal void LoadAdvancedPreferences(AdvancedEffectsPreferences preferences, bool canSave)
    {
        advancedPreferences = preferences;
        advanced?.LoadPreferences(preferences);
        SetAdvancedSaveStatus(StudioStrings.Get(canSave ? "EqualizerPreviewPanel.AjustesCarregadosAlteracoesSeraoLembradas"
            : "EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
        ShowSnapshot();
    }

    internal void SetAdvancedSaveStatus(string message)
    {
        advancedSaveStatus = message;
        advanced?.SetSaveStatus(message);
    }

    internal MicrophoneVoiceChainPreferences? CaptureVoiceChainPreferences() =>
        equalizer.PreferencesLoaded ? voiceChain?.CapturePreferences() ?? voiceChainPreferences : null;

    internal void LoadVoiceChainPreferences(MicrophoneVoiceChainPreferences preferences, bool canSave)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        voiceChainPreferences = preferences;
        voiceChain?.LoadPreferences(preferences);
        SetVoiceChainSaveStatus(StudioStrings.Get(canSave ? "EqualizerPreviewPanel.AjustesCarregadosAlteracoesSeraoLembradas"
            : "EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
        ShowSnapshot();
    }

    internal void SetVoiceChainSaveStatus(string message)
    {
        voiceChainSaveStatus = message;
        voiceChain?.SetSaveStatus(message);
    }

    private void SetVoiceChainVisibility()
    {
        if (voiceChainControls.Checked && voiceChain is null)
        {
            var panel = new MicrophoneVoiceChainPanel();
            panel.LoadPreferences(voiceChainPreferences);
            panel.LoadNoiseReduction(noiseReduction);
            panel.SetSaveStatus(voiceChainSaveStatus);
            voiceChain = panel;
            voiceChainHost.Controls.Add(panel);
            panel.SettingsChanged += (_, _) =>
            {
                voiceChainPreferences = panel.CapturePreferences();
                VoiceChainPreferencesChanged?.Invoke(voiceChainPreferences);
                ShowSnapshot();
            };
            // Não grava preferências: a redução de ruído vale só nesta abertura.
            panel.NoiseReductionChanged += (_, _) =>
            {
                noiseReduction = panel.CaptureNoiseReduction();
                ShowSnapshot();
            };
            // Clique explícito: a gravação atual, feita sem fala, vira perfil em memória e é descartada.
            panel.LearnNoiseProfileRequested += async (_, _) => await RunAsync(session.LearnNoiseProfileAsync);
        }
        voiceChainHost.Visible = voiceChainControls.Checked;
        voiceChainControls.Text = StudioStrings.Get(voiceChainControls.Checked
            ? "MicrophoneVoiceChain.Collapse" : "MicrophoneVoiceChain.Expand");
        ShowSnapshot();
    }

    private void SetAdvancedVisibility()
    {
        if (advancedControls.Checked && advanced is null)
        {
            var panel = new AdvancedPreviewPanel();
            panel.LoadPreferences(advancedPreferences);
            panel.SetSaveStatus(advancedSaveStatus);
            advanced = panel;
            advancedHost.Controls.Add(panel);
            panel.SettingsChanged += (_, _) =>
            {
                advancedPreferences = panel.CapturePreferences();
                AdvancedPreferencesChanged?.Invoke(advancedPreferences);
                ShowSnapshot();
            };
        }
        advancedHost.Visible = advancedControls.Checked;
        advancedControls.Text = StudioStrings.Get(advancedControls.Checked ? "AdvancedPreview.Collapse" : "AdvancedPreview.Expand");
        ShowSnapshot();
    }

    public void SelectDevices(DeviceSnapshot? input, DeviceSnapshot? output, bool invalidate = false)
    {
        if (stopped) return;
        string? nextInput = input?.State == EndpointState.Active ? input.Id : null;
        string? nextOutput = output?.State == EndpointState.Active ? output.Id : null;
        devices.Text = StudioStrings.Format("MicrophoneTestPanel.Microfone01Saida2", input?.Name ?? StudioStrings.Get("MicrophoneTestPanel.Indisponivel"), (nextInput is null ? StudioStrings.Get("MicrophoneTestPanel.Indisponivel2") : ""), output?.Name ?? StudioStrings.Get("MicrophoneTestPanel.Indisponivel"), (nextOutput is null ? StudioStrings.Get("MicrophoneTestPanel.Indisponivel2") : ""));
        if (!invalidate && nextInput == inputId && nextOutput == outputId && inputFormat == input?.MixFormat && outputFormat == output?.MixFormat) return;
        inputId = nextInput;
        outputId = nextOutput;
        inputFormat = input?.MixFormat;
        outputFormat = output?.MixFormat;
        inputMeter.InvalidateSelection();
        inputMeter.RefreshInvalidation();
        _ = RunAsync(() => session.SelectAsync(inputId, outputId));
    }

    // Pode ser chamado diretamente pelo callback de notificação ou energia. Não acessa WinForms aqui.
    public Task InvalidateAsync()
    {
        inputMeter.InvalidateSelection();
        return session.SelectAsync(null, null);
    }

    public void BindInputMeter(AudioWatchSelection target) => inputMeter.BindSelection(target, inputId);
    public void EnableInputMeter(bool enabled) => inputMeter.SetMeteringEnabled(enabled);
    public void ShowInputPeak(AudioWatchSnapshot? snapshot, long now) => inputMeter.ShowSnapshot(snapshot, now);

    private async Task RunAsync(Func<Task> action)
    {
        if (stopped) return;
        pending++;
        ShowSnapshot();
        bool failed = false;
        try { await action(); }
        catch (Exception) { failed = true; }
        finally
        {
            pending--;
            if (!stopped)
            {
                ShowSnapshot();
                if (failed) status.Text = StudioStrings.Get("MicrophoneTestPanel.NaoFoiPossivelCompletarA");
            }
        }
    }

    private void ShowSnapshot()
    {
        var value = session.Latest;
        bool busy = value.State is MicrophoneTestState.Recording or MicrophoneTestState.Playing or MicrophoneTestState.Stopping;
        record.Enabled = pending == 0 && !stopped && value.CanRecord && equalizer.PreferencesLoaded;
        play.Enabled = pending == 0 && !stopped && value.CanPlay && equalizer.PreferencesLoaded;
        bool eqSupported = value.RecordedSampleRate is not null ? value.EqualizerSupported
            : inputFormat is not null && GraphicEqualizerSettings.SupportsRate(inputFormat.SampleRate);
        equalizer.SetAvailability(eqSupported, stopped || pending != 0 || busy);
        playEqualized.Enabled = play.Enabled && eqSupported && equalizer.Activate.Checked;
        advancedControls.Enabled = !stopped && pending == 0 && !busy && equalizer.PreferencesLoaded;
        if (advanced is not null)
        {
            advanced.SetRecordedSampleRate(value.RecordedSampleRate);
            advanced.Enabled = advancedControls.Enabled && eqSupported;
        }
        playWithEffects.Enabled = play.Enabled && eqSupported && advancedPreferences.HasEffects;
        // A cadeia aceita as mesmas taxas do EQ (44,1 e 48 kHz) e o clipe já é mono ou estéreo;
        // em bypass ou sem etapa ativa não há o que ouvir.
        voiceChainControls.Enabled = advancedControls.Enabled;
        if (voiceChain is not null)
        {
            voiceChain.Enabled = voiceChainControls.Enabled;
            voiceChain.SetNoiseProfileState(value.NoiseProfileDuration,
                voiceChainControls.Enabled && value.CanLearnNoiseProfile);
        }
        voiceChainFollow.Enabled = voiceChainControls.Enabled;
        // A etapa escolhida precisa estar ligada; caso contrário o botão fica bloqueado e o aviso explica.
        bool followReady = SelectedVoiceChainFollow switch
        {
            VoiceChainFollow.Equalizer => equalizer.Activate.Checked,
            VoiceChainFollow.Effects => advancedPreferences.HasEffects,
            _ => true
        };
        voiceChainFollowHint.Text = followReady ? "" : StudioStrings.Get("MicrophoneVoiceChain.FollowInactive");
        // Sem perfil em memória a redução de ruído não conta: ligar só ela não libera o botão.
        var voiceSettings = VoiceChainSettings(voiceChainPreferences, noiseReduction);
        if (value.NoiseProfileDuration is null) voiceSettings = voiceSettings.WithoutNoiseSuppression();
        playWithVoiceChain.Enabled = play.Enabled && eqSupported && voiceSettings.IsActive && followReady;
        clear.Enabled = pending == 0 && !stopped && value.CanClear;
        stop.Enabled = !stopped && value.State == MicrophoneTestState.Recording;
        stopPlayback.Enabled = !stopped && value.State == MicrophoneTestState.Playing;
        level.Enabled = !stopped && pending == 0 && !busy;
        status.Text = value.Message;
        status.ForeColor = value.State == MicrophoneTestState.Recording ? Color.Firebrick : SystemColors.ControlText;
        time.Text = StudioStrings.Format("MicrophoneTestPanel.Gravado0F110S", value.RecordedDuration.TotalSeconds, Math.Min(12, value.Elapsed.TotalSeconds));
        protection.Text = StudioStrings.Format("MicrophoneTestPanel.UltimaReproducao0AmostrasLimitadas", value.PlaybackMode ?? StudioStrings.Get("MicrophoneTestPanel.Nenhuma"), value.LimitedSamples, value.SanitizedSamples);
        if (value.LimiterFrames > 0)
            protection.Text += Environment.NewLine + StudioStrings.Format("AdvancedPreview.LimiterFrames", value.LimiterFrames);
    }

    private VoiceChainFollow SelectedVoiceChainFollow => voiceChainFollow.SelectedIndex switch
    {
        (int)VoiceChainFollow.Equalizer => VoiceChainFollow.Equalizer,
        (int)VoiceChainFollow.Effects => VoiceChainFollow.Effects,
        _ => VoiceChainFollow.None
    };

    private enum VoiceChainFollow { None, Equalizer, Effects }

    // Cadeia gravada nas preferências mais a redução de ruído desta abertura, com o mesmo bypass.
    private static MicrophoneVoiceChainSettings VoiceChainSettings(MicrophoneVoiceChainPreferences preferences,
        MicrophoneNoiseSuppressionSettings noise)
    {
        var saved = preferences.ToDsp();
        return new(saved.DeEsser, saved.AutomaticGain, saved.Dynamics, saved.Bypass, noise);
    }

    public async ValueTask StopAsync()
    {
        if (timerDisposed) return;
        stopped = true;
        inputMeter.Stop();
        timer.Stop();
        ShowSnapshot();
        try
        {
            await session.DisposeAsync();
            timer.Dispose();
            timerDisposed = true;
        }
        catch
        {
            if (!IsDisposed) status.Text = session.Latest.Message;
            throw;
        }
    }
}
