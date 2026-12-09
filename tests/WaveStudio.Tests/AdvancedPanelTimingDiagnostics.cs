using System.Diagnostics;
using System.Globalization;
using System.Text;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// DIAGNÓSTICO TEMPORÁRIO — branch sem PR, nunca integrar na main.
// Mede o custo de montar, exibir, redimensionar e descartar o AdvancedPreviewPanel para separar
// as hipóteses do alerta de estabilidade de 09/12/2026 (NEXT_TASK): (a) o painel ficou mais caro
// depois da F10-I8/F10-I10; (b) disputa de CPU dos runners de 2 núcleos na fase paralela.
// Os dois testes falham de propósito com Assert.Fail para que as medidas apareçam no log do CI.
// A medida "isolada" roda numa coleção sem paralelismo (depois da fase paralela); a "paralela"
// roda junto com as demais classes, como os testes que estouraram prazo.
[CollectionDefinition("Diagnóstico isolado do painel avançado", DisableParallelization = true)]
public sealed class AdvancedPanelTimingIsolatedCollection;

[Collection("Diagnóstico isolado do painel avançado")]
public sealed class AdvancedPanelTimingIsolatedDiagnostics
{
    [Fact]
    public async Task DiagnosticoIsolado()
    {
        string report = await AdvancedPanelTiming.MeasureAsync("isolado");
        Assert.Fail(report);
    }
}

public sealed class AdvancedPanelTimingParallelDiagnostics
{
    [Fact]
    public async Task DiagnosticoParalelo()
    {
        string report = await AdvancedPanelTiming.MeasureAsync("paralelo");
        Assert.Fail(report);
    }
}

internal static class AdvancedPanelTiming
{
    private const int Iterations = 6;
    private static readonly int[] Widths = [520, 640, 720, 900, 1100, 720];

    internal static async Task<string> MeasureAsync(string mode)
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.TrySetResult(Measure(mode)); }
            catch (Exception error) { completion.TrySetException(error); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        // Prazo folgado só para não travar a suíte; a medida é o objetivo, não o prazo.
        return await completion.Task.WaitAsync(TimeSpan.FromSeconds(120), TestContext.Current.CancellationToken);
    }

    private static string Measure(string mode)
    {
        var report = new StringBuilder();
        var invariant = CultureInfo.InvariantCulture;
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        report.Append(invariant, $"DIAG-PAINEL modo={mode} config={configuration} cpus={Environment.ProcessorCount}");
        report.AppendLine();
        report.AppendLine("iter;ctor_ms;show_ms;resize_ms;dispose_ms;total_ms;controles");
        var all = Stopwatch.StartNew();
        for (int iteration = 0; iteration < Iterations; iteration++)
        {
            var watch = Stopwatch.StartNew();
            var panel = new AdvancedPreviewPanel();
            double ctor = watch.Elapsed.TotalMilliseconds;

            watch.Restart();
            var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
            host.Controls.Add(panel);
            host.Show();
            Application.DoEvents();
            double show = watch.Elapsed.TotalMilliseconds;

            watch.Restart();
            foreach (int width in Widths)
            {
                host.ClientSize = new Size(width, 560);
                host.PerformLayout();
                Application.DoEvents();
            }
            double resize = watch.Elapsed.TotalMilliseconds;

            int controls = Count(panel);
            watch.Restart();
            host.Dispose();
            panel.Dispose();
            double dispose = watch.Elapsed.TotalMilliseconds;
            double total = ctor + show + resize + dispose;
            report.Append(invariant, $"{iteration};{ctor:F1};{show:F1};{resize:F1};{dispose:F1};{total:F1};{controls}");
            report.AppendLine();
        }
        report.Append(invariant, $"DIAG-PAINEL total_ms={all.Elapsed.TotalMilliseconds:F1}");
        return report.ToString();
    }

    private static int Count(Control parent) =>
        parent.Controls.Cast<Control>().Sum(child => 1 + Count(child));
}
