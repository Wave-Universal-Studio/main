using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Recording;

namespace WaveStudio.Desktop;

// Escolha dos arquivos, injetável nos testes. Nulo = o usuário desistiu.
internal sealed record RecordingDialogs(Func<IWin32Window, string, string?> ChooseFile,
    Func<IWin32Window, string?>? ChooseExisting = null);

// Tela de gravação do microfone em arquivo (F11-I1). A captura só começa depois do clique em Gravar e da
// escolha do arquivo. Grava o microfone selecionado em Dispositivos, sem efeitos ou, se marcado, com a cadeia
// de voz do teste de microfone como está no clique (F11-I2). O caminho e a opção não são guardados nas
// preferências.
// A lista (F11-I3) traz o que foi gravado desde a abertura e os WAV adicionados à mão; ela também não é
// guardada. Ouvir só por clique, na saída escolhida em Dispositivos.
internal sealed class RecordingPanel : UserControl
{
    private const int TextWidth = 430;
    private readonly MicrophoneRecordingSession session;
    private readonly RecordingDialogs dialogs;
    private readonly Func<MicrophoneVoiceChainSettings> voiceChain;
    private readonly CheckBox applyVoice = new() { Name = "RecordingApplyVoice", AutoSize = true,
        Text = StudioStrings.Get("Recording.ApplyVoice") };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private readonly Label device = Line("RecordingDevice");
    private readonly Label time = Line("RecordingTime");
    private readonly Label status = Line("RecordingStatus");
    private readonly Button start = Command("RecordingStart", "Recording.Start");
    private readonly Button pause = Command("RecordingPause", "Recording.Pause");
    private readonly Button stop = Command("RecordingStop", "Recording.Stop");
    private readonly MicrophoneInputMeter inputMeter = new(textWidth: TextWidth - 40) { MaximumSize = new Size(TextWidth, 0) };
    private readonly ListBox list = new() { Name = "RecordingList", Width = TextWidth, Height = 110,
        HorizontalScrollbar = true, IntegralHeight = false, AccessibleName = StudioStrings.Get("Recording.ListTitle") };
    private readonly Button play = Command("RecordingPlay", "Recording.Play");
    private readonly Button stopPlay = Command("RecordingStopPlay", "Recording.StopPlay");
    private readonly Button add = Command("RecordingAddFile", "Recording.AddFile");
    private readonly Label selected = Line("RecordingSelected");
    private readonly Label output = Line("RecordingOutput");
    private readonly Label playStatus = Line("RecordingPlayStatus");
    private string? inputId;
    private string? outputId;
    private string? savedSeen;
    private string? playNotice;
    private int outputInvalidated;
    private MixFormatSnapshot? inputFormat;
    private int invalidated;
    private int pending;
    private bool choosing;
    private bool stopped;
    private bool active;
    private string? notice;

    internal MicrophoneInputMeter InputMeter => inputMeter;
    internal RecordingSnapshot Snapshot => session.Latest;
    // Avisa a janela principal quando a gravação começa ou termina, para o indicador visível em qualquer aba.
    internal event Action<bool>? ActiveChanged;

    internal RecordingPanel(MicrophoneRecordingSession? session = null, RecordingDialogs? dialogs = null,
        Func<MicrophoneVoiceChainSettings>? voiceChain = null)
    {
        this.voiceChain = voiceChain ?? (static () => MicrophoneVoiceChainSettings.Off);
        this.session = session ?? new MicrophoneRecordingSession();
        this.dialogs = dialogs ?? new RecordingDialogs(AskFile);
        Dock = DockStyle.Fill;
        AutoScroll = true;
        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), ColumnCount = 1 };
        SuspendLayout();
        content.SuspendLayout();
        void Add(Control control) => content.Controls.Add(control, 0, content.RowCount++);
        selected.UseMnemonic = playStatus.UseMnemonic = false; // Um & no nome do arquivo aparece como texto.
        var hint = Line("RecordingHint");
        hint.Text = StudioStrings.Get("Recording.Hint");
        Add(hint);
        Add(device);
        Add(inputMeter);
        Add(applyVoice);
        var voiceHint = Line("RecordingVoiceHint");
        voiceHint.Text = StudioStrings.Get("Recording.VoiceHint");
        Add(voiceHint);
        var buttons = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(TextWidth, 0) };
        buttons.Controls.AddRange([start, pause, stop]);
        Add(buttons);
        Add(time);
        Add(status);
        var listTitle = Line("RecordingListTitle");
        listTitle.Text = StudioStrings.Get("Recording.ListTitle");
        Add(listTitle);
        var listHint = Line("RecordingListHint");
        listHint.Text = StudioStrings.Get("Recording.ListHint");
        Add(listHint);
        Add(list);
        Add(selected);
        Add(output);
        var playback = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(TextWidth, 0) };
        playback.Controls.AddRange([play, stopPlay, add]);
        Add(playback);
        Add(playStatus);
        Controls.Add(content);
        content.ResumeLayout(false);
        ResumeLayout(true);

        applyVoice.CheckedChanged += (_, _) => { notice = null; ShowState(); }; // O aviso anterior deixa de valer.
        start.Click += async (_, _) => await StartAsync();
        pause.Click += async (_, _) => await RunAsync(this.session.Latest.State == RecordingState.Paused
            ? this.session.ResumeAsync : this.session.PauseAsync);
        stop.Click += async (_, _) => await RunAsync(this.session.StopAsync);
        list.SelectedIndexChanged += (_, _) => { playNotice = null; ShowState(); };
        play.Click += async (_, _) =>
        {
            if (list.SelectedItem is not RecordingItem item) return;
            playNotice = null;
            await RunAsync(() => this.session.PlayAsync(item.Path));
        };
        stopPlay.Click += async (_, _) => await RunAsync(this.session.StopPlaybackAsync);
        add.Click += (_, _) => AddExisting();
        output.Text = StudioStrings.Get("Soundboard.NoOutput");
        timer.Tick += (_, _) => { ShowState(); inputMeter.RefreshInvalidation(); };
        device.Text = StudioStrings.Get("Recording.NoMicrophone");
        ShowState();
        timer.Start();
    }

    internal void SelectDevice(DeviceSnapshot? input, bool invalidate = false)
    {
        if (stopped) return;
        string? next = input?.State == EndpointState.Active ? input.Id : null;
        device.Text = next is null ? StudioStrings.Get("Recording.NoMicrophone")
            : StudioStrings.Format("Recording.Microphone", input!.Name);
        bool reselect = Interlocked.Exchange(ref invalidated, 0) != 0;
        if (!invalidate && !reselect && next == inputId && inputFormat == input?.MixFormat) return;
        inputId = next;
        inputFormat = input?.MixFormat;
        notice = null;
        inputMeter.InvalidateSelection();
        inputMeter.RefreshInvalidation();
        _ = RunAsync(() => session.SelectAsync(next));
    }

    internal void SelectOutput(DeviceSnapshot? device, bool invalidate = false)
    {
        if (stopped) return;
        string? next = device?.State == EndpointState.Active ? device.Id : null;
        output.Text = next is null ? StudioStrings.Get("Soundboard.NoOutput")
            : StudioStrings.Format("Soundboard.Output", device!.Name);
        bool reselect = Interlocked.Exchange(ref outputInvalidated, 0) != 0;
        if (!invalidate && !reselect && next == outputId) return;
        outputId = next;
        playNotice = null;
        _ = RunAsync(() => session.SelectOutputAsync(next));
    }

    // Só a reprodução, sem encerrar uma gravação. Também chamado fora da thread da interface.
    internal Task InvalidatePlaybackAsync()
    {
        Interlocked.Exchange(ref outputInvalidated, 1);
        return session.SelectOutputAsync(null);
    }

    // Pode ser chamado pelos callbacks de energia e de catálogo. Não acessa WinForms aqui.
    internal Task InvalidateAsync()
    {
        Interlocked.Exchange(ref invalidated, 1);
        inputMeter.InvalidateSelection();
        return session.SelectAsync(null);
    }

    internal void BindInputMeter(AudioWatchSelection target) => inputMeter.BindSelection(target, inputId);
    internal void EnableInputMeter(bool enabled) => inputMeter.SetMeteringEnabled(enabled);
    internal void ShowInputPeak(AudioWatchSnapshot? snapshot, long now) => inputMeter.ShowSnapshot(snapshot, now);

    private async Task StartAsync()
    {
        if (stopped || choosing || inputId is null) return;
        string chosenInput = inputId;
        MicrophoneVoiceChainSettings? effects = null;
        if (applyVoice.Checked)
        {
            effects = voiceChain().WithoutNoiseSuppression();
            if (!effects.IsActive)
            {
                // Não pede arquivo nem abre o microfone para depois gravar sem o que foi pedido.
                notice = StudioStrings.Get("Recording.VoiceInactive");
                ShowState();
                return;
            }
        }
        string? path;
        choosing = true;
        ShowState();
        try
        {
            path = dialogs.ChooseFile(this,
                "WaveStudio-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".wav");
        }
        finally { choosing = false; }
        notice = null;
        if (path is not null && !path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            notice = StudioStrings.Get("Soundboard.SaveNeedsWav");
            path = null;
        }
        // O diálogo processa mensagens: o programa pode ter começado a fechar ou o microfone pode ter mudado.
        if (path is not null && !stopped)
        {
            if (inputId != chosenInput || Volatile.Read(ref invalidated) != 0)
                notice = StudioStrings.Get("Recording.SelectionChanged");
            else await RunAsync(() => session.StartAsync(path, effects));
        }
        ShowState();
    }

    // Coloca um WAV que já existia na lista; nada toca até o clique em Ouvir.
    private void AddExisting()
    {
        if (stopped || choosing) return;
        string? path;
        choosing = true;
        ShowState();
        try { path = (dialogs.ChooseExisting ?? AskExisting)(this); }
        finally { choosing = false; }
        if (stopped) return;
        playNotice = null;
        if (path is not null)
        {
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) Remember(path);
            else playNotice = StudioStrings.Get("Recording.PlayUnsupported");
        }
        ShowState();
    }

    // A mais recente vai para o topo e fica escolhida, sem repetir o mesmo arquivo.
    private void Remember(string path)
    {
        var item = new RecordingItem(path);
        list.BeginUpdate();
        for (int index = list.Items.Count - 1; index >= 0; index--)
            if (list.Items[index] is RecordingItem existing &&
                string.Equals(existing.Path, path, StringComparison.OrdinalIgnoreCase))
                list.Items.RemoveAt(index);
        list.Items.Insert(0, item);
        list.SelectedIndex = 0;
        list.EndUpdate();
    }

    private static string? AskExisting(IWin32Window owner)
    {
        using var dialog = new OpenFileDialog
        {
            Title = StudioStrings.Get("Recording.OpenTitle"),
            Filter = StudioStrings.Get("Soundboard.SaveFilter"),
            CheckFileExists = true
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    private static string? AskFile(IWin32Window owner, string suggested)
    {
        using var dialog = new SaveFileDialog
        {
            Title = StudioStrings.Get("Recording.SaveTitle"),
            Filter = StudioStrings.Get("Soundboard.SaveFilter"),
            FileName = suggested, DefaultExt = "wav", AddExtension = true, OverwritePrompt = true
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (stopped) return;
        pending++;
        ShowState();
        bool failed = false;
        try { await action(); }
        catch (Exception) { failed = true; }
        finally
        {
            pending--;
            if (!stopped)
            {
                ShowState();
                if (failed) status.Text = StudioStrings.Get("Recording.CommandFailed");
            }
        }
    }

    private void ShowState()
    {
        if (IsDisposed) return;
        var value = session.Latest;
        var playback = session.Playback;
        if (value.SavedPath != savedSeen)
        {
            savedSeen = value.SavedPath;
            if (savedSeen is not null) Remember(savedSeen);
        }
        bool idle = !stopped && pending == 0 && !choosing;
        play.Enabled = idle && list.SelectedItem is not null && outputId is not null && playback.CanPlay &&
            !value.Active;
        stopPlay.Enabled = idle && playback.State == RecordingPlaybackState.Playing;
        add.Enabled = idle;
        selected.Text = (list.SelectedItem as RecordingItem)?.Path ?? "";
        playStatus.Text = playNotice ?? (playback.Busy
            ? playback.Message + " " + StudioStrings.Format("Recording.PlayPosition",
                playback.Position.ToString(@"hh\:mm\:ss"), playback.Duration.ToString(@"hh\:mm\:ss"))
            : playback.Message);
        playStatus.AccessibleDescription = playStatus.Text;
        start.Enabled = idle && inputId is not null && value.CanStart && !playback.Busy;
        applyVoice.Enabled = start.Enabled; // Só há o que escolher quando dá para começar a gravar.
        pause.Enabled = idle && value.State is RecordingState.Recording or RecordingState.Paused;
        stop.Enabled = idle && value.State is RecordingState.Recording or RecordingState.Paused;
        pause.Text = StudioStrings.Get(value.State == RecordingState.Paused ? "Recording.Resume" : "Recording.Pause");
        time.Text = StudioStrings.Format("Recording.Time", value.Duration.ToString(@"hh\:mm\:ss"));
        status.Text = notice ?? value.Message;
        status.AccessibleDescription = status.Text;
        status.ForeColor = value.Active ? Color.Firebrick : SystemColors.ControlText;
        SetActive(value.Active);
    }

    private void SetActive(bool value)
    {
        if (active == value) return;
        active = value;
        ActiveChanged?.Invoke(value);
    }

    // Encerra a gravação em andamento, salvando o arquivo.
    internal async Task StopAsync()
    {
        stopped = true;
        timer.Stop();
        inputMeter.Stop();
        start.Enabled = pause.Enabled = stop.Enabled = applyVoice.Enabled = false;
        play.Enabled = stopPlay.Enabled = add.Enabled = false;
        await session.DisposeAsync();
        timer.Dispose();
    }

    private static Label Line(string name) => new() { Name = name, AutoSize = true,
        MaximumSize = new Size(TextWidth, 0), Margin = new Padding(3, 3, 3, 8) };

    private static Button Command(string name, string key) => new() { Name = name, AutoSize = true, Text = StudioStrings.Get(key) };

    private sealed record RecordingItem(string Path)
    {
        public override string ToString() => System.IO.Path.GetFileName(Path);
    }
}
