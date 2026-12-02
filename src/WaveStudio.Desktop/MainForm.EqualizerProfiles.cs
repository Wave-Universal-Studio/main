using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

internal sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer equalizerSaveTimer = new() { Interval = 500 };
    private bool equalizerSavePending;

    private void InitializeEqualizerProfiles()
    {
        microphoneTest.Equalizer.BeginLoad();
        microphoneTest.Equalizer.PreferencesChanged += (values, preview, saveNow) =>
        {
            if (stopping || !settingsLoaded || recoveringPreferences) return;
            if (!settings.Equalizer.SameAs(values) || !settings.EqualizerPreview.SameAs(preview))
            {
                settings = settings with { Equalizer = values, EqualizerPreview = preview };
                equalizerSavePending = true;
            }
            equalizerSaveTimer.Stop();
            if (!store.CanSave)
            {
                microphoneTest.Equalizer.SetSaveStatus(StudioStrings.Get("MainForm.EqualizerProfiles.ArquivoProtegidoEstesAjustesNao"));
                return;
            }
            if (!equalizerSavePending) return;
            microphoneTest.Equalizer.SetSaveStatus(StudioStrings.Get("MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento"));
            if (microphoneTest.Equalizer.IsAdjusting) return;
            if (saveNow) FlushEqualizerPreferences();
            else equalizerSaveTimer.Start();
        };
        equalizerSaveTimer.Tick += (_, _) => FlushEqualizerPreferences();
    }
    private void LoadEqualizerPreferences()
    {
        equalizerSaveTimer.Stop(); equalizerSavePending = false;
        microphoneTest.Equalizer.LoadPreferences(settings.Equalizer, store.CanSave, settings.EqualizerPreview);
    }
    private void FlushEqualizerPreferences()
    {
        equalizerSaveTimer.Stop();
        if (!settingsLoaded) return;
        if (microphoneTest.Equalizer.CapturePreferences() is { } current &&
            (!settings.Equalizer.SameAs(current.Basic) || !settings.EqualizerPreview.SameAs(current.Preview)))
        {
            settings = settings with { Equalizer = current.Basic, EqualizerPreview = current.Preview };
            equalizerSavePending = true;
        }
        if (!equalizerSavePending) return;
        if (!store.CanSave)
        {
            microphoneTest.Equalizer.SetSaveStatus(StudioStrings.Get("MainForm.EqualizerProfiles.NaoFoiPossivelSalvarO"));
            return;
        }
        equalizerSavePending = false;
        QueueSettingsSave();
    }
    private void ShowEqualizerSaveResult(bool success, string message)
    {
        if (!success) equalizerSavePending = true; // Mantém o estado mais recente em memória disponível para nova tentativa explícita ou gravação no encerramento.
        microphoneTest.Equalizer.SetWritable(store.CanSave && !recoveringPreferences);
        microphoneTest.Equalizer.SetSaveStatus(success
            ? equalizerSavePending || settingsSaveRequested ? StudioStrings.Get("MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento") : StudioStrings.Get("MainForm.EqualizerProfiles.AjustesSalvosNesteComputadorPerfis")
            : StudioStrings.Get("MainForm.EqualizerProfiles.NaoFoiPossivelSalvar") + message);
    }
}
