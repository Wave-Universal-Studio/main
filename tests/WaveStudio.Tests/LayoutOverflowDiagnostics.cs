using System.Globalization;
using System.Text;

namespace WaveStudio.Tests;

// Diagnóstico das verificações de largura mínima do painel avançado (CI-T17). No CI 49073779411 (main
// 74e37fc, Release) quatro controles da seção Imagem estéreo ficaram fora da área do painel de forma
// intermitente, e a mensagem só trazia o nome do controle. A condição verificada não muda: este auxiliar
// só monta a mensagem de falha com as posições do controle e de cada ancestral até o formulário (e as
// alturas das linhas de cada TableLayoutPanel), para que uma nova ocorrência mostre qual contêiner ficou
// com o layout desatualizado. Só lê propriedades já calculadas; não força layout nem muda a árvore.
internal static class LayoutOverflowDiagnostics
{
    // Mensagem da asserção "o controle cabe na área": o rótulo original quando cabe; o rótulo com as
    // posições quando não cabe. Assim o texto só é montado no caso de falha.
    internal static string? Message(string? label, Control field, Rectangle area, Rectangle bounds) =>
        area.Contains(bounds) ? label : Describe(label, field, area, bounds);

    internal static string Describe(string? label, Control field, Rectangle area, Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(field);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture,
            $"{label} | cultura={CultureInfo.CurrentUICulture.Name}; area_tela={Format(area)}; controle_tela={Format(bounds)}");
        for (Control? current = field; current is not null; current = current.Parent)
        {
            text.Append(CultureInfo.InvariantCulture,
                $" | {current.GetType().Name} bounds={Format(current.Bounds)} cliente={current.ClientSize.Width}x{current.ClientSize.Height} dock={current.Dock} visivel={current.Visible}");
            if (current is TableLayoutPanel table)
                text.Append(" linhas=").AppendJoin(',',
                    table.GetRowHeights().Select(height => height.ToString(CultureInfo.InvariantCulture)));
        }
        return text.ToString();
    }

    private static string Format(Rectangle rectangle) => string.Create(CultureInfo.InvariantCulture,
        $"({rectangle.X},{rectangle.Y},{rectangle.Width}x{rectangle.Height})");
}
