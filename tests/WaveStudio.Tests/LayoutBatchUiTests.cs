using System.Globalization;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// Na coleção serial "MainForm UI": monta o painel avançado (~180 controles) duas vezes, como os demais
// testes pesados de UI, para não disputar a fase paralela com os prazos de 20 s do OnSta.
[Collection("MainForm UI")]
public sealed class LayoutBatchUiTests(ITestOutputHelper output)
{
    // Reproduz o caminho de produção de MicrophoneTestPanel.SetAdvancedVisibility: o formulário já está
    // visível, o painel avançado é anexado a um Panel oculto com AutoSize e o Panel passa a visível. A base
    // faz isso direto; a outra variante usa LayoutBatch.ShowWithSuspendedLayout no Panel. O layout final
    // tem de ser o mesmo (Bounds de todos os descendentes do painel e o tamanho do Panel) e as passadas de
    // Layout observadas no formulário inteiro têm de cair.
    [Fact]
    public Task SuspendedShowKeepsBoundsAndNeedsFewerLayoutPasses() => PreferencesUiTests.OnSta(() =>
    {
        var (baseBounds, baseHostSize, baseLayouts) = Expand(suspended: false);
        var (batchBounds, batchHostSize, batchLayouts) = Expand(suspended: true);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[medicao] LayoutBatch controles={baseBounds.Length}; layouts_base={baseLayouts}; layouts_suspenso={batchLayouts}; host_base={baseHostSize}; host_suspenso={batchHostSize}"));

        Assert.Equal(baseHostSize, batchHostSize);
        Assert.Equal(baseBounds, batchBounds);
        Assert.True(batchLayouts < baseLayouts,
            string.Create(CultureInfo.InvariantCulture, $"layouts_suspenso={batchLayouts}; layouts_base={baseLayouts}"));
        return Task.CompletedTask;
    });

    private static (Rectangle[] Bounds, Size HostSize, int Layouts) Expand(bool suspended)
    {
        using var form = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
        // Mesmas propriedades do advancedHost de MicrophoneTestPanel.
        var host = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Visible = false };
        form.Controls.Add(host);
        form.Show();
        var panel = new AdvancedPreviewPanel();
        host.Controls.Add(panel);

        int layouts = 0;
        foreach (var control in new Control[] { form }.Concat(PreferencesUiTests.Descendants(form)))
            control.Layout += (_, _) => layouts++;

        if (suspended)
            LayoutBatch.ShowWithSuspendedLayout(host, () => host.Visible = true);
        else
            host.Visible = true;

        Assert.True(panel.Visible);
        return (PreferencesUiTests.Descendants(panel).Select(control => control.Bounds).ToArray(), host.Size, layouts);
    }
}
