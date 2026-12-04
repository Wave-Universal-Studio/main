using WaveStudio.Audio;
using WaveStudio.Audio.Engine;

namespace WaveStudio.Desktop;

internal sealed partial class ExternalRouteReadinessPanel
{
    internal delegate Task<NativeBusReadiness> PersonalRouteProbe(NativeBusRouteRequest route, Func<long, bool> isCurrent,
        TimeSpan maximumDuration, CancellationToken cancellation, bool allowPreparation);

    private readonly PersonalRouteProbe personalProbe;
    private readonly Label personalStatusLabel = NewLabel(PersonalText("Status"));
    private readonly Button checkPersonal = NewPersonalButton("Check");
    private readonly Button preparePersonal = NewPersonalButton("Prepare");
    private readonly Button cancelPersonal = NewPersonalButton("Cancel");
    private CancellationTokenSource? personalRequest;
    private Task personalOperation = Task.CompletedTask;
    private NativeBusReadinessStatus? personalStatus;
    private bool personalSelectionConfirmed;
    private bool personalPreparing;
    private bool personalQuarantined;
    private TableLayoutPanel? personalSection;
    private bool personalExtrasBuilt;

    private Control BuildPersonalSection()
    {
        var section = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Top };
        section.ColumnStyles.Add(new(SizeType.Percent, 100));
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        actions.Controls.AddRange([checkPersonal, preparePersonal, cancelPersonal]);
        section.Controls.Add(personalStatusLabel, 0, 0);
        section.Controls.Add(actions, 0, 1);
        personalSection = section;
        checkPersonal.Click += (_, _) => BeginPersonalCheck(prepare: false);
        preparePersonal.Click += (_, _) => BeginPersonalCheck(prepare: true);
        cancelPersonal.Click += (_, _) => CancelPersonalCheck();
        return section;
    }

    // A reprodução Personal e a sonda por processo somam cerca de 22 controles. Criá-los junto com cada
    // MainForm encarecia a abertura em 25–50% no runner Windows lento (PR #30), embora só sirvam na aba
    // Roteamento. Por isso entram no layout uma única vez, na primeira ativação dessa aba, já com o estado atual.
    private void EnsurePersonalExtras()
    {
        if (personalExtrasBuilt || personalSection is null || IsDisposed) return;
        personalSection.SuspendLayout();
        personalSection.Controls.Add(BuildPersonalPlayback(), 0, 2);
        personalSection.Controls.Add(BuildProcessProbe(), 0, 3);
        personalExtrasBuilt = true;
        personalSection.ResumeLayout(true);
        UpdatePersonalPlayback();
        UpdateProcessProbe();
    }

    private bool CanCheckPersonal => active && !stopped && personalSelectionConfirmed &&
        personalRequest is null && liveCancellation is null && processProbeCancellation is null && !personalQuarantined;

    private void InvalidatePersonalSelection(bool stopPlayback = true)
    {
        // O backend valida a revisão em outra thread. A geração de entrega vem do interlock do motor.
        Interlocked.Increment(ref generation);
        personalSelectionConfirmed = false;
        personalStatus = null;
        if (stopPlayback) StopPersonalPlayback();
        CancelProcessProbe();
        CancelPersonalCheck();
    }

    private void CancelPersonalCheck()
    {
        personalRequest?.Cancel();
        UpdatePersonalSection();
    }

    private void BeginPersonalCheck(bool prepare)
    {
        if (!CanCheckPersonal || selection is not { BrowserRender: { } cableRender, BrowserCapture: { } cableCapture, Headset: { } headset })
            return;

        var route = new NativeBusRouteRequest(TransportActivityGuard.Shared.AllocateOwnedBusGeneration(),
            cableRender, cableCapture, headset);
        personalPreparing = prepare;
        personalStatus = null;
        var cancel = new CancellationTokenSource();
        personalRequest = cancel;
        UpdatePersonalSection();
        personalOperation = RunPersonalCheckAsync(route, generation, cancel, prepare);
    }

    private async Task RunPersonalCheckAsync(NativeBusRouteRequest route, long revision,
        CancellationTokenSource cancel, bool prepare)
    {
        bool IsCurrent(long engineGeneration) => engineGeneration == route.Generation &&
            Volatile.Read(ref generation) == revision;

        try
        {
            var result = await personalProbe(route, IsCurrent, TimeSpan.FromSeconds(5), cancel.Token, prepare);
            if (result.Completion is { } outstanding)
            {
                Publish(result);
                result = await outstanding;
            }
            if (cancel.IsCancellationRequested && result.Status is NativeBusReadinessStatus.Compatible or NativeBusReadinessStatus.Prepared)
                result = result with { Status = NativeBusReadinessStatus.Canceled };
            Publish(result);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Publish(new(route.Generation, NativeBusReadinessStatus.Canceled));
        }
        catch (Exception)
        {
            Publish(new(route.Generation, NativeBusReadinessStatus.PreparationFailed));
        }
        finally
        {
            personalRequest = null;
            cancel.Dispose();
            UpdatePersonalSection();
        }

        void Publish(NativeBusReadiness result)
        {
            // A quarentena pertence ao interlock, mesmo quando a seleção original já saiu da tela.
            if (result.Status == NativeBusReadinessStatus.CleanupUncertain)
                personalQuarantined = true;
            if (IsCurrent(result.Generation))
                personalStatus = result.Status;
            UpdatePersonalSection();
        }
    }

    private void UpdatePersonalSection()
    {
        if (IsDisposed) return;
        checkPersonal.Enabled = preparePersonal.Enabled = CanCheckPersonal;
        cancelPersonal.Enabled = active && !stopped && personalRequest is { IsCancellationRequested: false };

        string key = personalQuarantined ? nameof(NativeBusReadinessStatus.CleanupUncertain) :
            personalStatus is { } result ? result.ToString() :
            personalRequest is { IsCancellationRequested: true } ? "Canceling" :
            personalRequest is not null ? (personalPreparing ? "Preparing" : "Checking") :
            selection.Mode != RouteMode.Single ? "SingleOnly" :
            personalSelectionConfirmed ? "ReadyToCheck" : "SelectCable";
        ShowStatus(personalStatusLabel, PersonalText(key));
        UpdatePersonalPlayback();
        UpdateProcessProbe();
    }

    private static Button NewPersonalButton(string key) => new()
        { AutoSize = true, Text = PersonalText(key), AccessibleName = PersonalText(key) };

    private static string PersonalText(string key) => StudioStrings.Get("PersonalReadiness." + key);
}
