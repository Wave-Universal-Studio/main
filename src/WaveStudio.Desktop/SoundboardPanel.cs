using WaveStudio.Audio;
using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

// Seletores modais substituíveis nos testes; nulo significa que o usuário cancelou.
internal sealed record SoundboardDialogs(Func<string?> ChooseFile, Func<Color, Color?> ChooseColor,
    Func<string?>? ChooseSaveFile = null, Func<int, bool>? ConfirmClear = null);

// Gravação curta do teste de microfone (F8-I16): se há uma parada e a cópia dela como WAV em memória.
internal sealed record SoundboardRecording(Func<bool> Available, Func<Task<byte[]?>> Export);

// Primeira tela do soundboard (F8-I6): grade de pads, editor do pad escolhido e parada geral. Um som só
// toca por clique do usuário, na saída de reprodução selecionada em Dispositivos. Os arquivos são lidos
// somente para leitura, fora da thread da interface, e só depois que a tela é aberta pela primeira vez.
// A única escrita é salvar a gravação do teste de microfone no arquivo que o usuário escolher (F8-I16).
internal sealed class SoundboardPanel : UserControl
{
    private const int MinimumVisiblePads = 8;
    private const int DefaultMasterDb = -12;
    // Teto da soma dos sons decodificados (512 MB em float), para um banco de arquivos longos não esgotar a memória.
    private const long MaximumBankSamples = 128L * 1024 * 1024;
    // Posições da lista de teclas antes das teclas em si: "Padrão" e "Nenhuma".
    private const int FixedKeyItems = 2;
    // Mesma ordem de SoundboardPadPreferences.Keys.
    private static readonly Keys[] ShortcutKeys = [.. SoundboardPadPreferences.Keys.Select(name => Enum.Parse<Keys>(name))];
    private static readonly SoundboardPadPreferences EmptyPad = new("", "#2F6FDB", SoundboardPlaybackMode.OneShot, 0, null, null);
    // Atalhos globais (F8-I15): o identificador 0 é "Parar tudo" (Backspace); o pad N usa N.
    private const int StopAllHotkey = 0;
    private const HotkeyModifiers GlobalModifiers =
        HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.NoRepeat;

    private readonly SoundboardSession session;
    private readonly SoundboardDialogs dialogs;
    private readonly ISoundboardHotkeys hotkeys;
    private readonly SoundboardRecording? recording;
    private readonly Dictionary<int, (HotkeyModifiers Modifiers, Keys Key)> registeredKeys = [];
    private readonly List<PadView> views = [];
    private readonly SoundboardPadPreferences[] pads = Enumerable.Repeat(EmptyPad, SoundboardSession.PadCount).ToArray();
    private readonly SoundboardClip?[] clips = new SoundboardClip?[SoundboardSession.PadCount];
    private readonly string?[] padStates = new string?[SoundboardSession.PadCount];
    private readonly int[] loads = new int[SoundboardSession.PadCount];
    private readonly SemaphoreSlim reading = new(1, 1); // Um arquivo por vez limita o pico de memória.
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private readonly FlowLayoutPanel grid = new() { AutoSize = true, Dock = DockStyle.Fill };
    private readonly Label output = Text("Output");
    private readonly Label status = Text("Status");
    private readonly Label saveStatus = Text("SaveStatus");
    private readonly Label editing = Text("Editing");
    private readonly Label keyStatus = Text("KeyStatus");
    private readonly CheckBox globalToggle = new() { Name = "GlobalKeys", AutoSize = true, Text = StudioStrings.Get("Soundboard.GlobalKeys") };
    private readonly Label globalStatus = Text("GlobalKeyStatus");
    private readonly Button stopAll = Command("StopAll", "Soundboard.StopAll");
    private readonly Button pause = Command("PausePad", "Soundboard.Pause");
    private readonly Button addPads = Command("AddPads", "Soundboard.AddPads");
    private readonly Button chooseFile = Command("ChooseFile", "Soundboard.ChooseFile");
    private readonly Button removeFile = Command("RemoveFile", "Soundboard.RemoveFile");
    private readonly Button duplicate = Command("DuplicatePad", "Soundboard.Duplicate");
    private readonly Button saveRecording = Command("SaveRecording", "Soundboard.SaveRecording");
    private readonly Button clearPad = Command("ClearPad", "Soundboard.ClearPad");
    private readonly Button color = Command("PadColor", "Soundboard.Color");
    private readonly NumericUpDown master = Number("Master", "Soundboard.Master", -60, 0, DefaultMasterDb);
    private readonly TextBox name = new() { Name = "PadName", Width = 220, MaxLength = SoundboardPadPreferences.MaximumNameLength,
        AccessibleName = StudioStrings.Get("Soundboard.Name") };
    private readonly ComboBox mode = new() { Name = "PadMode", Width = 220, DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = StudioStrings.Get("Soundboard.Mode") };
    private readonly ComboBox shortcut = new() { Name = "PadKey", Width = 220, DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = StudioStrings.Get("Soundboard.Key") };
    private readonly NumericUpDown volume = Number("PadVolume", "Soundboard.Volume", -60, 0, 0, decimals: 1);
    private readonly NumericUpDown group = Number("PadGroup", "Soundboard.Group", 0, SoundboardPad.MaximumExclusiveGroup, 0);
    private readonly NumericUpDown trimStart = Seconds("PadTrimStart", "Soundboard.TrimStart", SoundboardPadCut.MaximumTrimMs);
    private readonly NumericUpDown trimEnd = Seconds("PadTrimEnd", "Soundboard.TrimEnd", SoundboardPadCut.MaximumTrimMs);
    private readonly NumericUpDown fadeIn = Seconds("PadFadeIn", "Soundboard.FadeIn", SoundboardPadCut.MaximumFadeMs);
    private readonly NumericUpDown fadeOut = Seconds("PadFadeOut", "Soundboard.FadeOut", SoundboardPadCut.MaximumFadeMs);
    private readonly CheckBox normalize = new() { Name = "PadNormalize", AutoSize = true,
        Text = StudioStrings.Get("Soundboard.Normalize") };
    private readonly NumericUpDown pitch = Number("PadPitch", "Soundboard.Pitch",
        -SoundboardClipEditing.MaximumPitchSemitones, SoundboardClipEditing.MaximumPitchSemitones, 0);
    private readonly NumericUpDown speed = Number("PadSpeed", "Soundboard.Speed",
        SoundboardClipEditing.MinimumSpeedPercent, SoundboardClipEditing.MaximumSpeedPercent, 100);
    private int selected;
    private bool binding;
    private bool opened;
    private bool stopped;
    private bool saving;
    private bool globalKeys;
    private string? outputId;
    private string? notice;

    internal event Action<SoundboardPreferences>? PreferencesChanged;

    public SoundboardPanel(SoundboardSession? session = null, SoundboardDialogs? dialogs = null,
        ISoundboardHotkeys? hotkeys = null, SoundboardRecording? recording = null)
    {
        this.recording = recording;
        this.hotkeys = hotkeys ?? new SoundboardHotkeys();
        this.hotkeys.Pressed += PressGlobal;
        this.session = session ?? new SoundboardSession();
        this.dialogs = dialogs ?? new(ChooseSoundFile, ChooseColor, ChooseRecordingFile, ConfirmClear);
        this.session.Edit(engine => engine.SetMasterVolume(DefaultMasterDb));
        Dock = DockStyle.Fill;
        AutoScroll = true;
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), ColumnCount = 1 };
        SuspendLayout();
        layout.SuspendLayout();
        // A ordem segue SoundboardPlaybackMode.
        mode.Items.AddRange([StudioStrings.Get("Soundboard.ModeOneShot"), StudioStrings.Get("Soundboard.ModeLoop"),
            StudioStrings.Get("Soundboard.ModeHold"), StudioStrings.Get("Soundboard.ModeToggle")]);
        mode.DropDownWidth = Math.Max(mode.Width, mode.Items.Cast<string>().Max(item => TextRenderer.MeasureText(item, Font).Width) + 24);
        shortcut.Items.AddRange([StudioStrings.Get("Soundboard.KeyDefault"), StudioStrings.Get("Soundboard.KeyNone"),
            .. SoundboardPadPreferences.Keys.Select(KeyLabel)]);
        shortcut.DropDownWidth = Math.Max(shortcut.Width,
            shortcut.Items.Cast<string>().Max(item => TextRenderer.MeasureText(item, Font).Width) + 24);
        void Add(Control control) => layout.Controls.Add(control, 0, layout.RowCount++);
        Add(Hint("Soundboard.Hint"));
        Add(Hint("Soundboard.KeysHint"));
        Add(globalToggle);
        Add(Hint("Soundboard.GlobalKeysHint"));
        Add(globalStatus);
        Add(output);
        Add(Row(pause, stopAll, addPads));
        Add(Row(Caption("Soundboard.Master"), master));
        Add(Hint("Soundboard.MasterHint"));
        Add(status);
        Add(grid);
        editing.Font = new Font(Font, FontStyle.Bold);
        Add(editing);
        Add(Row(chooseFile, removeFile, color));
        Add(Row(duplicate));
        Add(Hint("Soundboard.DuplicateHint"));
        Add(Row(clearPad));
        Add(Hint("Soundboard.ClearHint"));
        Add(Row(saveRecording));
        Add(Hint("Soundboard.SaveRecordingHint"));
        Add(Row(Caption("Soundboard.Name"), name));
        Add(Row(Caption("Soundboard.Mode"), mode));
        Add(Row(Caption("Soundboard.Key"), shortcut));
        Add(Hint("Soundboard.KeyHint"));
        Add(keyStatus);
        Add(Row(Caption("Soundboard.Volume"), volume));
        Add(Row(Caption("Soundboard.Group"), group));
        Add(Hint("Soundboard.GroupHint"));
        Add(Row(Caption("Soundboard.TrimStart"), trimStart));
        Add(Row(Caption("Soundboard.TrimEnd"), trimEnd));
        Add(Row(Caption("Soundboard.FadeIn"), fadeIn));
        Add(Row(Caption("Soundboard.FadeOut"), fadeOut));
        Add(Hint("Soundboard.CutHint"));
        Add(Row(Caption("Soundboard.Pitch"), pitch));
        Add(Row(Caption("Soundboard.Speed"), speed));
        Add(Hint("Soundboard.PitchSpeedHint"));
        Add(normalize);
        Add(Hint("Soundboard.NormalizeHint"));
        Add(saveStatus);
        Controls.Add(layout);
        ShowPads(MinimumVisiblePads);
        Select(0);
        layout.ResumeLayout(false);
        ResumeLayout(true);

        stopAll.Click += (_, _) => { this.session.StopAll(); ShowState(); };
        pause.Click += (_, _) => _ = this.session.PauseOrResumeAsync(selected);
        addPads.Click += (_, _) => { ShowPads(views.Count + 4); ShowState(); };
        master.ValueChanged += (_, _) => this.session.Edit(engine => engine.SetMasterVolume((double)master.Value));
        chooseFile.Click += (_, _) => ChooseSound();
        saveRecording.Click += async (_, _) => await SaveRecordingAsync();
        removeFile.Click += (_, _) => Change(selected, With(pads[selected], path: null, keepPath: false));
        duplicate.Click += (_, _) => DuplicatePad();
        clearPad.Click += (_, _) => ClearPad();
        color.Click += (_, _) =>
        {
            if (this.dialogs.ChooseColor(ColorTranslator.FromHtml(pads[selected].Color)) is { } chosen)
                Change(selected, With(pads[selected], color: $"#{chosen.R:X2}{chosen.G:X2}{chosen.B:X2}"));
        };
        name.TextChanged += (_, _) => Edit();
        mode.SelectedIndexChanged += (_, _) => Edit();
        shortcut.SelectedIndexChanged += (_, _) => Edit();
        volume.ValueChanged += (_, _) => Edit();
        group.ValueChanged += (_, _) => Edit();
        normalize.CheckedChanged += (_, _) => Edit();
        speed.Increment = 5;
        pitch.ValueChanged += (_, _) => Edit();
        speed.ValueChanged += (_, _) => Edit();
        globalToggle.CheckedChanged += (_, _) =>
        {
            if (binding) return;
            globalKeys = globalToggle.Checked;
            SyncGlobalKeys();
            PreferencesChanged?.Invoke(CapturePreferences());
        };
        foreach (var field in new[] { trimStart, trimEnd, fadeIn, fadeOut }) field.ValueChanged += (_, _) => Edit();
        timer.Tick += (_, _) => ShowState();
        VisibleChanged += (_, _) =>
        {
            timer.Enabled = Visible && !stopped;
            if (!Visible || opened || stopped) return;
            opened = true;
            LoadAllSounds();
        };
        ShowState();
    }

    // Com o foco nesta tela, a tecla de cada pad o dispara (F1 a F12 nos pads 1 a 12, se não houver outra
    // escolha) e Esc para tudo. Não são atalhos globais. Pads "enquanto segura" ficam de fora: aqui não chega
    // a soltura da tecla. Letras e números não disparam enquanto o foco está em um campo de texto ou número.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        bool repeated = (msg.LParam.ToInt64() & 0x40000000) != 0; // A tecla já estava pressionada.
        if (!stopped && Enabled)
        {
            bool listOpen = mode.DroppedDown || shortcut.DroppedDown;
            if (keyData == Keys.Escape && !listOpen)
            {
                session.StopAll();
                ShowState();
                return true;
            }
            int key = Array.IndexOf(ShortcutKeys, keyData);
            bool typing = keyData is not (>= Keys.F1 and <= Keys.F12) &&
                (listOpen || Control.FromChildHandle(msg.HWnd) is TextBoxBase);
            if (key >= 0 && !typing)
            {
                int index = SoundboardPreferences.PadForKey(pads, SoundboardPadPreferences.Keys[key]);
                if (index >= 0)
                {
                    if (!repeated && clips[index] is not null && pads[index].Mode != SoundboardPlaybackMode.Hold) Press(index);
                    return true;
                }
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // O foco em "Parar tudo" já liga F1–F12 e Esc sem deixar um pad a um Enter de tocar.
    internal void FocusKeys() => stopAll.Select();

    internal void BeginLoad() => Enabled = false;

    internal void LoadPreferences(SoundboardPreferences preferences, bool canSave)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        Enabled = true;
        SetSaveStatus(StudioStrings.Get(canSave ? "Soundboard.SettingsLoaded"
            : "EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
        if (preferences.SameAs(CapturePreferences())) return;
        session.StopAll();
        var saved = preferences.Pads;
        globalKeys = preferences.GlobalKeys;
        binding = true;
        try { globalToggle.Checked = globalKeys; }
        finally { binding = false; }
        for (int index = 0; index < pads.Length; index++)
        {
            pads[index] = index < saved.Length ? saved[index] : EmptyPad;
            clips[index] = null;
            ApplyToEngine(index);
        }
        ShowPads(Math.Max(MinimumVisiblePads, (saved.Length + 3) / 4 * 4));
        Select(Math.Min(selected, views.Count - 1));
        SyncGlobalKeys();
        // Com atalhos globais ligados, os sons são lidos já aqui: os atalhos precisam funcionar sem abrir a tela.
        if (opened || globalKeys)
        {
            opened = true;
            LoadAllSounds();
        }
        ShowState();
    }

    // Pads vazios depois do último usado não são gravados.
    internal SoundboardPreferences CapturePreferences() =>
        new(pads[..(Array.FindLastIndex(pads, pad => !pad.SameAs(EmptyPad)) + 1)], globalKeys);

    internal void SetSaveStatus(string message) => saveStatus.Text = message;

    internal void SelectOutput(DeviceSnapshot? device, bool invalidate = false)
    {
        if (stopped) return;
        string? next = device?.State == EndpointState.Active ? device.Id : null;
        output.Text = next is null ? StudioStrings.Get("Soundboard.NoOutput") : StudioStrings.Format("Soundboard.Output", device!.Name);
        if (!invalidate && next == outputId) return;
        outputId = next;
        _ = session.SelectOutputAsync(next);
    }

    // Pode ser chamado pelos callbacks de energia e de catálogo. Não acessa WinForms aqui.
    internal Task InvalidateAsync() => session.SelectOutputAsync(null);

    internal async Task StopAsync()
    {
        stopped = true;
        timer.Stop();
        ReleaseGlobalKeys();
        await session.DisposeAsync();
        timer.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseGlobalKeys();
        base.Dispose(disposing);
    }

    private void ReleaseGlobalKeys()
    {
        hotkeys.Pressed -= PressGlobal;
        hotkeys.Dispose();
        registeredKeys.Clear();
    }

    // Ctrl+Alt+Shift não se confunde com o AltGr, que digita símbolos em teclados ABNT2 e espanhóis. No teclado
    // numérico o Shift transforma o número em tecla de navegação, então ali valem só Ctrl+Alt.
    private static (HotkeyModifiers Modifiers, Keys Key) Global(Keys key) =>
        (key is >= Keys.NumPad0 and <= Keys.NumPad9 ? GlobalModifiers & ~HotkeyModifiers.Shift : GlobalModifiers, key);

    private static string GlobalLabel((HotkeyModifiers Modifiers, Keys Key) combination) =>
        (combination.Modifiers.HasFlag(HotkeyModifiers.Shift) ? "Ctrl+Alt+Shift+" : "Ctrl+Alt+") +
        (combination.Key == Keys.Back ? "Backspace" : KeyLabel(combination.Key.ToString()));

    // Registra só "Parar tudo" e os pads com som, tecla e modo diferente de "enquanto segura" (o Windows não
    // avisa a soltura). O que já está registrado e não mudou fica como está; o que falhou é tentado de novo.
    private void SyncGlobalKeys()
    {
        if (stopped) return;
        var wanted = new SortedDictionary<int, (HotkeyModifiers Modifiers, Keys Key)>();
        if (globalKeys)
        {
            wanted[StopAllHotkey] = Global(Keys.Back);
            for (int index = 0; index < pads.Length; index++)
                if (pads[index].FilePath is not null && pads[index].Mode != SoundboardPlaybackMode.Hold &&
                    SoundboardPreferences.KeyOf(pads, index) is { } key)
                    wanted[index + 1] = Global(Enum.Parse<Keys>(key));
        }
        // Primeiro libera tudo o que mudou, para uma tecla poder passar de um pad a outro.
        foreach (var (id, combination) in registeredKeys.ToArray())
        {
            if (wanted.TryGetValue(id, out var next) && next == combination) continue;
            hotkeys.Unregister(id);
            registeredKeys.Remove(id);
        }
        var failed = new List<string>();
        foreach (var (id, combination) in wanted)
        {
            if (registeredKeys.ContainsKey(id)) continue;
            if (hotkeys.Register(id, combination.Modifiers, combination.Key)) registeredKeys[id] = combination;
            else failed.Add(id == StopAllHotkey ? GlobalLabel(combination)
                : $"{GlobalLabel(combination)} ({StudioStrings.Format("Soundboard.PadName", id)})");
        }
        globalStatus.Text = !globalKeys ? ""
            : failed.Count > 0 ? StudioStrings.Format("Soundboard.GlobalKeysTaken", string.Join(", ", failed))
            : StudioStrings.Format("Soundboard.GlobalKeysActive", registeredKeys.Count);
    }

    private void PressGlobal(int id)
    {
        if (stopped || !Enabled || !registeredKeys.ContainsKey(id)) return;
        if (id == StopAllHotkey)
        {
            session.StopAll();
            ShowState();
        }
        else if (clips[id - 1] is not null) Press(id - 1);
    }

    // Arrastar arquivos (F8-I7): aceita a operação só quando há ao menos um WAV ou MP3 entre os arquivos arrastados.
    internal static DragDropEffects DropEffect(IDataObject? data) =>
        data?.GetDataPresent(DataFormats.FileDrop) == true && data.GetData(DataFormats.FileDrop) is string[] files && files.Any(SoundboardFileReader.IsSupported)
            ? DragDropEffects.Copy : DragDropEffects.None;

    // O primeiro som substitui o som do pad de destino; os seguintes ocupam, em ordem, os próximos pads vazios,
    // sem substituir pads que já têm som. Outros arquivos são ignorados. Soltar arquivos nunca toca som.
    internal void DropFiles(int index, IReadOnlyList<string> paths)
    {
        if (stopped || (uint)index >= (uint)pads.Length) return;
        var sounds = paths.Where(SoundboardFileReader.IsSupported).ToList();
        if (sounds.Count == 0)
        {
            notice = StudioStrings.Get("Soundboard.DropNoWav");
            ShowState();
            return;
        }
        var plan = new List<(int Slot, string Path)>();
        int slot = index;
        foreach (string path in sounds)
        {
            if (plan.Count > 0) slot = NextEmptyPad(slot + 1);
            if (slot < 0) break;
            plan.Add((slot, path));
        }
        ShowPads(Math.Max(views.Count, plan[^1].Slot + 1));
        int rejected = plan.Count(item => !AssignFile(item.Slot, item.Path));
        Select(index);
        int left = sounds.Count - plan.Count;
        notice = rejected > 0 ? StudioStrings.Get("Soundboard.PathRejected")
            : left > 0 ? StudioStrings.Format("Soundboard.DropIgnored", left) : null;
        ShowState();
    }

    private int NextEmptyPad(int start)
    {
        for (int index = start; index < pads.Length; index++)
            if (pads[index].FilePath is null) return index;
        return -1;
    }

    private void ShowPads(int count)
    {
        count = Math.Clamp(count, MinimumVisiblePads, pads.Length);
        grid.SuspendLayout();
        while (views.Count > count)
        {
            var last = views[^1];
            views.RemoveAt(views.Count - 1);
            last.Dispose();
        }
        while (views.Count < count) views.Add(CreatePad(views.Count));
        grid.ResumeLayout(true);
        addPads.Enabled = count < pads.Length;
    }

    private PadView CreatePad(int index)
    {
        var view = new PadView(index);
        grid.Controls.Add(view);
        view.Edit.CheckedChanged += (_, _) => { if (view.Edit.Checked) Select(index); };
        var play = view.Play;
        play.Click += (_, _) => { if (pads[index].Mode != SoundboardPlaybackMode.Hold) Press(index); };
        play.MouseDown += (_, args) => { if (args.Button == MouseButtons.Left) Hold(true); };
        play.MouseUp += (_, args) => { if (args.Button == MouseButtons.Left) Hold(false); };
        play.KeyDown += (_, args) => { if (args.KeyCode == Keys.Space) Hold(true); };
        play.KeyUp += (_, args) => { if (args.KeyCode == Keys.Space) Hold(false); };
        play.LostFocus += (_, _) => Hold(false);
        // O botão de um pad sem som fica desabilitado e não recebe o arquivo: a célula inteira aceita a soltura.
        foreach (var target in new Control[] { view, play })
        {
            target.DragEnter += (_, args) => args.Effect = DropEffect(args.Data);
            target.DragOver += (_, args) => args.Effect = DropEffect(args.Data);
            target.DragDrop += (_, args) =>
            {
                if (DropEffect(args.Data) == DragDropEffects.None || args.Data?.GetData(DataFormats.FileDrop) is not string[] files) return;
                // Depois de devolver o controle ao Explorer, para não travar a origem do arraste.
                BeginInvoke(() => DropFiles(index, files));
            };
        }
        return view;

        void Hold(bool down)
        {
            if (stopped || pads[index].Mode != SoundboardPlaybackMode.Hold) return;
            if (down) Press(index);
            else _ = session.ReleaseAsync(index);
        }
    }

    private void Press(int index)
    {
        if (stopped) return;
        notice = null;
        _ = session.PressAsync(index);
    }

    private void Select(int index)
    {
        bool moved = selected != index;
        selected = index;
        // Um RadioButton por célula não forma grupo sozinho: a seleção é única aqui.
        foreach (var view in views) view.Edit.Checked = view.Index == index;
        var pad = pads[index];
        binding = true;
        try
        {
            editing.Text = StudioStrings.Format("Soundboard.EditPad", index + 1);
            name.Text = pad.Name;
            mode.SelectedIndex = (int)pad.Mode;
            shortcut.SelectedIndex = pad.Shortcut switch
            {
                null => 0,
                SoundboardPadPreferences.NoKey => 1,
                { } key => FixedKeyItems + SoundboardPadPreferences.Keys.ToList().IndexOf(key)
            };
            volume.Value = (decimal)pad.VolumeDb;
            group.Value = pad.ExclusiveGroup ?? 0;
            trimStart.Value = (pad.Cut?.TrimStartMs ?? 0) / 1000m;
            trimEnd.Value = (pad.Cut?.TrimEndMs ?? 0) / 1000m;
            fadeIn.Value = (pad.Cut?.FadeInMs ?? 0) / 1000m;
            fadeOut.Value = (pad.Cut?.FadeOutMs ?? 0) / 1000m;
            normalize.Checked = pad.Normalize;
            pitch.Value = pad.Pitch;
            speed.Value = pad.SpeedPercent ?? 100;
        }
        finally { binding = false; }
        removeFile.Enabled = duplicate.Enabled = pad.FilePath is not null;
        trimStart.Enabled = trimEnd.Enabled = fadeIn.Enabled = fadeOut.Enabled = normalize.Enabled = pad.FilePath is not null;
        pitch.Enabled = speed.Enabled = pad.FilePath is not null;
        ShowPause(session.Snapshot().Pads[index]);
        if (moved) ShowState(); // O aviso de tecla vale para o pad escolhido.
    }

    // Pads do modo "enquanto segura" não pausam: soltar o botão já interrompe o som.
    private void ShowPause(SoundboardPadState state)
    {
        pause.Text = StudioStrings.Get(state == SoundboardPadState.Paused ? "Soundboard.Resume" : "Soundboard.Pause");
        pause.Enabled = !stopped && pads[selected].Mode != SoundboardPlaybackMode.Hold &&
            state is SoundboardPadState.Playing or SoundboardPadState.Paused;
    }

    private void Edit()
    {
        if (binding) return;
        string text = new string(name.Text.Where(character => !char.IsControl(character)).ToArray()).Trim();
        var current = pads[selected];
        var cut = new SoundboardPadCut(Milliseconds(trimStart), Milliseconds(trimEnd), Milliseconds(fadeIn), Milliseconds(fadeOut));
        string? chosenKey = shortcut.SelectedIndex switch
        {
            0 => null,
            1 => SoundboardPadPreferences.NoKey,
            int item => SoundboardPadPreferences.Keys[item - FixedKeyItems]
        };
        var next = new SoundboardPadPreferences(text, current.Color, (SoundboardPlaybackMode)mode.SelectedIndex,
            (double)volume.Value, group.Value == 0 ? null : (int)group.Value, current.FilePath, cut, chosenKey,
            normalize.Checked, (int)pitch.Value, (int)speed.Value);
        // Não reescreve os campos: o texto que o usuário está digitando fica como está.
        if (next.SameAs(current)) return;
        Change(selected, next, rebind: false);
        // Outro corte, normalização, tom ou velocidade exige ler o som de novo: só o som já editado fica na memória.
        if (ChangesSound(current, next)) _ = LoadSoundAsync(selected);

        static int Milliseconds(NumericUpDown field) => (int)Math.Round(field.Value * 1000);
    }

    private void ChooseSound()
    {
        if (dialogs.ChooseFile() is not { } path || stopped) return;
        notice = AssignFile(selected, path) ? null : StudioStrings.Get("Soundboard.PathRejected");
        Select(selected);
        ShowState();
    }

    // Duplica o pad em edição (F8-I17) no próximo pad sem nenhum ajuste, voltando ao começo se preciso: um pad
    // sem som mas com nome ou cor escolhidos também não é tocado. A tecla não é copiada, porque duas iguais só
    // disparariam o pad de menor número. A cópia lê o arquivo de novo e nada toca.
    private void DuplicatePad()
    {
        var source = pads[selected];
        if (stopped || source.FilePath is null) return;
        int target = Enumerable.Range(1, pads.Length - 1).Select(step => (selected + step) % pads.Length)
            .FirstOrDefault(index => pads[index].SameAs(EmptyPad), -1);
        if (target < 0)
        {
            notice = StudioStrings.Get("Soundboard.NoEmptyPad");
            ShowState();
            return;
        }
        ShowPads(Math.Max(views.Count, target + 1));
        notice = StudioStrings.Format("Soundboard.Duplicated", target + 1);
        Change(target, new SoundboardPadPreferences(source.Name, source.Color, source.Mode, source.VolumeDb,
            source.ExclusiveGroup, source.FilePath, source.Cut, shortcut: null, source.Normalize, source.Pitch,
            source.SpeedPercent), rebind: false);
        _ = LoadSoundAsync(target);
        Select(target);
        ShowState();
    }

    // Limpa o pad em edição (F8-I19): som, nome, cor, tecla e ajustes voltam ao padrão. Só depois de confirmado;
    // sem confirmação disponível, nada muda. O arquivo de som não é apagado.
    private void ClearPad()
    {
        int index = selected;
        var pad = pads[index];
        if (stopped || pad.SameAs(EmptyPad) || dialogs.ConfirmClear?.Invoke(index + 1) != true) return;
        // A pergunta deixa a tela processar mensagens: se o pad mudou nesse meio tempo, a resposta não vale.
        if (stopped || !ReferenceEquals(pad, pads[index])) return;
        notice = StudioStrings.Format("Soundboard.Cleared", index + 1);
        Change(index, EmptyPad);
    }

    // Salva a última gravação do teste de microfone no arquivo escolhido e a põe no pad que estava em edição.
    // Só por clique; nada toca. O arquivo é um WAV comum, sem a cadeia de voz, o EQ ou os efeitos.
    private async Task SaveRecordingAsync()
    {
        if (stopped || saving || recording is null || !recording.Available()) return;
        int index = selected;
        if (dialogs.ChooseSaveFile?.Invoke() is not { } path || stopped) return;
        saving = true;
        notice = null;
        ShowState();
        try
        {
            // O caminho é conferido antes de gravar: nada é escrito onde o pad não poderia ler.
            if (!string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
                notice = StudioStrings.Get("Soundboard.SaveNeedsWav");
            else if (!Accepts(path))
                notice = StudioStrings.Get("Soundboard.PathRejected");
            else if (await recording.Export() is not { } wav)
                notice = StudioStrings.Get("Soundboard.NoRecording");
            else
            {
                try { await Task.Run(() => SoundboardWavWriter.Save(path, wav)); }
                finally { Array.Clear(wav); } // A cópia em memória não fica para trás.
                if (stopped || IsDisposed) return;
                AssignFile(index, path);
                // Outros pads que usam o mesmo arquivo passam a ler o novo conteúdo.
                for (int other = 0; other < pads.Length; other++)
                    if (other != index && string.Equals(pads[other].FilePath, path, StringComparison.OrdinalIgnoreCase))
                        _ = LoadSoundAsync(other);
                Select(selected);
            }
        }
        catch (Exception) { notice = StudioStrings.Get("Soundboard.SaveFailed"); }
        finally
        {
            saving = false;
            ShowState();
        }

        bool Accepts(string file)
        {
            try { _ = With(pads[index], path: file, keepPath: false); return true; }
            catch (InvalidDataException) { return false; }
        }
    }

    private bool AssignFile(int index, string path)
    {
        var current = pads[index];
        string title = Path.GetFileNameWithoutExtension(path).Trim();
        if (title.Length > SoundboardPadPreferences.MaximumNameLength)
            title = title[..SoundboardPadPreferences.MaximumNameLength].Trim();
        SoundboardPadPreferences next;
        try { next = With(current, name: current.Name.Length == 0 ? title : null, path: path, keepPath: false); }
        catch (InvalidDataException) { return false; }
        // Escolher o mesmo arquivo lê o som de novo (arquivo alterado ou disco reconectado).
        clips[index] = null;
        Change(index, next, rebind: false);
        _ = LoadSoundAsync(index);
        return true;
    }

    private void Change(int index, SoundboardPadPreferences next, bool rebind = true)
    {
        if (ChangesSound(pads[index], next))
        {
            clips[index] = null;
            loads[index]++;
            padStates[index] = null;
        }
        bool changed = !next.SameAs(pads[index]);
        pads[index] = next;
        ApplyToEngine(index);
        SyncGlobalKeys();
        if (rebind) Select(index);
        ShowState();
        if (changed) PreferencesChanged?.Invoke(CapturePreferences());
    }

    // Ajustes que mudam o PCM do pad, e não só o jeito de tocá-lo.
    private static bool ChangesSound(SoundboardPadPreferences before, SoundboardPadPreferences after) =>
        after.FilePath != before.FilePath || !Equals(after.Cut, before.Cut) || after.Normalize != before.Normalize ||
        after.Pitch != before.Pitch || after.SpeedPercent != before.SpeedPercent;

    private void ApplyToEngine(int index)
    {
        var pad = clips[index] is { } clip ? pads[index].ToPad(clip) : null;
        session.Edit(engine => engine.SetPad(index, pad));
    }

    private void LoadAllSounds()
    {
        for (int index = 0; index < pads.Length; index++) _ = LoadSoundAsync(index);
    }

    private async Task LoadSoundAsync(int index)
    {
        int load = ++loads[index];
        var pad = pads[index];
        padStates[index] = pad.FilePath is null ? null : "Soundboard.StateLoading";
        if (pad.FilePath is null) return;
        SoundboardClip? clip = null;
        string? failure;
        await reading.WaitAsync();
        try
        {
            if (stopped || load != loads[index]) return;
            var result = await Task.Run(() =>
            {
                var prepared = SoundboardBankLoad.Prepare(new SoundboardPreferences([pad]), session.Engine);
                return (prepared.Statuses[0], prepared.GetPreparedPad(0)?.Clip);
            });
            clip = result.Clip;
            failure = result.Item1 switch
            {
                SoundboardPadLoadStatus.Loaded => null,
                SoundboardPadLoadStatus.Missing => "Soundboard.StateMissing",
                SoundboardPadLoadStatus.Unreadable => "Soundboard.StateUnreadable",
                SoundboardPadLoadStatus.Invalid => "Soundboard.StateInvalid",
                SoundboardPadLoadStatus.TrimTooLong => "Soundboard.StateTrimTooLong",
                SoundboardPadLoadStatus.TooLong => "Soundboard.StateTooLong",
                _ => "Soundboard.StateUnsupported"
            };
        }
        catch (Exception) { failure = "Soundboard.StateUnreadable"; }
        finally { reading.Release(); }
        if (stopped || IsDisposed || load != loads[index]) return;
        if (clip is not null && clips.Sum(item => item is null ? 0L : (long)item.Frames * item.Channels) +
            (long)clip.Frames * clip.Channels > MaximumBankSamples)
        {
            clip = null;
            failure = "Soundboard.StateTooLarge";
        }
        clips[index] = clip;
        padStates[index] = failure;
        ApplyToEngine(index);
        ShowState();
    }

    private void ShowState()
    {
        if (IsDisposed) return;
        var snapshot = session.Snapshot();
        foreach (var view in views)
        {
            int index = view.Index;
            var pad = pads[index];
            bool ready = clips[index] is not null;
            string state = StudioStrings.Get(padStates[index] ?? (!ready ? pad.FilePath is null ? "Soundboard.StateEmpty" : "Soundboard.StateLoading"
                : snapshot.Pads[index] switch
                {
                    SoundboardPadState.Playing => "Soundboard.StatePlaying",
                    SoundboardPadState.Paused => "Soundboard.StatePaused",
                    _ => "Soundboard.StateReady"
                }));
            string title = pad.Name.Length > 0 ? pad.Name : StudioStrings.Format("Soundboard.PadName", index + 1);
            if (SoundboardPreferences.KeyOf(pads, index) is { } key) state += Environment.NewLine + KeyLabel(key);
            view.Show(title, state, ColorTranslator.FromHtml(pad.Color), ready && !stopped);
        }
        stopAll.Enabled = !stopped;
        clearPad.Enabled = !stopped && !pads[selected].SameAs(EmptyPad);
        saveRecording.Enabled = !stopped && !saving && recording?.Available() == true;
        ShowPause(snapshot.Pads[selected]);
        // A tecla do pad escolhido está com outro pad: diz qual, sem mudar nada sozinho.
        keyStatus.Text = SoundboardPreferences.WantedKey(pads, selected) is { } wanted &&
            SoundboardPreferences.PadForKey(pads, wanted) is var owner && owner != selected
                ? StudioStrings.Format("Soundboard.KeyTaken", KeyLabel(wanted), owner + 1) : "";
        status.Text = snapshot.Error ?? notice ?? "";
    }

    private static SoundboardPadPreferences With(SoundboardPadPreferences pad, string? name = null, string? color = null,
        string? path = null, bool keepPath = true) =>
        new(name ?? pad.Name, color ?? pad.Color, pad.Mode, pad.VolumeDb, pad.ExclusiveGroup, keepPath ? pad.FilePath : path,
            // O corte pertence ao arquivo: trocar ou remover o som volta ao som inteiro.
            keepPath || string.Equals(path, pad.FilePath, StringComparison.Ordinal) ? pad.Cut : null, pad.Shortcut,
            pad.Normalize, pad.Pitch, pad.SpeedPercent);

    // Os nomes das teclas não mudam com o idioma: "D5" aparece como 5 e "NumPad5" como Num 5.
    private static string KeyLabel(string key) =>
        key.StartsWith("NumPad", StringComparison.Ordinal) ? $"Num {key[6..]}"
            : key.Length == 2 && key[0] == 'D' ? key[1..] : key;

    private string? ChooseSoundFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = StudioStrings.Get("Soundboard.ChooseFile"), Filter = StudioStrings.Get("Soundboard.FileFilter"),
            CheckFileExists = true, Multiselect = false, RestoreDirectory = true
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    // O próprio Windows pede confirmação antes de substituir um arquivo existente.
    private string? ChooseRecordingFile()
    {
        using var dialog = new SaveFileDialog
        {
            Title = StudioStrings.Get("Soundboard.SaveRecording"), Filter = StudioStrings.Get("Soundboard.SaveFilter"),
            DefaultExt = "wav", AddExtension = true, OverwritePrompt = true, RestoreDirectory = true
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    // "Não" é o botão padrão: um Enter distraído não apaga os ajustes.
    private bool ConfirmClear(int pad) =>
        MessageBox.Show(FindForm(), StudioStrings.Format("Soundboard.ClearConfirm", pad), StudioStrings.Get("Soundboard.ClearPad"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private Color? ChooseColor(Color current)
    {
        using var dialog = new ColorDialog { Color = current, FullOpen = true };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Color : null;
    }

    private static new Label Text(string id) => new() { Name = id, AutoSize = true, MaximumSize = new Size(430, 0) };
    private static Label Hint(string key) => new() { AutoSize = true, MaximumSize = new Size(430, 0), Text = StudioStrings.Get(key),
        Margin = new Padding(3, 3, 3, 8) };
    private static Label Caption(string key) => new() { AutoSize = true, Text = StudioStrings.Get(key), Margin = new Padding(3, 7, 3, 3) };
    private static Button Command(string id, string key) => new() { Name = id, AutoSize = true, Text = StudioStrings.Get(key) };
    private static NumericUpDown Number(string id, string key, int minimum, int maximum, int value, int decimals = 0) => new()
    {
        Name = id, AccessibleName = StudioStrings.Get(key), Minimum = minimum, Maximum = maximum, Value = value,
        DecimalPlaces = decimals, Width = 70
    };
    // Três casas decimais: todo valor salvo em milissegundos aparece exato.
    private static NumericUpDown Seconds(string id, string key, int maximumMs) => new()
    {
        Name = id, AccessibleName = StudioStrings.Get(key), Maximum = maximumMs / 1000, DecimalPlaces = 3, Increment = .1m,
        Width = 80
    };
    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        row.Controls.AddRange(controls);
        return row;
    }

    private sealed class PadView : Panel
    {
        public int Index { get; }
        public Button Play { get; }
        public RadioButton Edit { get; }
        private (string, string, Color, bool)? shown;

        public PadView(int index)
        {
            Index = index;
            Size = new Size(102, 104);
            Margin = new Padding(3);
            Play = new Button { Name = $"Pad{index + 1}", Bounds = new Rectangle(0, 0, 102, 76), FlatStyle = FlatStyle.Flat,
                AutoEllipsis = true, UseMnemonic = false };
            Edit = new RadioButton { Name = $"Edit{index + 1}", Bounds = new Rectangle(2, 78, 98, 24), AutoCheck = true,
                Text = StudioStrings.Get("Soundboard.Edit"), AccessibleName = StudioStrings.Format("Soundboard.EditPad", index + 1) };
            Controls.AddRange([Play, Edit]);
            AllowDrop = Play.AllowDrop = true;
        }

        public void Show(string title, string state, Color color, bool enabled)
        {
            if (shown == (title, state, color, enabled)) return;
            shown = (title, state, color, enabled);
            Play.Text = title + Environment.NewLine + state;
            Play.AccessibleName = title + ", " + state;
            Play.Enabled = enabled;
            // Sem som, o pad fica neutro; a cor escolhida aparece quando ele pode tocar.
            Play.BackColor = enabled ? color : SystemColors.Control;
            Play.ForeColor = !enabled ? SystemColors.ControlText
                : color.R * 299 + color.G * 587 + color.B * 114 > 140_000 ? Color.Black : Color.White;
        }
    }
}
