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

    // CI-T13: cada rodada mede duas variantes, na mesma thread STA e na mesma ordem. "base" é o fluxo
    // anterior, sem mudança. "suspender_layout" só difere em "mostrar": antes de Show() suspende o layout
    // do formulário, do painel e de todos os descendentes que têm filhos (de fora para dentro) e, depois
    // de Show(), retoma com ResumeLayout(true) de dentro para fora, de modo que cada contêiner faz sua
    // passada enquanto os ancestrais ainda estão suspensos. É só medição para testar a hipótese do CI-T12
    // (a cadeia PreferredSize que sobe dos FlowLayoutPanel aninhados até o Form); a produção não muda.
    // Depois de "mostrar", a variante compara os Bounds de todos os descendentes com os da base (mesma
    // ordem de Descendants) e imprime quantos diferem, sem asserção: um layout final diferente invalida a
    // variante como proposta de UI. A variante roda depois da base, já com o JIT aquecido, então o tempo
    // dela pode sair um pouco favorecido; as contagens de Layout não dependem disso.
    private static readonly string[] Variants = ["base", "suspender_layout"];

    [Fact]
    public Task ReportsBuildShowPaintAndDisposeCostPerPhase() => PreferencesUiTests.OnSta(() =>
    {
        string configuration = typeof(AdvancedPreviewCostMeasurementTests).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[medicao] AdvancedPreviewPanel configuracao={configuration}; nucleos={Environment.ProcessorCount}; rodadas={Rounds}; unidade=ms (parede/cpu da thread STA)"));
        for (int round = 1; round <= Rounds; round++)
        {
            Rectangle[]? baseBounds = null;
            foreach (string variant in Variants)
            {
                baseBounds = MeasureVariant(round, variant, baseBounds) ?? baseBounds;
            }
        }
        return Task.CompletedTask;
    });

    // Mede uma variante de uma rodada; devolve os Bounds dos descendentes logo depois de "mostrar" quando
    // a variante é a base (para comparação), ou null nas demais.
    private Rectangle[]? MeasureVariant(int round, string variant, Rectangle[]? baseBounds)
    {
        bool isBase = string.Equals(variant, "base", StringComparison.Ordinal);
        Rectangle[]? shownBounds = null;
        string boundsComparison = "bounds_diferentes_da_base=(base)";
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
            // CI-T8: além dos totais (inalterados), cada subfase guarda a contagem de Layout por tipo do
            // controle que fez a passada e por AffectedProperty (motivo informado pelo WinForms), impressa
            // em linhas [medicao] próprias depois da linha da rodada.
            var counters = new PhaseCounters(host, panel);
            var breakdowns = new List<string>();
            probe = Probe.Start();
            var subphase = Probe.Start();
            host.Controls.Add(panel);
            phases.Add(subphase.Stop("anexar"));
            string attachCounts = counters.TakeAndReset("anexar", breakdowns);
            subphase = Probe.Start();
            if (isBase)
            {
                host.Show();
            }
            else
            {
                // De fora para dentro na suspensão; Descendants é pré-ordem, então a lista invertida
                // retoma cada contêiner antes de qualquer ancestral.
                var suspended = new Control[] { host, panel }
                    .Concat(PreferencesUiTests.Descendants(panel).Where(control => control.Controls.Count > 0))
                    .ToList();
                foreach (var container in suspended)
                {
                    container.SuspendLayout();
                }
                host.Show();
                for (int index = suspended.Count - 1; index >= 0; index--)
                {
                    suspended[index].ResumeLayout(true);
                }
            }
            phases.Add(subphase.Stop("mostrar"));
            string showCounts = counters.TakeAndReset("mostrar", breakdowns);
            phases.Add(probe.Stop("exibir"));
            phases.Add(attachCounts);
            phases.Add(showCounts);
            var bounds = PreferencesUiTests.Descendants(panel).Select(control => control.Bounds).ToArray();
            if (isBase)
            {
                shownBounds = bounds;
            }
            else
            {
                boundsComparison = baseBounds is { } reference && reference.Length == bounds.Length
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"bounds_diferentes_da_base={bounds.Where((rectangle, index) => rectangle != reference[index]).Count()}")
                    : "bounds_diferentes_da_base=(sem base comparável)";
            }
            foreach (string breakdown in breakdowns)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"[medicao] AdvancedPreviewPanel rodada={round}; variante={variant}; {breakdown}"));
            }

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
            $"[medicao] AdvancedPreviewPanel rodada={round}; variante={variant}; controles={controls}; {boundsComparison}; {string.Join("; ", phases)}"));
        return shownBounds;
    }

    // Conta, sem interferir, os eventos Layout (passadas de layout iniciadas) e HandleCreated (janelas
    // Win32 criadas) do formulário, do painel e de todos os descendentes existentes no momento da criação.
    // CI-T8: os eventos Layout também são agrupados pelo tipo do controle que executou a passada (o
    // contêiner cujo OnLayout rodou) e por LayoutEventArgs.AffectedProperty ("(nenhum)" quando nulo ou
    // vazio). Só nomes de tipo e de propriedade do WinForms são impressos; nenhum texto da interface.
    // CI-T9: as passadas com motivo PreferredSize no formulário e no próprio painel (as raízes) também são
    // agrupadas por "raiz>tipo de LayoutEventArgs.AffectedControl" ("(nenhum)" quando nulo), para saber
    // quais filhos disparam as passadas da raiz. Os totais e os agrupamentos do CI-T8 não mudam.
    // CI-T12: todas as passadas com motivo PreferredSize (de qualquer contêiner observado, não só das
    // raízes) também são agrupadas por "contêiner>tipo de LayoutEventArgs.AffectedControl", para achar o
    // descendente que inicia a cadeia até o TableLayoutPanel filho direto do painel. Os totais e os
    // agrupamentos do CI-T8 e do CI-T9 não mudam.
    private sealed class PhaseCounters
    {
        private readonly Dictionary<string, int> layoutsByType = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> layoutsByReason = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> rootPreferredSizeByAffected = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> preferredSizeByAffected = new(StringComparer.Ordinal);
        private int layouts;
        private int handles;

        public PhaseCounters(Form host, Control panel)
        {
            foreach (var control in new Control[] { host, panel }.Concat(PreferencesUiTests.Descendants(panel)))
            {
                string typeName = control.GetType().Name;
                bool isRoot = ReferenceEquals(control, host) || ReferenceEquals(control, panel);
                control.Layout += (_, e) =>
                {
                    layouts++;
                    Increment(layoutsByType, typeName);
                    Increment(layoutsByReason, string.IsNullOrEmpty(e.AffectedProperty) ? "(nenhum)" : e.AffectedProperty);
                    if (string.Equals(e.AffectedProperty, "PreferredSize", StringComparison.Ordinal))
                    {
                        string key = typeName + ">" + (e.AffectedControl?.GetType().Name ?? "(nenhum)");
                        Increment(preferredSizeByAffected, key);
                        if (isRoot)
                        {
                            Increment(rootPreferredSizeByAffected, key);
                        }
                    }
                };
                control.HandleCreated += (_, _) => handles++;
            }
        }

        public string TakeAndReset(string phase, List<string> breakdowns)
        {
            string result = string.Create(CultureInfo.InvariantCulture,
                $"layouts_{phase}={layouts}; handles_{phase}={handles}");
            breakdowns.Add(string.Create(CultureInfo.InvariantCulture,
                $"layouts_por_tipo_{phase}={Format(layoutsByType)}; layouts_por_motivo_{phase}={Format(layoutsByReason)}; preferredsize_raiz_por_afetado_{phase}={Format(rootPreferredSizeByAffected)}; preferredsize_por_conteiner_afetado_{phase}={Format(preferredSizeByAffected)}"));
            layouts = 0;
            handles = 0;
            layoutsByType.Clear();
            layoutsByReason.Clear();
            rootPreferredSizeByAffected.Clear();
            preferredSizeByAffected.Clear();
            return result;
        }

        private static void Increment(Dictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out int current);
            counts[key] = current + 1;
        }

        // Ordem decrescente de contagem e, no empate, ordinal pelo nome, para linhas comparáveis entre CIs.
        private static string Format(Dictionary<string, int> counts) => counts.Count == 0
            ? "(nenhum)"
            : string.Join(",", counts
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}:{pair.Value}")));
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
