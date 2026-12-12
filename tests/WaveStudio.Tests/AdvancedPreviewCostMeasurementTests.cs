using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using WaveStudio.Desktop;
using Xunit;

namespace WaveStudio.Tests;

// CI-T5: só medição do custo de construir e exibir o AdvancedPreviewPanel. No Release do CI 48987283269
// as classes que montam o painel estavam entre as mais caras (AdvancedPreviewUiTests ≈4 s por caso na
// fase paralela; StereoWidthBassMonoPreferencesTests e DelayReverbPreferencesTests 13,0 s e 10,6 s
// somados na "MainForm UI"), sem que se soubesse se o custo é do próprio painel ou da disputa de CPU no
// runner. Este teste roda na coleção serial "MainForm UI" (fora da fase paralela) e imprime, por fase,
// o tempo de parede e o tempo de CPU da própria thread STA (GetThreadTimes: usuário + núcleo, com
// granularidade do tique do agendador, ≈15,6 ms; o trabalho de outros processos, como DWM, não entra).
// Não há asserção de tempo nem prazo novo: as asserções só confirmam que o painel foi montado e que o
// relógio de CPU da thread pôde ser lido. As linhas com o marcador [medicao] são extraídas do relatório
// XML pelo passo "Resumir duração por coleção" do workflow.
[Collection("MainForm UI")]
public sealed class AdvancedPreviewCostMeasurementTests(ITestOutputHelper output)
{
    // Uma rodada: no commit 61e7dc4 (CI 49004740251) as três rodadas (1 fria, 2 quentes) deram o mesmo
    // custo (Release ~1,24 s, Debug ~1,85 s cada), e cada rodada pesa na fase serial da regressão,
    // cuja regressão Debug chegou a 4m52s nesse CI, com prazo global de 330 s.
    private const int Rounds = 1;

    [Fact]
    public Task ReportsBuildShowPaintAndDisposeCostPerPhase() => PreferencesUiTests.OnSta(() =>
    {
        string configuration = typeof(AdvancedPreviewCostMeasurementTests).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[medicao] AdvancedPreviewPanel configuracao={configuration}; nucleos={Environment.ProcessorCount}; rodadas={Rounds}; unidade=ms (parede/cpu da thread STA)"));
        for (int round = 1; round <= Rounds; round++)
        {
            var phases = new List<string>();
            var total = Probe.Start();

            var probe = Probe.Start();
            var panel = new AdvancedPreviewPanel();
            phases.Add(probe.Stop("construir"));
            int controls = PreferencesUiTests.Descendants(panel).Count();

            var host = new Form { ClientSize = new Size(720, 560), ShowInTaskbar = false, Opacity = 0 };
            try
            {
                // CI-T6: "exibir" continua sendo a soma de anexar + mostrar (comparável ao CI-T5) e passa a
                // ser decomposto, com a contagem de eventos Layout e HandleCreated do formulário, do painel e
                // de todos os descendentes em cada subfase. Os contadores só observam; não mudam o layout.
                var counters = new PhaseCounters(host, panel);
                probe = Probe.Start();
                var subphase = Probe.Start();
                host.Controls.Add(panel);
                phases.Add(subphase.Stop("anexar"));
                string attachCounts = counters.TakeAndReset("anexar");
                subphase = Probe.Start();
                host.Show();
                phases.Add(subphase.Stop("mostrar"));
                string showCounts = counters.TakeAndReset("mostrar");
                phases.Add(probe.Stop("exibir"));
                phases.Add(attachCounts);
                phases.Add(showCounts);

                // Refresh invalida o formulário com os filhos e pinta de forma síncrona (WM_PAINT).
                probe = Probe.Start();
                host.Refresh();
                phases.Add(probe.Stop("pintar"));

                // A largura mínima do pré-visualizador, como em ControlsFitTheMinimumPreviewWidth.
                probe = Probe.Start();
                host.ClientSize = new Size(480, 620);
                host.Refresh();
                phases.Add(probe.Stop("redimensionar"));

                probe = Probe.Start();
                var snapshot = panel.Snapshot();
                phases.Add(probe.Stop("snapshot"));
                Assert.False(snapshot.Equalizer.Enabled);
                Assert.True(controls > 0);
            }
            finally
            {
                var disposing = Probe.Start();
                host.Dispose();
                panel.Dispose();
                phases.Add(disposing.Stop("descartar"));
            }
            phases.Add(total.Stop("total"));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[medicao] AdvancedPreviewPanel rodada={round}; controles={controls}; {string.Join("; ", phases)}"));
        }
        return Task.CompletedTask;
    });

    // Conta, sem interferir, os eventos Layout (passadas de layout iniciadas) e HandleCreated (janelas
    // Win32 criadas) do formulário, do painel e de todos os descendentes existentes no momento da criação.
    private sealed class PhaseCounters
    {
        private int layouts;
        private int handles;

        public PhaseCounters(Form host, Control panel)
        {
            foreach (var control in new Control[] { host, panel }.Concat(PreferencesUiTests.Descendants(panel)))
            {
                control.Layout += (_, _) => layouts++;
                control.HandleCreated += (_, _) => handles++;
            }
        }

        public string TakeAndReset(string phase)
        {
            string result = string.Create(CultureInfo.InvariantCulture,
                $"layouts_{phase}={layouts}; handles_{phase}={handles}");
            layouts = 0;
            handles = 0;
            return result;
        }
    }

    private readonly struct Probe
    {
        private readonly long wallStart;
        private readonly long cpuStart100ns;

        private Probe(long wallStart, long cpuStart100ns)
        {
            this.wallStart = wallStart;
            this.cpuStart100ns = cpuStart100ns;
        }

        public static Probe Start() => new(Stopwatch.GetTimestamp(), ThreadCpu100ns());

        public string Stop(string phase)
        {
            double wall = Stopwatch.GetElapsedTime(wallStart).TotalMilliseconds;
            double cpu = (ThreadCpu100ns() - cpuStart100ns) / 10_000.0;
            return string.Create(CultureInfo.InvariantCulture, $"{phase}={wall:F1}/{cpu:F1}");
        }

        private static long ThreadCpu100ns()
        {
            Assert.True(GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user),
                "GetThreadTimes falhou ao ler o tempo de CPU da thread STA.");
            return kernel + user;
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(nint thread, out long creationTime, out long exitTime, out long kernelTime, out long userTime);
}
