using WaveStudio.Audio.Engine;

namespace WaveStudio.Desktop;

internal sealed partial class ExternalRouteReadinessPanel
{
    // Criados só em BuildProcessProbe, na primeira ativação da aba Roteamento (EnsurePersonalExtras).
    private NumericUpDown processPid = null!;
    private Button checkProcess = null!;
    private Label processStatus = null!;
    private CancellationTokenSource? processProbeCancellation;
    private Task processProbeOperation = Task.CompletedTask;

    private Control BuildProcessProbe()
    {
        processPid = new()
        {
            Minimum = 1, Maximum = int.MaxValue, Value = 1, Width = 96,
            AccessibleName = PersonalText("ProcessPid")
        };
        checkProcess = NewPersonalButton("ProcessCheck");
        processStatus = NewLabel(PersonalText("ProcessIdle"));
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Top };
        var controls = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        controls.Controls.AddRange([NewLabel(PersonalText("ProcessPid")), processPid, checkProcess]);
        layout.Controls.Add(NewLabel(PersonalText("ProcessExplanation")), 0, 0);
        layout.Controls.Add(controls, 0, 1);
        layout.Controls.Add(processStatus, 0, 2);
        checkProcess.Click += (_, _) => BeginProcessProbe();
        processPid.ValueChanged += (_, _) => ShowStatus(processStatus, PersonalText("ProcessIdle"));
        return layout;
    }

    private bool CanProbeProcess => active && !stopped && !personalQuarantined &&
        personalRequest is null && liveCancellation is null && processProbeCancellation is null;

    private void UpdateProcessProbe()
    {
        if (!personalExtrasBuilt) return;
        processPid.Enabled = checkProcess.Enabled = CanProbeProcess;
    }

    private void CancelProcessProbe() => processProbeCancellation?.Cancel();

    private void BeginProcessProbe()
    {
        if (!CanProbeProcess) return;
        var cancellation = new CancellationTokenSource();
        processProbeCancellation = cancellation;
        ShowStatus(processStatus, PersonalText("ProcessChecking"));
        UpdatePersonalSection();
        processProbeOperation = ProbeProcessAsync((int)processPid.Value, cancellation);
    }

    private async Task ProbeProcessAsync(int pid, CancellationTokenSource cancellation)
    {
        string status;
        try
        {
            var token = cancellation.Token;
            Task<ProcessLoopbackStatus> probe = Task.Run(async () =>
            {
                if (WasapiProcessLoopback.TrySelectProcess(pid) is not { } target)
                    return ProcessLoopbackStatus.TargetUnavailable;
                var result = await new WasapiProcessLoopback().ProbeAsync(target, token).ConfigureAwait(false);
                return result.Status;
            }, token);
            var result = await probe.WaitAsync(TimeSpan.FromSeconds(5), token);
            status = result switch
            {
                ProcessLoopbackStatus.Ready => "ProcessReady",
                ProcessLoopbackStatus.Unsupported => "ProcessUnsupported",
                ProcessLoopbackStatus.Busy => "ProcessBusy",
                ProcessLoopbackStatus.TargetUnavailable => "ProcessTargetUnavailable",
                ProcessLoopbackStatus.Cancelled => "ProcessCancelled",
                _ => "ProcessFailed"
            };
        }
        catch (TimeoutException) { cancellation.Cancel(); status = "ProcessTimeout"; }
        catch (OperationCanceledException) { status = "ProcessCancelled"; }
        catch (Exception) { status = "ProcessFailed"; }
        finally
        {
            processProbeCancellation = null;
            cancellation.Dispose();
        }
        if (!IsDisposed)
        {
            ShowStatus(processStatus, PersonalText(status));
            UpdatePersonalSection();
        }
    }
}
