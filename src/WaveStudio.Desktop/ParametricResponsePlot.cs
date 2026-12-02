using System.Drawing.Drawing2D;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop;

internal sealed class ParametricResponsePlot : Control
{
    private const int ReferenceRate = 48000;
    private const int SampleCount = 121;
    private const double MinimumDb = -36;
    private const double MaximumDb = 24;
    private const double MinimumHz = ParametricFilterSettings.MinimumFrequencyHz;
    private const double MaximumHz = ParametricFilterSettings.MaximumFrequencyHz;
    private static readonly double LogSpan = Math.Log(MaximumHz / MinimumHz);
    private static readonly double[] Frequencies = Enumerable.Range(0, SampleCount)
        .Select(index => MinimumHz * Math.Exp(LogSpan * index / (SampleCount - 1))).ToArray();
    private static readonly (double Hz, string Label)[] FrequencyTicks =
        [(10, "10 Hz"), (100, "100 Hz"), (1000, "1 kHz"), (10000, "10 kHz"), (20000, "20 kHz")];
    private static readonly int[] GainTicks = [-36, -24, -12, 0, 12, 24];
    private (double Hz, double Db)[] points = [];

    internal ParametricResponsePlot()
    {
        AccessibleName = StudioStrings.Get("AdvancedPreview.ResponsePlot");
        AccessibleRole = AccessibleRole.Graphic;
        BackColor = SystemColors.Window;
        Dock = DockStyle.Top;
        Height = 145;
        TabStop = false;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
    }

    internal void ShowResponse(ParametricEqualizerSettings settings, int? recordedSampleRate)
    {
        int rate = recordedSampleRate ?? ReferenceRate;
        if (!ParametricEqualizerSettings.SupportsRate(rate))
        {
            points = [];
            AccessibleDescription = StudioStrings.Format("AdvancedPreview.ResponseUnsupported", rate);
        }
        else
        {
            // Inclui a frequência central de cada filtro ativo para capturar picos e cortes estreitos.
            points = Frequencies.Concat(settings.Filters.Where(filter => filter.IsActive)
                    .Select(filter => filter.FrequencyHz)).Distinct().Order()
                .Select(frequency => (frequency, settings.GetResponseDb(rate, frequency))).ToArray();
            double low = points.Min(point => point.Db), high = points.Max(point => point.Db);
            string source = StudioStrings.Format(recordedSampleRate is null
                ? "AdvancedPreview.ResponseNoClip" : "AdvancedPreview.ResponseClip", rate);
            string gain = low == 0 && high == 0 ? StudioStrings.Get("AdvancedPreview.ResponseFlat")
                : StudioStrings.Format("AdvancedPreview.ResponseRange", GainForDisplay(low), GainForDisplay(high));
            AccessibleDescription = source + " " + gain;
            if (low < MinimumDb || high > MaximumDb)
                AccessibleDescription += " " + StudioStrings.Format("AdvancedPreview.ResponseClipped", MinimumDb, MaximumDb);
        }

        Invalidate();
    }

    // A legenda usa uma casa decimal. Normaliza o sinal quando o valor exibido é zero.
    private static double GainForDisplay(double decibels) => Math.Abs(decibels) < .05 ? 0 : decibels;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int labelHeight = Font.Height;
        int left = TextRenderer.MeasureText("-36 dB", Font).Width;
        int right = TextRenderer.MeasureText("20 kHz", Font).Width / 2;
        var bounds = Rectangle.FromLTRB(left, labelHeight / 2, ClientSize.Width - right, ClientSize.Height - labelHeight - 2);
        if (bounds.Width < 60 || bounds.Height < 24) return;

        float X(double hz) => bounds.Left + (float)(Math.Log(hz / MinimumHz) / LogSpan * bounds.Width);
        float Y(double db) => bounds.Top + (float)((MaximumDb - Math.Clamp(db, MinimumDb, MaximumDb))
            / (MaximumDb - MinimumDb) * bounds.Height);

        Graphics graphics = e.Graphics;
        using var grid = new Pen(SystemColors.GrayText);
        using var zero = new Pen(SystemColors.WindowText) { DashStyle = DashStyle.Dash };
        foreach (int db in GainTicks)
        {
            float y = Y(db);
            graphics.DrawLine(db == 0 ? zero : grid, bounds.Left, y, bounds.Right, y);
            DrawLabel($"{db:+0;-0;0} dB", new(0, (int)y - labelHeight / 2, left - 2, labelHeight),
                TextFormatFlags.Right);
        }

        foreach (var (hz, label) in FrequencyTicks)
        {
            float x = X(hz);
            graphics.DrawLine(grid, x, bounds.Top, x, bounds.Bottom);
            int labelWidth = TextRenderer.MeasureText(label, Font).Width;
            if (hz == 10000 && X(MaximumHz) - x < labelWidth + 2) continue;
            DrawLabel(label, new((int)x - labelWidth / 2, bounds.Bottom + 2, labelWidth, labelHeight),
                TextFormatFlags.HorizontalCenter);
        }

        if (points.Length < 2) return;
        var curve = points.Select(point => new PointF(X(point.Hz), Y(point.Db))).ToArray();
        using var response = new Pen(SystemColors.Highlight, 2);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.DrawLines(response, curve);

        void DrawLabel(string label, Rectangle area, TextFormatFlags alignment) =>
            TextRenderer.DrawText(graphics, label, Font, area, SystemColors.WindowText,
                alignment | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
    }
}
