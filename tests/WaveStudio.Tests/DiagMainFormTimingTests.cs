using System.Diagnostics;
using System.Text;
using WaveStudio.Audio;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;
using static WaveStudio.Tests.PreferencesUiTests;

namespace WaveStudio.Tests;

// DIAGNÓSTICO DESCARTÁVEL (branch sem PR) — não integrar na main.
// Mede por fase a abertura do MainForm, isolada da concorrência da suíte, e
// publica os tempos no motivo de Skip para aparecerem no log do CI.
public sealed class DiagMainFormTimingTests
{
    [Fact]
    public async Task MedirAberturaDoMainFormPorFase()
    {
        var report = new StringBuilder();
        var thread = new Thread(() => Measure(report)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await Task.Run(() => thread.Join(TimeSpan.FromSeconds(240)), TestContext.Current.CancellationToken);
        Assert.Skip("DIAG-MAINFORM " + report.ToString().Replace('\n', ' '));
    }

    private static void Measure(StringBuilder report)
    {
        try
        {
            using var context = new ApplicationContext();
            using var dispatch = new Control();
            _ = dispatch.Handle;
            dispatch.BeginInvoke((Action)(async () =>
            {
                try
                {
                    for (int round = 0; round < 6; round++) await Round(round, report);
                    await PanelOnly(report);
                }
                catch (Exception error) { report.Append("ERRO ").Append(error.GetType().Name).Append(' ').Append(error.Message); }
                finally { context.ExitThread(); }
            }));
            Application.Run(context);
        }
        catch (Exception error) { report.Append("ERRO-STA ").Append(error.Message); }
    }

    private static async Task PanelOnly(StringBuilder report)
    {
        var ctor = new List<double>(); var shown = new List<double>();
        for (int i = 0; i < 12; i++)
        {
            var watch = Stopwatch.StartNew();
            using var panel = new ExternalRouteReadinessPanel(new ExternalRouteReadinessService());
            ctor.Add(watch.Elapsed.TotalMilliseconds);
            using var host = new Form { ShowInTaskbar = false, Opacity = 0, ClientSize = new Size(900, 700) };
            watch.Restart();
            host.Controls.Add(panel);
            host.Show();
            await Task.Yield();
            shown.Add(watch.Elapsed.TotalMilliseconds);
            host.Close();
        }
        report.Append($"PAINEL ctor[{string.Join(',', ctor.Select(v => v.ToString("F0")))}] show[{string.Join(',', shown.Select(v => v.ToString("F0")))}] ");
    }

    private static async Task Round(int round, StringBuilder report)
    {
        using var directory = new TemporarySettingsDirectory();
        var backend = new MicrophoneTestTests.FakeBackend();
        var total = Stopwatch.StartNew();
        var phase = Stopwatch.StartNew();
        var times = new List<string>();
        void Mark(string name) { times.Add($"{name}={phase.Elapsed.TotalMilliseconds:F0}"); phase.Restart(); }

        using var form = new MainForm(new SettingsStore(directory.FilePath), _ => { },
            microphoneSession: new MicrophoneTestSession(backend), workAreas: () => [new WindowArea(0, 0, 1920, 1080)])
        { ShowInTaskbar = false, Opacity = 0 };
        Mark("ctor");
        form.Show();
        Mark("show");
        await PumpUntilAsync(() => Descendants(form).OfType<Label>().Any(label =>
            label.AccessibleName?.StartsWith("Estado do armazenamento de preferências", StringComparison.Ordinal) == true && label.Text.Length > 0));
        Mark("storage");
        await form.StartupTask; await form.RefreshTask;
        Mark("startup");
        var tabs = form.Controls[0].Controls.OfType<TabControl>().Single();
        tabs.SelectedIndex = 2;
        var eq = Descendants(form).OfType<EqualizerPreviewPanel>().Single();
        await PumpUntilAsync(() => eq.Enabled);
        Mark("tabMic");
        eq.Activate.Checked = true;
        for (int i = 0; i < 30; i++) { eq.Bands[0].Value = i % 5; await Task.Delay(1, TestContext.Current.CancellationToken); }
        Mark("eq30");
        tabs.SelectedIndex = 3;
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Mark("tabRota300");
        tabs.SelectedIndex = 0;
        form.Close();
        await PumpUntilAsync(() => form.IsDisposed);
        Mark("close");
        report.Append($"R{round}[total={total.Elapsed.TotalMilliseconds:F0} {string.Join(' ', times)}] ");
    }
}
