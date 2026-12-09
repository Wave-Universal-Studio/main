using System.Text;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Desktop;

internal enum ParametricPresetFileStatus
{
    Read,
    TooLong,
    Unreadable
}

// Leitura limitada do arquivo de preset escolhido pelo usuário. Lê no máximo um caractere além do limite do
// importador, então um arquivo enorme nunca é carregado inteiro na memória. A codificação segue a marca de
// ordem de bytes (UTF-8, UTF-16 ou UTF-32) e, sem marca, UTF-8; bytes inválidos viram U+FFFD e a linha
// correspondente é recusada pelo importador, salvo em comentários, que ele ignora.
internal static class ParametricPresetFile
{
    internal static ParametricPresetFileStatus TryRead(string path, out string text)
    {
        text = "";
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new StreamReader(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                detectEncodingFromByteOrderMarks: true);
            var buffer = new char[ParametricPresetImporter.MaximumTextLength + 1];
            int count = reader.ReadBlock(buffer, 0, buffer.Length);
            if (count > ParametricPresetImporter.MaximumTextLength) return ParametricPresetFileStatus.TooLong;
            text = new string(buffer, 0, count);
            return ParametricPresetFileStatus.Read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or System.Security.SecurityException)
        {
            return ParametricPresetFileStatus.Unreadable;
        }
    }
}

// Confirmação modal antes de substituir o EQ paramétrico: mostra a curva do preset importado no mesmo gráfico
// do painel e começa com o foco em Cancelar, para Enter ou Esc não substituírem nada por engano.
internal sealed class ParametricPresetImportDialog : Form
{
    internal ParametricPresetImportDialog(ParametricEqualizerSettings preview, int? recordedSampleRate, string message)
    {
        Text = StudioStrings.Get("AdvancedPreview.ImportDialogTitle");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        const int width = 520;
        var prompt = new Label { Text = message, AutoSize = true, MaximumSize = new Size(width, 0) };
        var plot = new ParametricResponsePlot { Dock = DockStyle.None, Width = width };
        plot.ShowResponse(preview, recordedSampleRate);
        var description = new Label { Text = plot.AccessibleDescription, AutoSize = true, MaximumSize = new Size(width, 0) };

        var replace = new Button
        {
            Text = StudioStrings.Get("AdvancedPreview.ImportReplace"), AutoSize = true, DialogResult = DialogResult.Yes
        };
        var cancel = new Button
        {
            Text = StudioStrings.Get("AdvancedPreview.ImportCancel"), AutoSize = true, DialogResult = DialogResult.Cancel
        };
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft,
            Anchor = AnchorStyles.Right
        };
        buttons.Controls.AddRange([cancel, replace]);

        var layout = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill
        };
        layout.Controls.Add(prompt, 0, 0);
        layout.Controls.Add(plot, 0, 1);
        layout.Controls.Add(description, 0, 2);
        layout.Controls.Add(buttons, 0, 3);
        Controls.Add(layout);

        AcceptButton = cancel;
        CancelButton = cancel;
        ActiveControl = cancel;
    }

    internal static bool Confirm(IWin32Window? owner, ParametricEqualizerSettings preview, int? recordedSampleRate, string message)
    {
        using var dialog = new ParametricPresetImportDialog(preview, recordedSampleRate, message);
        var answer = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return answer == DialogResult.Yes;
    }
}
