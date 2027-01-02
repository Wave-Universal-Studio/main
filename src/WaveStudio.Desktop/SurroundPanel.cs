using WaveStudio.Audio;
using WaveStudio.Audio.Dsp;
using WaveStudio.Audio.Soundboard;

namespace WaveStudio.Desktop;

// Tela do surround virtual (F10-I11): posição, distância, volume e mute de cada canal de um 5.1 ou 7.1,
// rotação do ouvinte e um som de teste por canal, renderizado pelo Speaker Shifter em estéreo. Só há som
// por clique em "Testar", na saída escolhida em Dispositivos; a saída segue as mesmas regras do soundboard
// (controle de exclusão, silêncio na troca de dispositivo e fail-closed). Os ajustes não são salvos e não
// mudam o áudio de outros aplicativos.
internal sealed class SurroundPanel : UserControl
{
    private const int TestPad = 0;
    private const int RowWidth = 430;

    private readonly SoundboardSession session;
    private readonly List<ChannelRow> rows = [];
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private readonly Label output = new() { Name = "SurroundOutput", AutoSize = true, MaximumSize = new Size(RowWidth, 0) };
    private readonly Label status = new() { Name = "SurroundStatus", AutoSize = true, MaximumSize = new Size(RowWidth, 0) };
    private readonly ComboBox layout = new() { Name = "SurroundLayout", Width = 90, DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = StudioStrings.Get("Surround.Layout") };
    private readonly NumericUpDown rotation = Number("SurroundRotation", StudioStrings.Get("Surround.Rotation"), -180, 180, 0);
    private readonly Button stop = Command("SurroundStop", "Surround.Stop");
    private readonly Button reset = Command("SurroundReset", "Surround.Reset");
    private readonly TableLayoutPanel channels = new() { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1 };
    private bool stopped;
    private string? outputId;
    private string? notice;
    private int? tested;

    public SurroundPanel(SoundboardSession? session = null)
    {
        this.session = session ?? new SoundboardSession();
        Dock = DockStyle.Fill;
        AutoScroll = true;
        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12), ColumnCount = 1 };
        SuspendLayout();
        content.SuspendLayout();
        void Add(Control control) => content.Controls.Add(control, 0, content.RowCount++);
        layout.Items.AddRange(["5.1", "7.1"]);
        Add(Hint("Surround.Hint"));
        Add(output);
        Add(Row(Pair("Surround.Layout", layout), Pair("Surround.Rotation", rotation)));
        Add(Row(stop, reset));
        Add(status);
        Add(channels);
        Controls.Add(content);
        layout.SelectedIndex = 0;
        ShowChannels();
        content.ResumeLayout(false);
        ResumeLayout(true);

        layout.SelectedIndexChanged += (_, _) => { StopSound(); ShowChannels(); ShowState(); };
        stop.Click += (_, _) => StopSound();
        reset.Click += (_, _) =>
        {
            StopSound();
            rotation.Value = 0;
            ShowChannels();
            ShowState();
        };
        timer.Tick += (_, _) => ShowState();
        VisibleChanged += (_, _) => timer.Enabled = Visible && !stopped;
        SelectOutput(null, invalidate: true);
    }

    private SurroundLayout Layout51Or71 => layout.SelectedIndex == 1 ? SurroundLayout.Surround71 : SurroundLayout.Surround51;

    // Como as demais telas, fica bloqueada enquanto as preferências locais são lidas ou substituídas.
    internal void BeginLoad() => Enabled = false;

    internal void EndLoad() => Enabled = true;

    internal void SelectOutput(DeviceSnapshot? device, bool invalidate = false)
    {
        if (stopped) return;
        string? next = device?.State == EndpointState.Active ? device.Id : null;
        output.Text = next is null ? StudioStrings.Get("Soundboard.NoOutput") : StudioStrings.Format("Soundboard.Output", device!.Name);
        if (!invalidate && next == outputId) return;
        outputId = next;
        notice = null;
        _ = session.SelectOutputAsync(next);
        ShowState();
    }

    // Pode ser chamado pelos callbacks de energia e de catálogo. Não acessa WinForms aqui.
    internal Task InvalidateAsync() => session.SelectOutputAsync(null);

    internal async Task StopAsync()
    {
        stopped = true;
        timer.Stop();
        await session.DisposeAsync();
        timer.Dispose();
    }

    private void StopSound()
    {
        notice = null;
        tested = null;
        session.StopAll();
        ShowState();
    }

    private void Test(int channel)
    {
        if (stopped || outputId is null) return;
        var placements = rows.Select(row => new SpeakerPlacement((double)row.Angle.Value, (double)row.Distance.Value,
            (double)row.Volume.Value / 100, row.Mute.Checked)).ToArray();
        var clip = SurroundChannelTest.Create(
            new SpeakerShifterSettings(Layout51Or71, placements, (double)rotation.Value), channel);
        if (clip is null)
        {
            StopSound();
            notice = StudioStrings.Format("Surround.Silent", rows[channel].Caption);
        }
        else
        {
            notice = null;
            tested = channel;
            session.Edit(engine => engine.SetPad(TestPad, new SoundboardPad(clip)));
            _ = session.PressAsync(TestPad);
        }
        ShowState();
    }

    // Reconstrói as linhas com as posições padrão do formato escolhido.
    private void ShowChannels()
    {
        var format = Layout51Or71;
        var order = SpeakerShifterSettings.ChannelOrder(format);
        var defaults = SpeakerShifterSettings.DefaultPlacements(format);
        channels.SuspendLayout();
        foreach (var row in rows) row.Box.Dispose();
        rows.Clear();
        tested = null;
        for (int index = 0; index < order.Count; index++)
        {
            var row = CreateRow(order[index], defaults[index], index);
            rows.Add(row);
            channels.Controls.Add(row.Box, 0, index);
        }
        channels.ResumeLayout(true);
    }

    private ChannelRow CreateRow(SpeakerChannel channel, SpeakerPlacement placement, int index)
    {
        string caption = StudioStrings.Get("Surround.Channel" + channel);
        string Named(string key) => StudioStrings.Get(key) + ": " + caption;
        var angle = Number("Angle" + channel, Named("Surround.Angle"), -180, 180, (decimal)placement.AzimuthDegrees);
        // O LFE não é direcional: fica sempre no centro.
        angle.Enabled = channel != SpeakerChannel.LowFrequency;
        var distance = Number("Distance" + channel, Named("Surround.Distance"),
            (decimal)SpeakerPlacement.MinimumDistanceMeters, (decimal)SpeakerPlacement.MaximumDistanceMeters,
            (decimal)placement.DistanceMeters);
        distance.DecimalPlaces = 1;
        distance.Increment = .5m;
        var volume = Number("Volume" + channel, Named("Surround.Volume"), 0, 100, (decimal)(placement.Volume * 100));
        var mute = new CheckBox { Name = "Mute" + channel, AutoSize = true, Text = StudioStrings.Get("Surround.Mute"),
            AccessibleName = Named("Surround.Mute"), Checked = placement.Muted, Margin = new Padding(3, 6, 3, 3) };
        var test = Command("Test" + channel, "Surround.Test");
        test.AccessibleName = Named("Surround.Test");
        test.Click += (_, _) => Test(index);
        var title = new Label { AutoSize = true, Text = caption, Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(3, 7, 12, 3) };
        var box = Row(title, mute, test, Pair("Surround.Angle", angle), Pair("Surround.Distance", distance),
            Pair("Surround.Volume", volume));
        box.SetFlowBreak(test, true);
        box.Margin = new Padding(0, 0, 0, 10);
        return new(box, caption, angle, distance, volume, mute, test);
    }

    private void ShowState()
    {
        if (IsDisposed) return;
        var snapshot = session.Snapshot();
        bool ready = !stopped && outputId is not null;
        foreach (var row in rows) row.Test.Enabled = ready;
        stop.Enabled = !stopped;
        bool playing = tested is not null && snapshot.Pads[TestPad] == SoundboardPadState.Playing &&
            snapshot.State == SoundboardSessionState.Active;
        status.Text = snapshot.Error ?? notice ?? (playing ? StudioStrings.Format("Surround.Playing", rows[tested!.Value].Caption) : "");
    }

    private static Label Hint(string key) => new() { AutoSize = true, MaximumSize = new Size(RowWidth, 0),
        Text = StudioStrings.Get(key), Margin = new Padding(3, 3, 3, 8) };

    private static Button Command(string id, string key) => new() { Name = id, AutoSize = true, Text = StudioStrings.Get(key) };

    private static NumericUpDown Number(string id, string accessibleName, decimal minimum, decimal maximum, decimal value) =>
        new() { Name = id, AccessibleName = accessibleName, Minimum = minimum, Maximum = maximum, Value = value, Width = 60 };

    // Rótulo e campo andam juntos quando a linha quebra.
    private static FlowLayoutPanel Pair(string key, Control field)
    {
        var pair = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 8, 0) };
        pair.Controls.Add(new Label { AutoSize = true, Text = StudioStrings.Get(key), Margin = new Padding(3, 7, 3, 3) });
        pair.Controls.Add(field);
        return pair;
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(RowWidth, 0) };
        row.Controls.AddRange(controls);
        return row;
    }

    private sealed record ChannelRow(FlowLayoutPanel Box, string Caption, NumericUpDown Angle, NumericUpDown Distance,
        NumericUpDown Volume, CheckBox Mute, Button Test);
}
