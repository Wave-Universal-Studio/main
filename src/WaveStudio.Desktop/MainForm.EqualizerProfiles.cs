using WaveStudio.Desktop.Settings;

namespace WaveStudio.Desktop;

internal sealed partial class MainForm
{
    private readonly System.Windows.Forms.Timer equalizerSaveTimer = new() { Interval = 500 };
    private bool equalizerSavePending;

    private void InitializeEqualizerProfiles()
    {
        microphoneTest.BeginEqualizerLoad();
        soundboard.BeginLoad();
        surround.BeginLoad();
        microphoneTest.Equalizer.PreferencesChanged += (values, preview, saveNow) =>
        {
            if (stopping || !settingsLoaded || recoveringPreferences) return;
            if (!settings.Equalizer.SameAs(values) || !settings.EqualizerPreview.SameAs(preview))
            {
                settings = settings with { Equalizer = values, EqualizerPreview = preview };
                equalizerSavePending = true;
            }
            ApplyPersonalPlaybackSettings();
            ScheduleEqualizerSave(saveNow);
        };
        microphoneTest.AdvancedPreferencesChanged += effects =>
        {
            if (stopping || !settingsLoaded || recoveringPreferences) return;
            if (!settings.AdvancedEffects.SameAs(effects))
            {
                settings = settings with { AdvancedEffects = effects };
                equalizerSavePending = true;
            }
            ApplyPersonalPlaybackSettings();
            ScheduleEqualizerSave(saveNow: false);
        };
        microphoneTest.VoiceChainPreferencesChanged += voice =>
        {
            if (stopping || !settingsLoaded || recoveringPreferences) return;
            if (!settings.MicrophoneVoiceChain.SameAs(voice))
            {
                settings = settings with { MicrophoneVoiceChain = voice };
                equalizerSavePending = true;
            }
            ScheduleEqualizerSave(saveNow: false);
        };
        soundboard.PreferencesChanged += bank =>
        {
            if (stopping || !settingsLoaded || recoveringPreferences) return;
            settings = settings with { Soundboard = bank };
            equalizerSavePending = true;
            ScheduleEqualizerSave(saveNow: false);
        };
        surround.PreferencesChanged += values =>
        {
            if (stopping || !settingsLoaded || recoveringPreferences) return;
            if (SurroundPreferences.SameAs(settings.Surround, values)) return;
            settings = settings with { Surround = values };
            equalizerSavePending = true;
            ScheduleEqualizerSave(saveNow: false);
        };
        equalizerSaveTimer.Tick += (_, _) => FlushEqualizerPreferences();
    }

    private void ScheduleEqualizerSave(bool saveNow)
    {
        equalizerSaveTimer.Stop();
        if (!store.CanSave)
        {
            microphoneTest.Equalizer.SetSaveStatus(StudioStrings.Get("MainForm.EqualizerProfiles.ArquivoProtegidoEstesAjustesNao"));
            microphoneTest.SetAdvancedSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            microphoneTest.SetVoiceChainSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            soundboard.SetSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            surround.SetSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            return;
        }

        if (!equalizerSavePending) return;
        string pending = StudioStrings.Get("MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento");
        microphoneTest.Equalizer.SetSaveStatus(pending);
        microphoneTest.SetAdvancedSaveStatus(pending);
        microphoneTest.SetVoiceChainSaveStatus(pending);
        soundboard.SetSaveStatus(pending);
        surround.SetSaveStatus(pending);
        if (microphoneTest.Equalizer.IsAdjusting) return;
        if (saveNow) FlushEqualizerPreferences();
        else equalizerSaveTimer.Start();
    }
    private void LoadEqualizerPreferences()
    {
        equalizerSaveTimer.Stop(); equalizerSavePending = false;
        microphoneTest.Equalizer.LoadPreferences(settings.Equalizer, store.CanSave, settings.EqualizerPreview);
        microphoneTest.LoadAdvancedPreferences(settings.AdvancedEffects, store.CanSave);
        microphoneTest.LoadVoiceChainPreferences(settings.MicrophoneVoiceChain, store.CanSave);
        soundboard.LoadPreferences(settings.Soundboard, store.CanSave);
        surround.LoadPreferences(settings.Surround, store.CanSave);
        ApplyPersonalPlaybackSettings();
    }

    private void ApplyPersonalPlaybackSettings()
    {
        var graphic = settings.EqualizerPreview.Mode == WaveStudio.Audio.Dsp.GraphicEqualizerMode.Advanced
            ? settings.EqualizerPreview.Advanced : settings.Equalizer;
        routeReadiness.SetPersonalEffects(graphic.Current.ToDsp(), settings.AdvancedEffects.ToDsp());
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
        if (microphoneTest.CaptureAdvancedPreferences() is { } effects && !settings.AdvancedEffects.SameAs(effects))
        {
            settings = settings with { AdvancedEffects = effects };
            equalizerSavePending = true;
        }
        if (microphoneTest.CaptureVoiceChainPreferences() is { } voice && !settings.MicrophoneVoiceChain.SameAs(voice))
        {
            settings = settings with { MicrophoneVoiceChain = voice };
            equalizerSavePending = true;
        }
        if (surround.TryCapturePreferences(out var positions) && !SurroundPreferences.SameAs(settings.Surround, positions))
        {
            settings = settings with { Surround = positions };
            equalizerSavePending = true;
        }
        if (!equalizerSavePending) return;
        if (!store.CanSave)
        {
            microphoneTest.Equalizer.SetSaveStatus(StudioStrings.Get("MainForm.EqualizerProfiles.NaoFoiPossivelSalvarO"));
            microphoneTest.SetAdvancedSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            microphoneTest.SetVoiceChainSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            soundboard.SetSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            surround.SetSaveStatus(StudioStrings.Get("EqualizerPreviewPanel.ArquivoProtegidoAjustesDestaAbertura"));
            return;
        }
        equalizerSavePending = false;
        QueueSettingsSave();
    }
    private void ShowEqualizerSaveResult(bool success, string message)
    {
        if (!success) equalizerSavePending = true; // Mantém o estado mais recente em memória disponível para nova tentativa explícita ou gravação no encerramento.
        microphoneTest.Equalizer.SetWritable(store.CanSave && !recoveringPreferences);
        if (!success)
        {
            string failure = StudioStrings.Get("MainForm.EqualizerProfiles.NaoFoiPossivelSalvar") + message;
            microphoneTest.Equalizer.SetSaveStatus(failure);
            microphoneTest.SetAdvancedSaveStatus(failure);
            microphoneTest.SetVoiceChainSaveStatus(failure);
            soundboard.SetSaveStatus(failure);
            surround.SetSaveStatus(failure);
            return;
        }

        bool pending = equalizerSavePending || settingsSaveRequested;
        microphoneTest.Equalizer.SetSaveStatus(StudioStrings.Get(pending
            ? "MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento"
            : "MainForm.EqualizerProfiles.AjustesSalvosNesteComputadorPerfis"));
        microphoneTest.SetAdvancedSaveStatus(StudioStrings.Get(pending
            ? "MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento" : "AdvancedPreview.SettingsSaved"));
        microphoneTest.SetVoiceChainSaveStatus(StudioStrings.Get(pending
            ? "MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento" : "MicrophoneVoiceChain.SettingsSaved"));
        soundboard.SetSaveStatus(StudioStrings.Get(pending
            ? "MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento" : "Soundboard.SettingsSaved"));
        surround.SetSaveStatus(StudioStrings.Get(pending
            ? "MainForm.EqualizerProfiles.AlteracoesAguardandoSalvamento" : "Surround.SettingsSaved"));
    }
}
