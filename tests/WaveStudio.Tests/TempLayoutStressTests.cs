using System.Globalization;
using System.Text;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// TEMPORÁRIO (diagnóstico, não integrar): reproduz o layout desatualizado do AdvancedPreviewPanel.
internal static class TempLayoutStressTests
{
    internal static Task Run(string culture, bool settle) => Sta(() =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var report = new StringBuilder();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Count(string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int round = 0; round < 200 && clock.Elapsed < TimeSpan.FromSeconds(150); round++)
        {
            using var panel = new AdvancedPreviewPanel { SettleEnabled = settle };
            using var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
            host.Controls.Add(panel);
            if (round % 2 == 0) LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
            else host.Show();
            Count("montagens");
            if (Stale(panel) is { } initial) { Count("velho_ao_mostrar"); Note(initial, 720); }

            host.ClientSize = new Size(480, 620);
            PreferencesUiTests.Descendants(panel).OfType<Button>()
                .Single(b => b.AccessibleName == WaveStudio.Audio.Localization.StudioStrings.Get("AdvancedPreview.AddFilter"))
                .PerformClick();
            Check(480);
            foreach (int width in new[] { 500, 540, 600, 660, 720, 800, 640, 560, 520, 490, 480 })
            {
                host.ClientSize = new Size(width, 620);
                Check(width);
            }
            counts["settle"] = counts.GetValueOrDefault("settle") + panel.SettleCount; counts["settle_cheios"] = counts.GetValueOrDefault("settle_cheios") + panel.SettleFull; counts["settle_ms"] = counts.GetValueOrDefault("settle_ms") + (int)System.Diagnostics.Stopwatch.GetElapsedTime(0, panel.SettleTicks).TotalMilliseconds; counts["total_ms"] = (int)clock.ElapsedMilliseconds;

            void Check(int width)
            {
                Count("verificacoes");
                if (Stale(panel) is not { } stale) return;
                Count("velho_largura_" + width);
                Note(stale, width);
                panel.PerformLayout();
                if (Stale(panel) is null) { Count("cura_1_painel"); return; }
                var all = new List<Control> { panel };
                all.AddRange(PreferencesUiTests.Descendants(panel).Where(c => c.Controls.Count > 0));
                for (int i = all.Count - 1; i >= 0; i--) all[i].PerformLayout();
                if (Stale(panel) is null) { Count("cura_2_de_dentro_para_fora"); return; }
                foreach (var c in all) c.SuspendLayout();
                foreach (var c in all) c.PerformLayout(c, "Bounds");
                for (int i = all.Count - 1; i >= 0; i--) all[i].ResumeLayout(true);
                if (Stale(panel) is null) { Count("cura_3_lote"); return; }
                foreach (var c in all) c.SuspendLayout();
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    all[i].ResumeLayout(false);
                    all[i].PerformLayout(all[i], "PreferredSize");
                }
                if (Stale(panel) is null) { Count("cura_4_preferredsize"); return; }
                Count("sem_cura");
            }

            void Note(string text, int width)
            {
                if (report.Length < 2500) report.Append(CultureInfo.InvariantCulture, $"\n[{round} w={width}] {text}");
            }
        }

        Assert.Fail(culture + " settle=" + settle + ": " + string.Join("; ", counts.Select(p => p.Key + "=" + p.Value)) + report);
        return Task.CompletedTask;
    });

    private static Task Sta(Func<Task> body)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            using var context = new ApplicationContext();
            using var dispatch = new Control();
            _ = dispatch.Handle;
            dispatch.BeginInvoke((Action)(async () =>
            {
                try { await body(); }
                catch (Exception error) { failure = error; }
                finally { context.ExitThread(); }
            }));
            Application.Run(context);
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.WaitAsync(TimeSpan.FromSeconds(200));
    }

    private static string? Stale(Control root)
    {
        var bad = new StringBuilder();
        foreach (var table in PreferencesUiTests.Descendants(root).OfType<TableLayoutPanel>())
        {
            int rows = table.GetRowHeights().Sum();
            if (rows <= table.ClientSize.Height) continue;
            bad.Append(CultureInfo.InvariantCulture,
                $"tabela {table.Parent?.Text} {table.ClientSize.Width}x{table.ClientSize.Height} pref={table.GetPreferredSize(new Size(table.Width, 0)).Height} linhas={string.Join(',', table.GetRowHeights())}; ");
        }
        return bad.Length == 0 ? null : bad.ToString();
    }
}

public sealed class TempStress0Tests { [Fact] public Task Run() => TempLayoutStressTests.Run("pt-BR", false); }
public sealed class TempStress1Tests { [Fact] public Task Run() => TempLayoutStressTests.Run("en-US", false); }
public sealed class TempStress2Tests { [Fact] public Task Run() => TempLayoutStressTests.Run("es-ES", false); }
public sealed class TempStress3Tests { [Fact] public Task Run() => TempLayoutStressTests.Run("pt-BR", true); }
public sealed class TempStress4Tests { [Fact] public Task Run() => TempLayoutStressTests.Run("en-US", true); }
public sealed class TempStress5Tests { [Fact] public Task Run() => TempLayoutStressTests.Run("es-ES", true); }
