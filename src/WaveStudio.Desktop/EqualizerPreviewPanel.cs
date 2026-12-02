using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

internal sealed class EqualizerPreviewPanel : UserControl
{
    internal CheckBox Activate { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.AtivarEQNestaGravacao"), AutoSize = true };
    internal TrackBar[] Bands { get; } = new TrackBar[GraphicEqualizerSettings.Frequencies.Count];
    internal TrackBar[] AdvancedBands { get; } = new TrackBar[GraphicEqualizerSettings.AdvancedFrequencies.Count];
    internal ComboBox ModeList { get; } = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, AccessibleName = StudioStrings.Get("EqualizerPreviewPanel.Mode") };
    internal ComboBox PresetList { get; } = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, AccessibleName = StudioStrings.Get("EqualizerPreviewPanel.Preset") };
    internal Button ApplyPresetButton { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.ApplyPreset"), AutoSize = true };
    internal NumericUpDown Preamp { get; } = new() { Minimum = -30, Maximum = 0, DecimalPlaces = 1, Increment = 1, Width = 75, AccessibleName = StudioStrings.Get("EqualizerPreviewPanel.PreampDoEQEmDB") };
    internal Button ResetButton { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.ZerarEQEPreamp"), AutoSize = true };
    internal ComboBox ProfileList { get; } = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, AccessibleName = StudioStrings.Get("EqualizerPreviewPanel.PerfilDoEqualizador") };
    internal TextBox ProfileName { get; } = new() { Width = 210, MaxLength = EqualizerPreferences.MaximumNameLength, PlaceholderText = StudioStrings.Get("EqualizerPreviewPanel.NomeDoPerfil"), AccessibleName = StudioStrings.Get("EqualizerPreviewPanel.NomeDoPerfil") };
    internal Button CreateProfile { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.CriarPerfil"), AutoSize = true };
    internal Button SaveProfile { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.SalvarAlteracoes"), AutoSize = true };
    internal Button RenameProfile { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.Renomear"), AutoSize = true };
    internal Button DeleteProfile { get; } = new() { Text = StudioStrings.Get("EqualizerPreviewPanel.Excluir"), AutoSize = true };
    private readonly Label profileStatus = new() { AutoSize = true, MaximumSize = new Size(700, 0) };
    private readonly Label saveStatus = new() { AutoSize = true, MaximumSize = new Size(700, 0) };
    private EqualizerPreferences basicPreferences = new();
    private EqualizerPreviewPreferences previewPreferences = new();
    private GraphicEqualizerMode Mode => previewPreferences.Mode;
    private TrackBar[] ActiveBands => Mode == GraphicEqualizerMode.Advanced ? AdvancedBands : Bands;
    private bool binding, loaded = true, frozen, writable = true;
    private readonly Func<string, bool> confirm;
    public bool IsAdjusting { get; private set; }
    internal EqualizerPreferences Preferences => Mode == GraphicEqualizerMode.Advanced ? previewPreferences.Advanced : basicPreferences;
    public (EqualizerPreferences Basic, EqualizerPreviewPreferences Preview)? CapturePreferences()
    {
        if (!loaded) return null;
        // Value valida qualquer edição numérica pendente antes que a gravação de encerramento capture o estado.
        _ = Preamp.Value;
        return (basicPreferences, previewPreferences);
    }
    internal string ProfileStatus => profileStatus.Text;
    internal string SaveStatus => saveStatus.Text;
    public event Action<EqualizerPreferences, EqualizerPreviewPreferences, bool>? PreferencesChanged;
    private readonly FlowLayoutPanel bands = new() { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
    private readonly FlowLayoutPanel advancedBands = new() { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Visible = false };
    private readonly Label safety = new() { AutoSize = true, MaximumSize = new Size(700, 0) };
    private readonly Label availability = new() { AutoSize = true };
    internal bool Supported { get; private set; }
    internal bool PreferencesLoaded => loaded;
    public GraphicEqualizerSettings Settings => new(Activate.Checked, ActiveBands.Select(b => (double)b.Value), (double)Preamp.Value, Mode);

    public EqualizerPreviewPanel(Func<string, bool>? confirm = null)
    {
        this.confirm = confirm ?? (message => MessageBox.Show(FindForm(), message, StudioStrings.Get("EqualizerPreviewPanel.PerfisDoEqualizador"), MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
        AutoSize = true; Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, Padding = new Padding(0, 12, 0, 8) };
        SuspendLayout();
        layout.SuspendLayout();
        void Add(Control item) => layout.Controls.Add(item, 0, layout.RowCount++);
        Add(new Label { Text = StudioStrings.Get("EqualizerPreviewPanel.PreviewTitle"), AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        Add(new Label { Text = StudioStrings.Get("EqualizerPreviewPanel.CompareAMesmaGravacaoOriginal"), AutoSize = true, MaximumSize = new Size(700, 0) });
        ModeList.Items.AddRange(
        [
            StudioStrings.Get("EqualizerPreviewPanel.BasicMode"),
            StudioStrings.Get("EqualizerPreviewPanel.AdvancedMode")
        ]);
        var modeRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        modeRow.Controls.AddRange([new Label { Text = ModeList.AccessibleName, AutoSize = true }, ModeList]);
        Add(modeRow);
        PresetList.Items.AddRange(
        [
            new PresetItem(StudioStrings.Get("EqualizerPreviewPanel.PresetFlat"), _ => 0),
            new PresetItem(StudioStrings.Get("EqualizerPreviewPanel.PresetBass"), frequency => frequency switch
            {
                31 or 31.5 or 62 or 63 => 4, 100 or 125 => 3, 200 or 250 => 1, _ => 0
            }),
            new PresetItem(StudioStrings.Get("EqualizerPreviewPanel.PresetTreble"), frequency => frequency switch
            {
                4000 => 1, 8000 => 3, 12500 or 16000 => 2, _ => 0
            }),
            new PresetItem(StudioStrings.Get("EqualizerPreviewPanel.PresetVoice"), frequency => frequency switch
            {
                62 or 63 or 125 => -3, 1000 => 1, 2000 or 3150 or 4000 => 2, 8000 => -1, _ => 0
            })
        ]);
        PresetList.SelectedIndex = 0;
        var presetRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        presetRow.Controls.AddRange([new Label { Text = PresetList.AccessibleName, AutoSize = true }, PresetList, ApplyPresetButton]);
        Add(presetRow);
        var profileRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        profileRow.Controls.AddRange([new Label { Text = StudioStrings.Get("EqualizerPreviewPanel.ProfileLabel"), AutoSize = true }, ProfileList, ProfileName]);
        Add(profileRow);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        actions.Controls.AddRange([CreateProfile, SaveProfile, RenameProfile, DeleteProfile]); Add(actions);
        Add(profileStatus); Add(saveStatus);
        Add(Activate); Add(availability);
        BuildBands(bands, Bands, GraphicEqualizerSettings.Frequencies.Select(frequency => (double)frequency).ToArray());
        var preampRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        preampRow.Controls.AddRange([new Label { Text = StudioStrings.Get("EqualizerPreviewPanel.EntradaPreamp30A0"), AutoSize = true }, Preamp, ResetButton]);
        Add(preampRow); Add(safety);
        Add(bands); Add(advancedBands);
        Add(new Label { Text = StudioStrings.Get("EqualizerPreviewPanel.AjustesSaoCongeladosAoIniciar"), AutoSize = true, MaximumSize = new Size(700, 0) });
        Controls.Add(layout);
        Activate.CheckedChanged += (_, _) => ParametersChanged();
        Preamp.ValueChanged += (_, _) => ParametersChanged();
        ResetButton.Click += (_, _) => UpdateValues(new(Activate.Checked, EqualizerValues.Neutral(Mode).GainsDb, 0));
        ModeList.SelectedIndexChanged += (_, _) => SelectMode();
        ApplyPresetButton.Click += (_, _) => ApplyPreset();
        ProfileList.SelectedIndexChanged += (_, _) => SelectProfile();
        CreateProfile.Click += (_, _) => RunProfile(() => Preferences.Create(ProfileName.Text), StudioStrings.Get("EqualizerPreviewPanel.PerfilCriado"));
        SaveProfile.Click += (_, _) => RunProfile(Preferences.SaveSelected, StudioStrings.Get("EqualizerPreviewPanel.AlteracoesSalvasNoPerfil"));
        RenameProfile.Click += (_, _) => RunProfile(() => Preferences.Rename(ProfileName.Text), StudioStrings.Get("EqualizerPreviewPanel.PerfilRenomeado"));
        DeleteProfile.Click += (_, _) =>
        {
            if (!CanEditProfiles || Preferences.SelectedProfileId is null) return;
            if (this.confirm(StudioStrings.Format("EqualizerPreviewPanel.ExcluirOPerfil0Os", Preferences.Profiles.Single(p => p.Id == Preferences.SelectedProfileId).Name)))
                RunProfile(Preferences.DeleteSelected, StudioStrings.Get("EqualizerPreviewPanel.PerfilExcluidoAjustesAtuaisMantidos"));
        };
        BindPreferences(); SetAvailability(false, false);
        layout.ResumeLayout(false);
        ResumeLayout(true);
    }

    private void BuildBands(FlowLayoutPanel container, TrackBar[] sliders, IReadOnlyList<double> frequencies)
    {
        container.SuspendLayout();
        for (int i = 0; i < sliders.Length; i++)
        {
            double frequency = frequencies[i];
            string name = frequency < 1000 ? StudioStrings.Format("EqualizerPreviewPanel.0Hz", frequency) : StudioStrings.Format("EqualizerPreviewPanel.0KHz", frequency / 1000);
            var column = new FlowLayoutPanel { Width = 60, Height = 172, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            var value = new Label { Text = StudioStrings.Get("EqualizerPreviewPanel.0DB"), AutoSize = true };
            var slider = new TrackBar { Orientation = Orientation.Vertical, Minimum = -15, Maximum = 15, TickFrequency = 5, Height = 118, Width = 48, AccessibleName = StudioStrings.Format("EqualizerPreviewPanel.EQ0EmDB", name) };
            sliders[i] = slider;
            column.Controls.AddRange([new Label { Text = name, AutoSize = true }, slider, value]);
            container.Controls.Add(column);
            slider.ValueChanged += (_, _) =>
            {
                value.Text = StudioStrings.Format("EqualizerPreviewPanel.0000DB", slider.Value);
                ParametersChanged();
            };
            slider.MouseDown += (_, _) => BeginAdjustment(); slider.KeyDown += (_, _) => BeginAdjustment();
            slider.MouseUp += (_, _) => EndAdjustment(); slider.KeyUp += (_, _) => EndAdjustment(); slider.Leave += (_, _) => EndAdjustment();
        }
        container.ResumeLayout(false);
    }
    public void SetAvailability(bool supported, bool frozen)
    {
        Supported = supported;
        this.frozen = frozen;
        Enabled = !frozen && loaded;
        availability.Text = supported ? StudioStrings.Get("EqualizerPreviewPanel.DisponivelEm44148") : StudioStrings.Get("EqualizerPreviewPanel.EQIndisponivelNesteFormatoRequer");
        UpdateControls();
    }
    private void UpdateControls()
    {
        Activate.Enabled = Supported;
        bands.Enabled = advancedBands.Enabled = Preamp.Enabled = ResetButton.Enabled = Supported && Activate.Checked;
        ModeList.Enabled = ProfileList.Enabled = PresetList.Enabled = ApplyPresetButton.Enabled = loaded && !frozen;
        ProfileName.Enabled = CreateProfile.Enabled = CanEditProfiles;
        RenameProfile.Enabled = DeleteProfile.Enabled = CanEditProfiles && Preferences.SelectedProfileId is not null;
        SaveProfile.Enabled = RenameProfile.Enabled;
    }
    private void ShowSafety()
    {
        var settings = Preferences.Current.ToDsp();
        safety.Text = StudioStrings.Format("EqualizerPreviewPanel.AtenuacaoAutomaticaDeSeguranca0", settings.Enabled ? settings.HeadroomDb : 0, settings.EffectivePreampDb);
    }
    private bool CanEditProfiles => loaded && !frozen && writable;
    public void BeginLoad() { loaded = false; Enabled = false; }
    public void LoadPreferences(EqualizerPreferences values, bool canSave, EqualizerPreviewPreferences? preview = null)
    {
        basicPreferences = values;
        previewPreferences = preview ?? new();
        loaded = true; writable = canSave; BindPreferences(); Enabled = !frozen; UpdateControls();
        SetSaveStatus(canSave ? StudioStrings.Get("EqualizerPreviewPanel.AjustesCarregadosAlteracoesSeraoLembradas") : StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
    }
    public void SetWritable(bool value) { writable = value; UpdateControls(); }
    public void SetSaveStatus(string message) => saveStatus.Text = message;
    internal void BeginAdjustment() { if (!binding && loaded && !frozen) { IsAdjusting = true; NotifyChanged(false); } }
    internal void EndAdjustment() { if (IsAdjusting) { IsAdjusting = false; NotifyChanged(false); } }

    private void ParametersChanged()
    {
        if (binding || !loaded || frozen) return;
        SetActivePreferences(Preferences.WithCurrent(new(Activate.Checked, ActiveBands.Select(b => (double)b.Value).ToArray(), (double)Preamp.Value)));
        ShowSafety(); ShowProfileStatus(); UpdateControls(); NotifyChanged(false);
    }

    private void SelectMode()
    {
        if (binding || !loaded || frozen || ModeList.SelectedIndex < 0) return;
        var mode = (GraphicEqualizerMode)ModeList.SelectedIndex;
        if (mode == Mode) return;
        previewPreferences = new(mode, previewPreferences.Advanced);
        BindPreferences();
        NotifyChanged(false);
    }

    private void ApplyPreset()
    {
        if (!loaded || frozen || PresetList.SelectedItem is not PresetItem preset) return;
        if (Preferences.HasUnsavedChanges() && !confirm(StudioStrings.Get("EqualizerPreviewPanel.ConfirmPreset"))) return;
        var gains = Preferences.Current.ToDsp().CenterFrequenciesHz.Select(preset.Gain).ToArray();
        UpdateValues(new(Activate.Checked, gains, 0));
    }

    private void UpdateValues(EqualizerValues values)
    {
        SetActivePreferences(Preferences.WithCurrent(values));
        binding = true;
        try { BindValues(); }
        finally { binding = false; }
        ShowSafety(); ShowProfileStatus(); UpdateControls(); NotifyChanged(false);
    }

    private void SetActivePreferences(EqualizerPreferences updated)
    {
        if (Mode == GraphicEqualizerMode.Advanced) previewPreferences = new(Mode, updated);
        else basicPreferences = updated;
    }

    private void NotifyChanged(bool saveNow) => PreferencesChanged?.Invoke(basicPreferences, previewPreferences, saveNow);

    private void BindValues()
    {
        Activate.Checked = Preferences.Current.Enabled;
        var sliders = ActiveBands;
        for (int i = 0; i < sliders.Length; i++) sliders[i].Value = (int)Preferences.Current.GainsDb[i];
        Preamp.Value = (decimal)Preferences.Current.PreampDb;
    }
    private void BindPreferences()
    {
        binding = true;
        try
        {
            ModeList.SelectedIndex = (int)Mode;
            if (Mode == GraphicEqualizerMode.Advanced && AdvancedBands[0] is null)
                BuildBands(advancedBands, AdvancedBands, GraphicEqualizerSettings.AdvancedFrequencies);
            bands.Visible = Mode == GraphicEqualizerMode.Basic;
            advancedBands.Visible = Mode == GraphicEqualizerMode.Advanced;
            BindValues();
            ProfileList.Items.Clear(); ProfileList.Items.Add(new ProfileItem(null, StudioStrings.Get("EqualizerPreviewPanel.Padrao")));
            foreach (var profile in Preferences.Profiles) ProfileList.Items.Add(new ProfileItem(profile.Id, profile.Name));
            ProfileList.SelectedIndex = Preferences.SelectedProfileId is null ? 0 : Preferences.Profiles.Select(p => p.Id).ToList().IndexOf(Preferences.SelectedProfileId) + 1;
            ProfileName.Text = Preferences.SelectedProfileId is null ? "" : Preferences.Profiles.Single(p => p.Id == Preferences.SelectedProfileId).Name;
        }
        finally { binding = false; }
        ShowSafety(); ShowProfileStatus(); UpdateControls();
    }
    private void ShowProfileStatus() => profileStatus.Text = Preferences.HasUnsavedChanges()
        ? StudioStrings.Get("EqualizerPreviewPanel.AjustesDiferentesDoPerfilCrie")
        : StudioStrings.Get("EqualizerPreviewPanel.AjustesIguaisAoPerfilSelecionado");
    private void SelectProfile()
    {
        if (binding || !loaded || frozen || ProfileList.SelectedItem is not ProfileItem item) return;
        if (item.Id == Preferences.SelectedProfileId) return;
        if (Preferences.HasUnsavedChanges() && !confirm(StudioStrings.Get("EqualizerPreviewPanel.TrocarDePerfilSemSalvar")))
        { BindPreferences(); return; }
        SetActivePreferences(Preferences.Apply(item.Id)); BindPreferences(); NotifyChanged(true);
    }
    private void RunProfile(Func<EqualizerPreferences> action, string message)
    {
        if (!CanEditProfiles) return;
        try { SetActivePreferences(action()); BindPreferences(); NotifyChanged(true); profileStatus.Text = message + (Preferences.HasUnsavedChanges() ? StudioStrings.Get("EqualizerPreviewPanel.AjustesDiferentesDoPerfil") : ""); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException) { profileStatus.Text = error.Message; }
    }
    private sealed record PresetItem(string Name, Func<double, double> Gain) { public override string ToString() => Name; }
    private sealed record ProfileItem(string? Id, string Name) { public override string ToString() => Name; }
}
