using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Recording;

namespace WaveStudio.Desktop;

// Escolha do arquivo, injetável nos testes. Nulo = o usuário desistiu.
internal sealed record RecordingDialogs(Func<IWin32Window, string, string?> ChooseFile);

// Tela de gravação do microfone em arquivo (F11-I1). A captura só começa depois do clique em Gravar e da
// escolha do arquivo. Grava o microfone selecionado em Dispositivos, sem efeitos ou, se marcado, com a cadeia
// de voz do teste de microfone como está no clique (F11-I2). O caminho e a opção não são guardados nas
// preferências.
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
    private string? inputId;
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
        Controls.Add(content);
        content.ResumeLayout(false);
        ResumeLayout(true);

        applyVoice.CheckedChanged += (_, _) => { notice = null; ShowState(); }; // O aviso anterior deixa de valer.
        start.Click += async (_, _) => await StartAsync();
        pause.Click += async (_, _) => await RunAsync(this.session.Latest.State == RecordingState.Paused
            ? this.session.ResumeAsync : this.session.PauseAsync);
        stop.Click += async (_, _) => await RunAsync(this.session.StopAsync);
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
        bool idle = !stopped && pending == 0 && !choosing;
        start.Enabled = idle && inputId is not null && value.CanStart;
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
        await session.DisposeAsync();
        timer.Dispose();
    }

    private static Label Line(string name) => new() { Name = name, AutoSize = true,
        MaximumSize = new Size(TextWidth, 0), Margin = new Padding(3, 3, 3, 8) };

    private static Button Command(string name, string key) => new() { Name = name, AutoSize = true, Text = StudioStrings.Get(key) };
}
