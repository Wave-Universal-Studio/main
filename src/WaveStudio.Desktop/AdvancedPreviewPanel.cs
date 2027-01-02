using WaveStudio.Audio.Dsp;
using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

internal sealed class AdvancedPreviewPanel : UserControl
{
    private readonly CheckBox equalizer = Toggle("EnableEqualizer");
    private readonly NumericUpDown preamp = Number("Preamp", (decimal)ParametricEqualizerSettings.MinimumPreampDb,
        (decimal)ParametricEqualizerSettings.MaximumPreampDb, 0);
    private readonly ListView filters = new()
    {
        AccessibleName = TextFor("Filters"), View = View.Details, HeaderStyle = ColumnHeaderStyle.None,
        MultiSelect = false, FullRowSelect = true, HideSelection = false, Height = 95, Dock = DockStyle.Top
    };
    private readonly Button add = ButtonFor("AddFilter");
    private readonly Button remove = ButtonFor("RemoveFilter");
    private readonly Button importPreset = ButtonFor("ImportPreset");
    private readonly Label importStatus = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly Func<string?> choosePresetFile;
    private readonly Func<ParametricEqualizerSettings, string, bool> confirmPresetImport;
    private readonly CheckBox filterEnabled = Toggle("EnableFilter");
    private readonly ComboBox filterType = new()
    {
        AccessibleName = TextFor("Type"), DropDownStyle = ComboBoxStyle.DropDownList, Width = 163
    };
    private readonly NumericUpDown frequency = Number("Frequency", (decimal)ParametricFilterSettings.MinimumFrequencyHz,
        (decimal)ParametricFilterSettings.MaximumFrequencyHz, 1000, decimalPlaces: 1, increment: 10);
    private readonly NumericUpDown gain = Number("Gain", (decimal)ParametricFilterSettings.MinimumGainDb,
        (decimal)ParametricFilterSettings.MaximumGainDb, 0);
    private readonly NumericUpDown q = Number("Q", (decimal)ParametricFilterSettings.MinimumQ,
        (decimal)ParametricFilterSettings.MaximumQ, (decimal)ParametricFilterSettings.DefaultQ, decimalPlaces: 4);
    private readonly CheckBox compressor = Toggle("EnableCompressor");
    private readonly NumericUpDown threshold = Number("Threshold", -60, 0, -18);
    private readonly NumericUpDown ratio = Number("Ratio", 1, 20, 3);
    private readonly NumericUpDown attack = Number("Attack", .1m, 200, 10);
    private readonly NumericUpDown compressorRelease = Number("CompressorRelease", 5, 1000, 100);
    private readonly CheckBox limiter = Toggle("EnableLimiter");
    private readonly NumericUpDown ceiling = Number("Ceiling", -24, 0, -1);
    private readonly NumericUpDown limiterRelease = Number("LimiterRelease", 1, 500, 80);
    // Imagem estéreo (F10-I8): tudo desligado por padrão; os limites vêm de StereoImageSettings.
    private readonly CheckBox swapChannels = Toggle("SwapChannels");
    private readonly CheckBox mono = Toggle("MonoMix");
    private readonly NumericUpDown crossfeedLevel = Number("CrossfeedLevel", 0, 1, 0, decimalPlaces: 2, increment: .05m);
    private readonly NumericUpDown crossfeedCutoff = Number("CrossfeedCutoff",
        (decimal)StereoImageSettings.MinimumCrossfeedCutoffHz, (decimal)StereoImageSettings.MaximumCrossfeedCutoffHz,
        (decimal)StereoImageSettings.DefaultCrossfeedCutoffHz, decimalPlaces: 0, increment: 10);
    private readonly NumericUpDown crossfeedDelay = Number("CrossfeedDelay",
        (decimal)StereoImageSettings.MinimumCrossfeedDelayMicroseconds, (decimal)StereoImageSettings.MaximumCrossfeedDelayMicroseconds,
        (decimal)StereoImageSettings.DefaultCrossfeedDelayMicroseconds, decimalPlaces: 0, increment: 10);
    private readonly Label stereoImageNote = new() { AutoSize = true, Dock = DockStyle.Top, Text = TextFor("StereoImageNote") };
    // Largura estéreo e graves mono (F10-I10): neutros por padrão; os limites vêm de StereoWidthSettings e
    // StereoBassMonoSettings. A normalização começa ligada, como no padrão DSP.
    private readonly NumericUpDown stereoWidth = Number("StereoWidth",
        (decimal)StereoWidthSettings.MinimumWidth, (decimal)StereoWidthSettings.MaximumWidth,
        (decimal)StereoWidthSettings.NeutralWidth, decimalPlaces: 2, increment: .05m);
    private readonly CheckBox normalizeWidth = Toggle("NormalizeWidth", isChecked: true);
    private readonly CheckBox invertLeft = Toggle("InvertLeftPolarity");
    private readonly CheckBox invertRight = Toggle("InvertRightPolarity");
    private readonly CheckBox bassMono = Toggle("BassMono");
    private readonly NumericUpDown bassMonoCrossover = Number("BassMonoCrossover",
        (decimal)StereoBassMonoSettings.MinimumCrossoverHz, (decimal)StereoBassMonoSettings.MaximumCrossoverHz,
        (decimal)StereoBassMonoSettings.DefaultCrossoverHz, decimalPlaces: 0, increment: 10);
    private readonly Label stereoWidthNote = new() { AutoSize = true, Dock = DockStyle.Top, Text = TextFor("StereoWidthNote") };
    // Delay e reverb (EFX-I15): desligados por padrão, com os padrões e limites de PlaybackDelaySettings e
    // PlaybackReverbSettings; o damping de cada um é um liga/desliga mais o corte (ver as preferências).
    private readonly CheckBox delay = Toggle("EnableDelay");
    private readonly NumericUpDown delayTime = Number("DelayTime",
        (decimal)PlaybackDelaySettings.MinimumDelayMs, (decimal)PlaybackDelaySettings.MaximumDelayMs,
        (decimal)PlaybackDelaySettings.Off.DelayMs, decimalPlaces: 0, increment: 10);
    private readonly NumericUpDown delayFeedback = Number("DelayFeedback", 0, (decimal)PlaybackDelaySettings.MaximumFeedback,
        (decimal)PlaybackDelaySettings.Off.Feedback, decimalPlaces: 2, increment: .05m);
    private readonly NumericUpDown delayMix = Number("DelayMix", 0, 1, (decimal)PlaybackDelaySettings.Off.Mix,
        decimalPlaces: 2, increment: .05m);
    private readonly CheckBox delayDamping = Toggle("DelayDamping");
    private readonly NumericUpDown delayDampingFrequency = Number("DelayDampingFrequency",
        (decimal)PlaybackDelaySettings.MinimumDampingHz, (decimal)PlaybackDelaySettings.MaximumDampingHz,
        (decimal)PlaybackDelayPreferences.DefaultDampingHz, decimalPlaces: 0, increment: 100);
    private readonly CheckBox delayPingPong = Toggle("DelayPingPong");
    private readonly CheckBox reverb = Toggle("EnableReverb");
    private readonly NumericUpDown reverbPreDelay = Number("ReverbPreDelay",
        (decimal)PlaybackReverbSettings.MinimumPreDelayMs, (decimal)PlaybackReverbSettings.MaximumPreDelayMs,
        (decimal)PlaybackReverbSettings.Off.PreDelayMs, decimalPlaces: 0, increment: 1);
    private readonly NumericUpDown reverbRoomSize = Number("ReverbRoomSize",
        (decimal)PlaybackEarlyReflectionsSettings.MinimumRoomSize, (decimal)PlaybackEarlyReflectionsSettings.MaximumRoomSize,
        (decimal)PlaybackReverbSettings.Off.RoomSize, decimalPlaces: 2, increment: .05m);
    private readonly NumericUpDown reverbDecay = Number("ReverbDecay",
        (decimal)PlaybackReverbTailSettings.MinimumDecaySeconds, (decimal)PlaybackReverbTailSettings.MaximumDecaySeconds,
        (decimal)PlaybackReverbSettings.Off.DecaySeconds, decimalPlaces: 1, increment: .1m);
    private readonly CheckBox reverbDamping = Toggle("ReverbDamping");
    private readonly NumericUpDown reverbDampingFrequency = Number("ReverbDampingFrequency",
        (decimal)PlaybackReverbTailSettings.MinimumDampingHz, (decimal)PlaybackReverbTailSettings.MaximumDampingHz,
        (decimal)PlaybackReverbPreferences.DefaultDampingHz, decimalPlaces: 0, increment: 100);
    private readonly NumericUpDown reverbTailBalance = Number("ReverbTailBalance", 0, 1,
        (decimal)PlaybackReverbSettings.Off.TailBalance, decimalPlaces: 2, increment: .05m);
    private readonly NumericUpDown reverbMix = Number("ReverbMix", 0, 1, (decimal)PlaybackReverbSettings.Off.Mix,
        decimalPlaces: 2, increment: .05m);
    private readonly Label ambienceNote = new() { AutoSize = true, Dock = DockStyle.Top, Text = TextFor("AmbienceNote") };
    // Virtual bass e normalização de loudness (EFX-I17): desligados por padrão, com os padrões e limites de
    // VirtualBassSettings e LoudnessNormalizerSettings; os ajustes são lembrados mesmo desligados.
    private readonly CheckBox virtualBass = Toggle("EnableVirtualBass");
    private readonly NumericUpDown virtualBassCutoff = Number("VirtualBassCutoff",
        (decimal)VirtualBassSettings.MinimumCutoffHz, (decimal)VirtualBassSettings.MaximumCutoffHz,
        (decimal)VirtualBassSettings.Off.CutoffHz, decimalPlaces: 0, increment: 5);
    private readonly NumericUpDown virtualBassHarmonics = Number("VirtualBassHarmonics",
        (decimal)VirtualBassSettings.MinimumHarmonicsDb, (decimal)VirtualBassSettings.MaximumHarmonicsDb,
        (decimal)VirtualBassSettings.Off.HarmonicsDb, increment: .5m);
    private readonly CheckBox virtualBassRemoveLows = Toggle("VirtualBassRemoveLows");
    private readonly Label virtualBassNote = new() { AutoSize = true, Dock = DockStyle.Top, Text = TextFor("VirtualBassNote") };
    private readonly CheckBox loudness = Toggle("EnableLoudness");
    private readonly NumericUpDown loudnessTarget = Number("LoudnessTarget",
        (decimal)LoudnessNormalizerSettings.MinimumTargetLufs, (decimal)LoudnessNormalizerSettings.MaximumTargetLufs,
        (decimal)LoudnessNormalizerSettings.Off.TargetLufs, increment: .5m);
    private readonly NumericUpDown loudnessMaxBoost = Number("LoudnessMaxBoost", 0,
        (decimal)LoudnessNormalizerSettings.MaximumGainChangeDb, (decimal)LoudnessNormalizerSettings.Off.MaxBoostDb,
        increment: .5m);
    private readonly NumericUpDown loudnessMaxCut = Number("LoudnessMaxCut", 0,
        (decimal)LoudnessNormalizerSettings.MaximumGainChangeDb, (decimal)LoudnessNormalizerSettings.Off.MaxCutDb,
        increment: .5m);
    private readonly NumericUpDown loudnessSpeed = Number("LoudnessSpeed",
        (decimal)LoudnessNormalizerSettings.MinimumAdjustDbPerSecond,
        (decimal)LoudnessNormalizerSettings.MaximumAdjustDbPerSecond,
        (decimal)LoudnessNormalizerSettings.Off.AdjustDbPerSecond, increment: .5m);
    private readonly NumericUpDown loudnessCeiling = Number("LoudnessCeiling",
        (decimal)LoudnessNormalizerSettings.MinimumCeilingDb, (decimal)LoudnessNormalizerSettings.MaximumCeilingDb,
        (decimal)LoudnessNormalizerSettings.Off.CeilingDb);
    private readonly NumericUpDown loudnessRelease = Number("LoudnessRelease",
        (decimal)LoudnessNormalizerSettings.MinimumReleaseMs, (decimal)LoudnessNormalizerSettings.MaximumReleaseMs,
        (decimal)LoudnessNormalizerSettings.Off.ReleaseMs, decimalPlaces: 0, increment: 5);
    private readonly Label loudnessNote = new() { AutoSize = true, Dock = DockStyle.Top, Text = TextFor("LoudnessNote") };
    // Limitador com antecipação (EFX-I19): desligado por padrão, com os limites de LookaheadCeilingSettings.
    private readonly CheckBox lookahead = Toggle("EnableLookahead");
    private readonly NumericUpDown lookaheadTime = Number("LookaheadTime",
        (decimal)PlaybackLookaheadLimiter.MinimumLookaheadMs, (decimal)PlaybackLookaheadLimiter.MaximumLookaheadMs,
        (decimal)LookaheadCeilingSettings.Off.LookaheadMs, increment: .5m);
    private readonly NumericUpDown lookaheadCeiling = Number("LookaheadCeiling", -24, 0,
        (decimal)LookaheadCeilingSettings.Off.CeilingDb);
    private readonly NumericUpDown lookaheadRelease = Number("LookaheadRelease", 1, 500,
        (decimal)LookaheadCeilingSettings.Off.ReleaseMs);
    private readonly CheckBox lookaheadTruePeak = Toggle("LookaheadTruePeak");
    private readonly Label lookaheadNote = new() { AutoSize = true, Dock = DockStyle.Top, Text = TextFor("LookaheadNote") };
    private readonly ParametricResponsePlot response = new();
    private readonly Label responseText = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly Label saveStatus = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly FlowLayoutPanel filterEditor;
    private bool bindingFilter, loadingPreferences;
    private int? recordedSampleRate;

    // Os dois delegados existem para os testes substituírem o seletor de arquivo e a confirmação modal.
    internal AdvancedPreviewPanel(Func<string?>? choosePresetFile = null,
        Func<ParametricEqualizerSettings, string, bool>? confirmPresetImport = null)
    {
        this.choosePresetFile = choosePresetFile ?? ChoosePresetFile;
        this.confirmPresetImport = confirmPresetImport ?? ((preview, message) =>
            ParametricPresetImportDialog.Confirm(FindForm(), preview, recordedSampleRate, message));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        AccessibleName = TextFor("Title");
        SuspendLayout();

        filterType.Items.AddRange(Enum.GetValues<ParametricFilterType>().Select(type => new FilterChoice(type)).ToArray());
        filterType.SelectedIndex = 0;
        filters.Columns.Add(TextFor("Filters"), 200);
        filters.ClientSizeChanged += (_, _) =>
            filters.Columns[0].Width = Math.Max(1, filters.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);

        filterEditor = Flow(filterEnabled, Field(filterType), Field(frequency), Field(gain), Field(q));
        response.ClientSizeChanged += (_, _) =>
        {
            var maximum = new Size(Math.Max(1, response.ClientSize.Width), 0);
            if (responseText.MaximumSize != maximum) responseText.MaximumSize = maximum;
            if (saveStatus.MaximumSize != maximum) saveStatus.MaximumSize = maximum;
            if (importStatus.MaximumSize != maximum) importStatus.MaximumSize = maximum;
            if (stereoImageNote.MaximumSize != maximum) stereoImageNote.MaximumSize = maximum;
            if (stereoWidthNote.MaximumSize != maximum) stereoWidthNote.MaximumSize = maximum;
            if (ambienceNote.MaximumSize != maximum) ambienceNote.MaximumSize = maximum;
            if (virtualBassNote.MaximumSize != maximum) virtualBassNote.MaximumSize = maximum;
            if (loudnessNote.MaximumSize != maximum) loudnessNote.MaximumSize = maximum;
            if (lookaheadNote.MaximumSize != maximum) lookaheadNote.MaximumSize = maximum;
        };
        var eq = Section("Equalizer", Flow(equalizer, Field(preamp)), filters, Flow(add, remove, importPreset),
            importStatus, filterEditor, response, responseText);
        // A normalização de loudness entra na cadeia depois do compressor e antes do nível e do limitador
        // (EFX-I16); na seção, as linhas dela ficam entre as do compressor e a do limitador. Linhas curtas,
        // que não quebram na largura mínima (480) em nenhum idioma: no CI 49062814626 a versão com quatro
        // campos por linha quebrou em es-ES e a última linha passou da altura calculada do painel.
        var dynamics = Section("Dynamics",
            Flow(compressor, Field(threshold), Field(ratio), Field(attack), Field(compressorRelease)),
            Flow(loudness, Field(loudnessTarget), Field(loudnessSpeed)),
            Flow(Field(loudnessMaxBoost), Field(loudnessMaxCut)),
            Flow(Field(loudnessCeiling), Field(loudnessRelease)),
            Flow(limiter, Field(ceiling), Field(limiterRelease)), loudnessNote,
            // Última etapa da cadeia (EFX-I18), também em linhas curtas.
            Flow(lookahead, Field(lookaheadTime)), Flow(Field(lookaheadCeiling), Field(lookaheadRelease)),
            Flow(lookaheadTruePeak), lookaheadNote);
        // A imagem estéreo, a largura e os graves mono entram na cadeia depois do equalizador e antes da
        // dinâmica, nessa ordem (F10-I7/F10-I9); a seção segue a mesma ordem visual.
        var stereo = Section("StereoImage", Flow(swapChannels, mono),
            Flow(Field(crossfeedLevel), Field(crossfeedCutoff), Field(crossfeedDelay)), stereoImageNote,
            Flow(Field(stereoWidth), normalizeWidth), Flow(invertLeft, invertRight),
            Flow(bassMono, Field(bassMonoCrossover)), stereoWidthNote);
        // Delay e reverb entram na cadeia logo depois do equalizador, antes das etapas estéreo (EFX-I14); a
        // seção fica entre o equalizador e a imagem estéreo, na mesma ordem visual.
        var ambience = Section("Ambience",
            Flow(delay, Field(delayTime), Field(delayFeedback), Field(delayMix)),
            Flow(delayDamping, Field(delayDampingFrequency), delayPingPong),
            Flow(reverb, Field(reverbPreDelay), Field(reverbRoomSize), Field(reverbDecay)),
            Flow(reverbDamping, Field(reverbDampingFrequency), Field(reverbTailBalance), Field(reverbMix)), ambienceNote);
        // O virtual bass entra na cadeia logo depois do equalizador, antes do delay e do reverb (EFX-I16); a
        // seção fica entre o equalizador e o ambiente, na mesma ordem visual, também em linhas curtas.
        var bass = Section("VirtualBass", Flow(virtualBass, virtualBassRemoveLows),
            Flow(Field(virtualBassCutoff), Field(virtualBassHarmonics)), virtualBassNote);
        Controls.Add(Stack(eq, bass, ambience, stereo, dynamics, saveStatus));
        WatchTables(this);

        add.Click += (_, _) => AddFilter();
        remove.Click += (_, _) => RemoveFilter();
        importPreset.Click += (_, _) => ImportPreset();
        filters.SelectedIndexChanged += (_, _) =>
        {
            if (!loadingPreferences) LoadSelectedFilter();
        };
        filterEnabled.CheckedChanged += (_, _) => EditSelectedFilter();
        filterType.SelectedIndexChanged += (_, _) => EditSelectedFilter();
        foreach (var number in new[] { frequency, gain, q })
            number.ValueChanged += (_, _) => EditSelectedFilter();
        equalizer.CheckedChanged += (_, _) => NotifyEqualizerChanged();
        preamp.ValueChanged += (_, _) => NotifyEqualizerChanged();
        foreach (var toggle in new[] { compressor, limiter, swapChannels, mono, normalizeWidth, invertLeft, invertRight, bassMono,
                     delay, delayDamping, delayPingPong, reverb, reverbDamping, virtualBass, virtualBassRemoveLows, loudness,
                     lookahead, lookaheadTruePeak })
            toggle.CheckedChanged += (_, _) => NotifySettingsChanged();
        foreach (var number in new[] { threshold, ratio, attack, compressorRelease, ceiling, limiterRelease,
                     crossfeedLevel, crossfeedCutoff, crossfeedDelay, stereoWidth, bassMonoCrossover,
                     delayTime, delayFeedback, delayMix, delayDampingFrequency,
                     reverbPreDelay, reverbRoomSize, reverbDecay, reverbDampingFrequency, reverbTailBalance, reverbMix,
                     virtualBassCutoff, virtualBassHarmonics, loudnessTarget, loudnessMaxBoost, loudnessMaxCut, loudnessSpeed,
                     loudnessCeiling, loudnessRelease, lookaheadTime, lookaheadCeiling, lookaheadRelease })
            number.ValueChanged += (_, _) => NotifySettingsChanged();

        LoadSelectedFilter();
        UpdateResponse();
        ResumeLayout(true);
    }

    internal bool SettleEnabled = true; // TEMPORÁRIO do diagnóstico
    internal int SettleCount;
    private bool settling;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        SettleStaleLayout();
    }

    internal long SettleTicks;
    internal int SettleFull;

    private void SettleStaleLayout()
    {
        if (!SettleEnabled || settling) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        if (StaleTable(this) is not { } stale) { SettleTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start; return; }
        SettleCount++;
        settling = true;
        try
        {
            for (Control child = stale; child != this && child.Parent is { } parent; child = parent)
                parent.PerformLayout(child, "PreferredSize");
            if (StaleTable(this) is not null)
            {
                SettleFull++;
                LayoutInnermostFirst(this);
            }
        }
        finally
        {
            settling = false;
            SettleTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        }
    }

    private void WatchTables(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is TableLayoutPanel) child.Layout += (_, _) => SettleStaleLayout();
            WatchTables(child);
        }
    }

    private static TableLayoutPanel? StaleTable(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (StaleTable(child) is { } inner) return inner;
            if (child is TableLayoutPanel table && table.GetRowHeights().Sum() > table.ClientSize.Height) return table;
        }
        return null;
    }

    private static void LayoutInnermostFirst(Control parent)
    {
        foreach (Control child in parent.Controls)
            if (child.Controls.Count > 0) LayoutInnermostFirst(child);
        parent.PerformLayout();
    }

    internal event EventHandler? SettingsChanged;

    internal void SetRecordedSampleRate(int? rate)
    {
        if (recordedSampleRate == rate) return;
        recordedSampleRate = rate;
        UpdateResponse();
    }

    internal bool HasEffects => CapturePreferences().HasEffects;

    internal AdvancedEffectsPreferences CapturePreferences()
    {
        var (equalizer, compressor, limiter) = Snapshot();
        return new(equalizer, compressor, limiter, SnapshotStereoImage(), SnapshotStereoWidth(), SnapshotStereoBassMono(),
            SnapshotDelay(), SnapshotReverb(), SnapshotVirtualBass(), SnapshotLoudness(), SnapshotLookaheadCeiling());
    }

    internal void LoadPreferences(AdvancedEffectsPreferences preferences)
    {
        loadingPreferences = true;
        filters.BeginUpdate();
        try
        {
            equalizer.Checked = preferences.EqualizerEnabled;
            preamp.Value = (decimal)preferences.PreampDb;
            filters.Items.Clear();
            foreach (var filter in preferences.Filters)
                filters.Items.Add(new ListViewItem(FilterSummary(filter)) { Tag = filter });

            compressor.Checked = preferences.Compressor.Enabled;
            threshold.Value = (decimal)preferences.Compressor.ThresholdDb;
            ratio.Value = (decimal)preferences.Compressor.Ratio;
            attack.Value = (decimal)preferences.Compressor.AttackMs;
            compressorRelease.Value = (decimal)preferences.Compressor.ReleaseMs;
            limiter.Checked = preferences.Limiter.Enabled;
            ceiling.Value = (decimal)preferences.Limiter.CeilingDb;
            limiterRelease.Value = (decimal)preferences.Limiter.ReleaseMs;
            var image = preferences.Image;
            swapChannels.Checked = image.SwapChannels;
            mono.Checked = image.Mono;
            crossfeedLevel.Value = (decimal)image.CrossfeedLevel;
            crossfeedCutoff.Value = (decimal)image.CrossfeedCutoffHz;
            crossfeedDelay.Value = (decimal)image.CrossfeedDelayMicroseconds;
            var width = preferences.Width;
            stereoWidth.Value = (decimal)width.Width;
            normalizeWidth.Checked = width.Normalize;
            invertLeft.Checked = width.InvertLeftPolarity;
            invertRight.Checked = width.InvertRightPolarity;
            bassMono.Checked = preferences.BassMono.Enabled;
            bassMonoCrossover.Value = (decimal)preferences.BassMono.CrossoverHz;
            var delaySettings = preferences.DelayEffect;
            delay.Checked = delaySettings.Enabled;
            delayTime.Value = (decimal)delaySettings.DelayMs;
            delayFeedback.Value = (decimal)delaySettings.Feedback;
            delayMix.Value = (decimal)delaySettings.Mix;
            delayDamping.Checked = delaySettings.DampingEnabled;
            delayDampingFrequency.Value = (decimal)delaySettings.DampingHz;
            delayPingPong.Checked = delaySettings.PingPong;
            var reverbSettings = preferences.ReverbEffect;
            reverb.Checked = reverbSettings.Enabled;
            reverbPreDelay.Value = (decimal)reverbSettings.PreDelayMs;
            reverbRoomSize.Value = (decimal)reverbSettings.RoomSize;
            reverbDecay.Value = (decimal)reverbSettings.DecaySeconds;
            reverbDamping.Checked = reverbSettings.DampingEnabled;
            reverbDampingFrequency.Value = (decimal)reverbSettings.DampingHz;
            reverbTailBalance.Value = (decimal)reverbSettings.TailBalance;
            reverbMix.Value = (decimal)reverbSettings.Mix;
            var bassSettings = preferences.VirtualBassEffect;
            virtualBass.Checked = bassSettings.Enabled;
            virtualBassCutoff.Value = (decimal)bassSettings.CutoffHz;
            virtualBassHarmonics.Value = (decimal)bassSettings.HarmonicsDb;
            virtualBassRemoveLows.Checked = bassSettings.RemoveOriginalLows;
            var loudnessSettings = preferences.LoudnessEffect;
            loudness.Checked = loudnessSettings.Enabled;
            loudnessTarget.Value = (decimal)loudnessSettings.TargetLufs;
            loudnessMaxBoost.Value = (decimal)loudnessSettings.MaxBoostDb;
            loudnessMaxCut.Value = (decimal)loudnessSettings.MaxCutDb;
            loudnessSpeed.Value = (decimal)loudnessSettings.AdjustDbPerSecond;
            loudnessCeiling.Value = (decimal)loudnessSettings.CeilingDb;
            loudnessRelease.Value = (decimal)loudnessSettings.ReleaseMs;
            var lookaheadSettings = preferences.LookaheadCeilingEffect;
            lookahead.Checked = lookaheadSettings.Enabled;
            lookaheadTime.Value = (decimal)lookaheadSettings.LookaheadMs;
            lookaheadCeiling.Value = (decimal)lookaheadSettings.CeilingDb;
            lookaheadRelease.Value = (decimal)lookaheadSettings.ReleaseMs;
            lookaheadTruePeak.Checked = lookaheadSettings.TruePeakDetection;
            LoadSelectedFilter();
        }
        finally
        {
            filters.EndUpdate();
            loadingPreferences = false;
        }

        UpdateResponse();
    }

    internal void SetSaveStatus(string message) => saveStatus.Text = message;

    internal (ParametricEqualizerSettings Equalizer, CompressorSettings Compressor, LimiterSettings Limiter) Snapshot() =>
        (SnapshotEqualizer(),
            new(compressor.Checked, (double)threshold.Value, (double)ratio.Value, (double)attack.Value, (double)compressorRelease.Value),
            new(limiter.Checked, (double)ceiling.Value, (double)limiterRelease.Value));

    internal StereoImagePreferences SnapshotStereoImage() =>
        new(swapChannels.Checked, (double)crossfeedLevel.Value, (double)crossfeedCutoff.Value, mono.Checked,
            (double)crossfeedDelay.Value);

    internal StereoWidthPreferences SnapshotStereoWidth() =>
        new((double)stereoWidth.Value, invertLeft.Checked, invertRight.Checked, normalizeWidth.Checked);

    internal StereoBassMonoPreferences SnapshotStereoBassMono() => new(bassMono.Checked, (double)bassMonoCrossover.Value);

    internal PlaybackDelayPreferences SnapshotDelay() =>
        new(delay.Checked, (double)delayTime.Value, (double)delayFeedback.Value, (double)delayMix.Value,
            delayDamping.Checked, (double)delayDampingFrequency.Value, delayPingPong.Checked);

    internal PlaybackReverbPreferences SnapshotReverb() =>
        new(reverb.Checked, (double)reverbPreDelay.Value, (double)reverbRoomSize.Value, (double)reverbDecay.Value,
            reverbDamping.Checked, (double)reverbDampingFrequency.Value, (double)reverbTailBalance.Value,
            (double)reverbMix.Value);

    internal VirtualBassPreferences SnapshotVirtualBass() =>
        new(virtualBass.Checked, (double)virtualBassCutoff.Value, (double)virtualBassHarmonics.Value,
            virtualBassRemoveLows.Checked);

    internal LoudnessPreferences SnapshotLoudness() =>
        new(loudness.Checked, (double)loudnessTarget.Value, (double)loudnessMaxBoost.Value, (double)loudnessMaxCut.Value,
            (double)loudnessSpeed.Value, (double)loudnessCeiling.Value, (double)loudnessRelease.Value);

    internal LookaheadCeilingPreferences SnapshotLookaheadCeiling() =>
        new(lookahead.Checked, (double)lookaheadCeiling.Value, (double)lookaheadRelease.Value, (double)lookaheadTime.Value,
            lookaheadTruePeak.Checked);

    private ParametricEqualizerSettings SnapshotEqualizer()
    {
        var selected = SelectedFilter;
        var entries = filters.Items.Cast<ListViewItem>()
            .Select(item => item == selected ? ReadFilterEditor() : SettingsOf(item));
        return new(equalizer.Checked, entries, (double)preamp.Value);
    }

    private ListViewItem? SelectedFilter =>
        filters.SelectedItems.Count == 0 ? null : filters.SelectedItems[0];

    private void AddFilter()
    {
        if (filters.Items.Count >= ParametricEqualizerSettings.MaxFilters) return;

        var settings = new ParametricFilterSettings(ParametricFilterType.Peak, 1000, enabled: false);
        var item = filters.Items.Add(new ListViewItem(FilterSummary(settings)) { Tag = settings });
        item.Selected = true;
        item.EnsureVisible();
        LoadSelectedFilter();
        NotifyEqualizerChanged();
    }

    private void RemoveFilter()
    {
        if (SelectedFilter is not { } selected) return;

        int index = selected.Index;
        filters.Items.RemoveAt(index);
        if (filters.Items.Count > 0)
            filters.Items[Math.Min(index, filters.Items.Count - 1)].Selected = true;
        LoadSelectedFilter();
        NotifyEqualizerChanged();
    }

    // Importa um preset do Equalizer APO/Peace ou do AutoEQ. Arquivo ilegível ou recusado e cancelamento não
    // mudam nada; ao confirmar, só os filtros e a pré-amplificação são substituídos. O liga/desliga do
    // equalizador, o compressor, o limitador, a imagem estéreo, a largura, os graves mono, o delay, o
    // reverb, o virtual bass, a normalização e o limitador com antecipação continuam como estavam: importar não liga efeito algum.
    private void ImportPreset()
    {
        if (choosePresetFile() is not { } path) return;

        var read = ParametricPresetFile.TryRead(path, out string text);
        if (read == ParametricPresetFileStatus.Unreadable)
        {
            importStatus.Text = TextFor("ImportUnreadable");
            return;
        }

        var result = read == ParametricPresetFileStatus.TooLong ? null : ParametricPresetImporter.Parse(text);
        if (result is not { Succeeded: true })
        {
            var error = result?.Error ?? ParametricPresetImportError.TooLong;
            string reason = TextFor("ImportError." + error);
            int line = result?.LineNumber ?? 0;
            importStatus.Text = line > 0
                ? StudioStrings.Format("AdvancedPreview.ImportFailedAtLine", line, reason)
                : StudioStrings.Format("AdvancedPreview.ImportFailed", reason);
            return;
        }

        string message = StudioStrings.Format("AdvancedPreview.ImportConfirm", result.Filters.Count, result.PreampDb,
            Path.GetFileName(path));
        if (!confirmPresetImport(result.CreateSettings(enabled: true), message))
        {
            importStatus.Text = TextFor("ImportCancelled");
            return;
        }

        var (current, compressorSettings, limiterSettings) = Snapshot();
        LoadPreferences(new AdvancedEffectsPreferences(result.CreateSettings(current.Enabled), compressorSettings,
            limiterSettings, SnapshotStereoImage(), SnapshotStereoWidth(), SnapshotStereoBassMono(), SnapshotDelay(),
            SnapshotReverb(), SnapshotVirtualBass(), SnapshotLoudness(), SnapshotLookaheadCeiling()));
        importStatus.Text = StudioStrings.Format("AdvancedPreview.ImportDone", result.Filters.Count);
        NotifySettingsChanged();
    }

    private string? ChoosePresetFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = TextFor("ImportDialogTitle"), Filter = TextFor("ImportFileFilter"),
            CheckFileExists = true, Multiselect = false, RestoreDirectory = true
        };
        var owner = FindForm();
        var answer = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return answer == DialogResult.OK ? dialog.FileName : null;
    }

    private void LoadSelectedFilter()
    {
        bindingFilter = true;
        try
        {
            var selected = SelectedFilter;
            if (selected is not null)
            {
                var settings = SettingsOf(selected);
                filterEnabled.Checked = settings.Enabled;
                filterType.SelectedIndex = (int)settings.Type;
                frequency.Value = (decimal)settings.FrequencyHz;
                gain.Value = (decimal)settings.GainDb;
                q.Value = (decimal)settings.Q;
            }

            add.Enabled = filters.Items.Count < ParametricEqualizerSettings.MaxFilters;
            remove.Enabled = filterEditor.Enabled = selected is not null;
            gain.Enabled = HasFilterGain;
        }
        finally
        {
            bindingFilter = false;
        }
    }

    private void EditSelectedFilter()
    {
        if (bindingFilter || SelectedFilter is not { } selected) return;

        var settings = ReadFilterEditor();
        selected.Tag = settings;
        selected.Text = FilterSummary(settings);
        gain.Enabled = HasFilterGain;
        NotifyEqualizerChanged();
    }

    private bool HasFilterGain => ParametricFilterSettings.HasGain(((FilterChoice)filterType.SelectedItem!).Type);

    private ParametricFilterSettings ReadFilterEditor() =>
        new(((FilterChoice)filterType.SelectedItem!).Type, (double)frequency.Value, (double)gain.Value,
            (double)q.Value, filterEnabled.Checked);

    private void NotifyEqualizerChanged()
    {
        if (loadingPreferences) return;
        UpdateResponse();
        NotifySettingsChanged();
    }

    private void UpdateResponse()
    {
        response.ShowResponse(SnapshotEqualizer(), recordedSampleRate);
        responseText.Text = response.AccessibleDescription;
    }

    private void NotifySettingsChanged()
    {
        if (!loadingPreferences) SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static ParametricFilterSettings SettingsOf(ListViewItem item) => (ParametricFilterSettings)item.Tag!;

    private static string FilterSummary(ParametricFilterSettings settings) => StudioStrings.Format(
        settings.Enabled ? "AdvancedPreview.FilterSummary" : "AdvancedPreview.FilterSummaryOff",
        TextFor(settings.Type.ToString()), settings.FrequencyHz);

    private static string TextFor(string key) => StudioStrings.Get("AdvancedPreview." + key);

    private static CheckBox Toggle(string key, bool isChecked = false) =>
        new() { AutoSize = true, Text = TextFor(key), AccessibleName = TextFor(key), Checked = isChecked };

    private static Button ButtonFor(string key) => new() { AutoSize = true, Text = TextFor(key), AccessibleName = TextFor(key) };

    private static NumericUpDown Number(string key, decimal min, decimal max, decimal value,
        int decimalPlaces = 1, decimal increment = .1m) => new()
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
        // Montagem com o layout suspenso: o contêiner ainda não tem pai, então ResumeLayout(true) faz uma
        // única passada de layout com todos os filhos, igual à que a última inclusão faria, sem as
        // passadas intermediárias (diagnóstico de 09/12/2026 em NEXT_TASK).
        field.SuspendLayout();
        field.Controls.Add(new Label { Text = input.AccessibleName, AutoSize = true });
        field.Controls.Add(input);
        field.ResumeLayout(true);
        return field;
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        row.SuspendLayout();
        row.Controls.AddRange(controls);
        row.ResumeLayout(true);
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
        // Cada inclusão numa TableLayoutPanel com AutoSize refaz o layout e mede de novo todos os filhos já
        // incluídos; suspenso, o layout acontece uma vez só no fim, com o mesmo resultado final.
        stack.SuspendLayout();
        stack.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < controls.Length; i++)
            stack.Controls.Add(controls[i], 0, i);
        stack.ResumeLayout(true);
        return stack;
    }

    private sealed record FilterChoice(ParametricFilterType Type)
    {
        public override string ToString() => TextFor(Type.ToString());
    }
}
