using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using NAudio.Wave;
using WaveStudio.Audio;
using WaveStudio.Audio.Engine;
using WaveStudio.Audio.Localization;
using WaveStudio.Audio.Soundboard;
using WaveStudio.Desktop;
using WaveStudio.Desktop.Settings;
using Xunit;

namespace WaveStudio.Tests;

// Primeira tela do soundboard (F8-I6). A saída é simulada e os sons são WAVs sintéticos temporários:
// nenhum teste abre um dispositivo físico.
[Collection("MainForm UI")]
public sealed class SoundboardUiTests
{
    [Fact]
    public Task ChosenSoundIsLoadedSavedAndPlaysOnlyOnClick() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        Assert.Equal(8, Pads(panel).Length);
        Assert.All(Pads(panel), pad => Assert.False(pad.Enabled));
        SoundboardPreferences? saved = null;
        panel.PreferencesChanged += value => saved = value;

        dialogs.File = WriteWav(folder, "Aplausos.wav");
        Find<RadioButton>(panel, "Edit3").Checked = true;
        Find<Button>(panel, "ChooseFile").PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad3").Enabled);

        Assert.Equal(3, saved!.Count); // Pads vazios depois do último usado não são gravados.
        Assert.Equal("Aplausos", saved.Pads[2].Name);
        Assert.Equal(dialogs.File, saved.Pads[2].FilePath);
        Assert.Contains("Aplausos", Find<Button>(panel, "Pad3").Text);
        Assert.Empty(backend.Opened);

        Find<Button>(panel, "Pad3").PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened.Count == 1 && backend.Opened[0].Started);
        // -12 dB de volume geral sobre 0,5.
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(.5 * Math.Pow(10, -12 / 20.0), sample, 4));
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad3").Text.Contains(StudioStrings.Get("Soundboard.StatePlaying")));

        Find<Button>(panel, "StopAll").PerformClick();
        backend.Opened[0].Render(480);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));

        Find<Button>(panel, "RemoveFile").PerformClick();
        Assert.False(Find<Button>(panel, "Pad3").Enabled);
        Assert.Null(saved.Pads[2].FilePath);
    });

    [Fact]
    public Task SavedBankLoadsWithoutNotifyingAndEditsReachThePreferences() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        int changes = 0;
        panel.PreferencesChanged += _ => changes++;
        var bank = new SoundboardPreferences([
            new("Sirene", "#102030", SoundboardPlaybackMode.Loop, -6, 2, WriteWav(folder, "a.wav")),
            new("Perdido", "#F0F0F0", SoundboardPlaybackMode.OneShot, 0, null, Path.Combine(folder, "nao-existe.wav"))]);
        panel.LoadPreferences(bank, canSave: true);
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad1").Enabled &&
            Find<Button>(panel, "Pad2").Text.Contains(StudioStrings.Get("Soundboard.StateMissing")));
        Assert.Equal(0, changes);
        Assert.False(Find<Button>(panel, "Pad2").Enabled);
        Assert.Empty(backend.Opened);
        Assert.True(bank.SameAs(panel.CapturePreferences()));
        Assert.Equal(Color.FromArgb(0x10, 0x20, 0x30).ToArgb(), Find<Button>(panel, "Pad1").BackColor.ToArgb());

        Find<TextBox>(panel, "PadName").Text = "  Alarme ";
        Find<ComboBox>(panel, "PadMode").SelectedIndex = (int)SoundboardPlaybackMode.Toggle;
        Find<NumericUpDown>(panel, "PadVolume").Value = -9;
        Find<NumericUpDown>(panel, "PadGroup").Value = 0;
        // Apagar a última letra não pode comer o espaço que o usuário ainda vai completar.
        Find<TextBox>(panel, "PadName").Text = "Alarme 1";
        Find<TextBox>(panel, "PadName").Text = "Alarme ";
        Assert.Equal("Alarme ", Find<TextBox>(panel, "PadName").Text);
        dialogs.Color = Color.Red;
        Find<Button>(panel, "PadColor").PerformClick();

        var edited = panel.CapturePreferences().Pads[0];
        Assert.True(new SoundboardPadPreferences("Alarme", "#FF0000", SoundboardPlaybackMode.Toggle, -9, null,
            bank.Pads[0].FilePath).SameAs(edited));
        Assert.True(bank.Pads[1].SameAs(panel.CapturePreferences().Pads[1]));
        Assert.True(Find<Button>(panel, "Pad1").Enabled); // O som continua carregado.
        Assert.Equal(7, changes);
    });

    [Fact]
    public Task HoldPadPlaysOnlyWhileTheMouseButtonIsDown() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        panel.LoadPreferences(new([new("", "#102030", SoundboardPlaybackMode.Hold, 0, null, WriteWav(folder, "a.wav"))]), canSave: true);
        var pad = Find<Button>(panel, "Pad1");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);

        SendMessage(pad.Handle, 0x0201, 1, 0x00050005);
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened.Count == 1 && backend.Opened[0].Started);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.NotEqual(0, sample));
        SendMessage(pad.Handle, 0x0202, 0, 0x00050005);
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened[0].Render(480)[^1] == 0);
        Assert.Single(backend.Opened);
    });

    [Fact]
    public Task PauseButtonPausesAndResumesTheSelectedPad() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        panel.LoadPreferences(new([new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, WriteWav(folder, "a.wav"))]), canSave: true);
        var pad = Find<Button>(panel, "Pad1");
        var pause = Find<Button>(panel, "PausePad");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        Assert.False(pause.Enabled);

        pad.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => pause.Enabled);
        pause.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => pause.Text == StudioStrings.Get("Soundboard.Resume"));
        Assert.Contains(StudioStrings.Get("Soundboard.StatePaused"), pad.Text);

        backend.Opened[0].Render(480); // Conclui a rampa de pausa antes de retomar.
        pause.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => pause.Text == StudioStrings.Get("Soundboard.Pause"));
        Assert.Contains(StudioStrings.Get("Soundboard.StatePlaying"), pad.Text);
    });

    [Fact]
    public Task FunctionKeysPlayPadsAndEscapeStopsAll() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        panel.LoadPreferences(new([EmptyBankPad(),
            new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, WriteWav(folder, "a.wav"))]), canSave: true);
        var pad = Find<Button>(panel, "Pad2");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);

        Assert.True(Key(panel, Keys.F1)); // Pad vazio: a tecla é consumida e nada toca.
        Assert.True(Key(panel, Keys.F2, repeated: true)); // Repetição automática não dispara.
        Assert.Empty(backend.Opened);
        Assert.True(Key(panel, Keys.F2));
        await PreferencesUiTests.PumpUntilAsync(() => pad.Text.Contains(StudioStrings.Get("Soundboard.StatePlaying")));

        Assert.True(Key(panel, Keys.Escape));
        backend.Opened[0].Render(480);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));

        static bool Key(SoundboardPanel panel, Keys key, bool repeated = false)
        {
            var message = new Message { Msg = 0x0100, LParam = repeated ? 0x40000000 : 0 };
            return (bool)typeof(SoundboardPanel).GetMethod("ProcessCmdKey",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(panel, [message, key])!;
        }
    });

    [Fact]
    public Task ChosenKeyPlaysThePadNeverErasesOthersAndIgnoresTyping() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        string sound = WriteWav(folder, "a.wav");
        panel.LoadPreferences(new([new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, sound)]), canSave: true);
        var pad = Find<Button>(panel, "Pad1");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        var list = Find<ComboBox>(panel, "PadKey");
        Assert.Equal(0, list.SelectedIndex);
        Assert.EndsWith("F1", pad.Text);
        Assert.False(Press(panel, Keys.Q)); // Letra sem pad segue o caminho normal.

        list.SelectedItem = "Q";
        Assert.Equal("Q", panel.CapturePreferences().Pads[0].Shortcut);
        Assert.EndsWith("Q", pad.Text);
        Assert.False(Press(panel, Keys.F1)); // A tecla padrão foi trocada.
        Assert.False(Press(panel, Keys.Control | Keys.Q));
        Assert.False(Press(panel, Keys.Q, Find<TextBox>(panel, "PadName"))); // Digitando o nome.
        Assert.Empty(backend.Opened);
        Assert.True(Press(panel, Keys.Q));
        await PreferencesUiTests.PumpUntilAsync(() => pad.Text.Contains(StudioStrings.Get("Soundboard.StatePlaying")));

        // A mesma tecla em outro pad não apaga a escolha do primeiro, e a tela diz com quem ela está.
        var warning = Find<Label>(panel, "KeyStatus");
        Assert.Equal("", warning.Text);
        Find<RadioButton>(panel, "Edit2").Checked = true;
        list.SelectedItem = "Q";
        Assert.Equal(["Q", "Q"], panel.CapturePreferences().Pads.Select(item => item.Shortcut));
        Assert.Equal(StudioStrings.Format("Soundboard.KeyTaken", "Q", 1), warning.Text);
        Assert.EndsWith("Q", pad.Text);
        list.SelectedIndex = 0; // Volta ao padrão: sem conflito.
        Assert.Equal("", warning.Text);

        // Uma tecla escolhida vence o padrão de outro pad; "Nenhuma" tira a tecla.
        list.SelectedItem = "F1";
        Find<RadioButton>(panel, "Edit1").Checked = true;
        Assert.Equal("", warning.Text); // O pad 1 continua com Q.
        list.SelectedIndex = 0;
        Assert.Equal(StudioStrings.Format("Soundboard.KeyTaken", "F1", 2), warning.Text);
        list.SelectedIndex = 1;
        Assert.Equal("", warning.Text);
        Assert.False(Press(panel, Keys.Q));
        Assert.Equal(2, pad.Text.Split(Environment.NewLine).Length); // Só nome e estado, sem tecla.

        static bool Press(SoundboardPanel panel, Keys key, Control? focus = null)
        {
            var message = new Message { Msg = 0x0100, HWnd = focus?.Handle ?? 0 };
            return (bool)typeof(SoundboardPanel).GetMethod("ProcessCmdKey",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(panel, [message, key])!;
        }
    });

    [Fact]
    public Task CutFieldsReloadTheSoundAreSavedAndResetWhenTheSoundChanges() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        var trim = Find<NumericUpDown>(panel, "PadTrimStart");
        var fade = Find<NumericUpDown>(panel, "PadFadeIn");
        Assert.False(trim.Enabled); // Sem som não há o que cortar.
        dialogs.File = WriteWav(folder, "a.wav"); // 1 s.
        Find<Button>(panel, "ChooseFile").PerformClick();
        var pad = Find<Button>(panel, "Pad1");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        Assert.True(trim.Enabled);

        trim.Value = 2;
        await PreferencesUiTests.PumpUntilAsync(() => pad.Text.Contains(StudioStrings.Get("Soundboard.StateTrimTooLong")));
        Assert.False(pad.Enabled);

        trim.Value = .25m;
        fade.Value = .5m;
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        Assert.Equal(new SoundboardPadCut(250, 0, 500, 0), panel.CapturePreferences().Pads[0].Cut);
        pad.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened.Count == 1 && backend.Opened[0].Started);
        // O começo está dentro da rampa de entrada: bem abaixo do nível cheio (cerca de 0,126).
        Assert.All(backend.Opened[0].Render(64), sample => Assert.InRange(sample, 0, .001));

        dialogs.File = WriteWav(folder, "b.wav");
        Find<Button>(panel, "ChooseFile").PerformClick();
        Assert.Null(panel.CapturePreferences().Pads[0].Cut);
        Assert.Equal(0, trim.Value);
        Assert.Equal(0, fade.Value);
    });

    [Fact]
    public Task NormalizeReloadsTheSoundIsSavedAndStaysWhenTheSoundChanges() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.SelectOutput(Output("saida"));
        var normalize = Find<CheckBox>(panel, "PadNormalize");
        Assert.False(normalize.Enabled); // Sem som não há o que normalizar.
        dialogs.File = WriteWav(folder, "a.wav"); // Tudo em 0,5.
        Find<Button>(panel, "ChooseFile").PerformClick();
        var pad = Find<Button>(panel, "Pad1");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);

        normalize.Checked = true;
        Assert.True(panel.CapturePreferences().Pads[0].Normalize);
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        Assert.Empty(backend.Opened);
        pad.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened.Count == 1 && backend.Opened[0].Started);
        // -1 dBFS (0,891) com o volume geral de -12 dB; sem normalizar seria cerca de 0,126.
        Assert.InRange(backend.Opened[0].Render(2048).Max(), .22f, .227f);

        dialogs.File = WriteWav(folder, "b.wav");
        Find<Button>(panel, "ChooseFile").PerformClick();
        Assert.True(panel.CapturePreferences().Pads[0].Normalize);
        Assert.True(normalize.Checked);
        normalize.Checked = false;
        Assert.False(panel.CapturePreferences().Pads[0].Normalize);
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
    });

    [Fact]
    public Task PitchAndSpeedReloadTheSoundAreSavedAndStayWhenTheSoundChanges() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        var pitch = Find<NumericUpDown>(panel, "PadPitch");
        var speed = Find<NumericUpDown>(panel, "PadSpeed");
        Assert.False(pitch.Enabled); // Sem som não há o que ajustar.
        Assert.False(speed.Enabled);
        Assert.Equal(100, speed.Value);
        dialogs.File = WriteWav(folder, "a.wav");
        Find<Button>(panel, "ChooseFile").PerformClick();
        var pad = Find<Button>(panel, "Pad1");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);

        pitch.Value = 4;
        speed.Value = 150;
        Assert.False(pad.Enabled); // O som antigo sai até o novo ficar pronto.
        Assert.Equal(4, panel.CapturePreferences().Pads[0].Pitch);
        Assert.Equal(150, panel.CapturePreferences().Pads[0].SpeedPercent);
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        Assert.Empty(backend.Opened);

        dialogs.File = WriteWav(folder, "b.wav");
        Find<Button>(panel, "ChooseFile").PerformClick();
        Assert.Equal(4, panel.CapturePreferences().Pads[0].Pitch);
        Assert.Equal(150, speed.Value);
        speed.Value = 100;
        pitch.Value = 0;
        Assert.Null(panel.CapturePreferences().Pads[0].SpeedPercent);
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
    });

    [Fact]
    public Task DuplicateCopiesThePadToTheNextUntouchedOneWithoutTheKey() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        string sound = WriteWav(folder, "a.wav");
        var source = new SoundboardPadPreferences("Sirene", "#102030", SoundboardPlaybackMode.Loop, -6, 2, sound,
            new SoundboardPadCut(0, 0, 10, 0), "Q", normalize: true, pitch: 2, speedPercent: 150);
        // Sem som, mas com nome: a cópia não pode ocupar este pad.
        var reserved = new SoundboardPadPreferences("Reservado", "#2F6FDB", SoundboardPlaybackMode.OneShot, 0, null, null);
        panel.LoadPreferences(new([source, reserved]), canSave: true);
        SoundboardPreferences? saved = null;
        panel.PreferencesChanged += value => saved = value;
        var duplicate = Find<Button>(panel, "DuplicatePad");

        duplicate.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad3").Enabled);

        var pads = saved!.Pads;
        Assert.Equal(3, saved.Count);
        Assert.True(source.SameAs(pads[0]));
        Assert.True(reserved.SameAs(pads[1]));
        Assert.True(new SoundboardPadPreferences("Sirene", "#102030", SoundboardPlaybackMode.Loop, -6, 2, sound,
            new SoundboardPadCut(0, 0, 10, 0), normalize: true, pitch: 2, speedPercent: 150).SameAs(pads[2]));
        Assert.Equal(StudioStrings.Format("Soundboard.EditPad", 3), Find<Label>(panel, "Editing").Text);
        Assert.Equal(StudioStrings.Format("Soundboard.Duplicated", 3), Find<Label>(panel, "Status").Text);
        Assert.Empty(backend.Opened); // Duplicar nunca toca som.

        Find<RadioButton>(panel, "Edit2").Checked = true;
        Assert.False(duplicate.Enabled); // Sem som não há o que duplicar.
    });

    [Fact]
    public Task DuplicateWrapsToTheStartAndExplainsWhenTheBankIsFull() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        var named = new SoundboardPadPreferences("x", "#2F6FDB", SoundboardPlaybackMode.OneShot, 0, null, null);
        panel.LoadPreferences(new([EmptyBankPad(),
            new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null, WriteWav(folder, "a.wav")),
            .. Enumerable.Repeat(named, SoundboardSession.PadCount - 2)]), canSave: true);
        int changes = 0;
        panel.PreferencesChanged += _ => changes++;
        Find<RadioButton>(panel, "Edit2").Checked = true;
        var duplicate = Find<Button>(panel, "DuplicatePad");

        duplicate.PerformClick(); // O único pad intocado fica antes do escolhido.
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad1").Enabled);
        Assert.Equal(1, changes);

        duplicate.PerformClick();
        Assert.Equal(1, changes);
        Assert.Equal(StudioStrings.Get("Soundboard.NoEmptyPad"), Find<Label>(panel, "Status").Text);
        Assert.Empty(backend.Opened);
    });

    [Fact]
    public Task ClearResetsThePadOnlyAfterConfirmationAndKeepsTheFile() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        string sound = WriteWav(folder, "a.wav");
        var pad = new SoundboardPadPreferences("Sirene", "#102030", SoundboardPlaybackMode.Loop, -6, 2, sound,
            new SoundboardPadCut(0, 0, 10, 0), "Q", normalize: true, pitch: 2, speedPercent: 150);
        var other = new SoundboardPadPreferences("Fica", "#2F6FDB", SoundboardPlaybackMode.OneShot, 0, null, sound);
        panel.LoadPreferences(new([pad, other]), canSave: true);
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad1").Enabled && Find<Button>(panel, "Pad2").Enabled);
        SoundboardPreferences? saved = null;
        int changes = 0;
        panel.PreferencesChanged += value => { saved = value; changes++; };
        var clear = Find<Button>(panel, "ClearPad");

        clear.PerformClick(); // Resposta "não": nada muda.
        Assert.Equal(1, Assert.Single(dialogs.ClearAsked));
        Assert.Equal(0, changes);
        Assert.True(Find<Button>(panel, "Pad1").Enabled);

        dialogs.ConfirmClear = true;
        clear.PerformClick();

        Assert.Equal(1, changes);
        Assert.True(EmptyBankPad().SameAs(saved!.Pads[0]));
        Assert.True(other.SameAs(saved.Pads[1]));
        Assert.False(Find<Button>(panel, "Pad1").Enabled);
        Assert.True(Find<Button>(panel, "Pad2").Enabled);
        Assert.Equal("", Find<TextBox>(panel, "PadName").Text);
        Assert.Equal(100, Find<NumericUpDown>(panel, "PadSpeed").Value);
        Assert.Equal(StudioStrings.Format("Soundboard.Cleared", 1), Find<Label>(panel, "Status").Text);
        Assert.False(clear.Enabled); // Pad intocado não tem o que limpar.
        Assert.True(File.Exists(sound));
        Assert.Empty(backend.Opened); // Limpar nunca toca som.

        Find<TextBox>(panel, "PadName").Text = "só nome";
        Assert.True(clear.Enabled);
    });

    [Fact]
    public Task RejectedPathKeepsThePadAndExplains() => OnPanel((panel, backend, dialogs, folder) =>
    {
        dialogs.File = @"\\servidor\sons\a.wav";
        Find<Button>(panel, "ChooseFile").PerformClick();
        Assert.Equal(0, panel.CapturePreferences().Count);
        Assert.Equal(StudioStrings.Get("Soundboard.PathRejected"), Find<Label>(panel, "Status").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task DroppedFilesFillTheTargetAndTheNextEmptyPads() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.LoadPreferences(new([EmptyBankPad(), EmptyBankPad(),
            new("Fixo", "#102030", SoundboardPlaybackMode.OneShot, 0, null, WriteWav(folder, "fixo.wav"))]), canSave: true);
        SoundboardPreferences? saved = null;
        panel.PreferencesChanged += value => saved = value;
        string texto = Path.Combine(folder, "nota.txt");
        File.WriteAllText(texto, "x");

        panel.DropFiles(1, [WriteWav(folder, "Bateria.wav"), texto, WriteWav(folder, "Coro.WAV"), WriteWav(folder, "Vento.wav")]);
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad2").Enabled && Find<Button>(panel, "Pad4").Enabled &&
            Find<Button>(panel, "Pad5").Enabled);

        var pads = saved!.Pads;
        Assert.Equal(5, saved.Count);
        Assert.Equal(["", "Bateria", "Fixo", "Coro", "Vento"], pads.Select(pad => pad.Name));
        Assert.Null(pads[0].FilePath); // Antes do pad de destino nada muda.
        Assert.EndsWith("fixo.wav", pads[2].FilePath); // Pad ocupado é pulado, não substituído.
        Assert.Equal(StudioStrings.Format("Soundboard.EditPad", 2), Find<Label>(panel, "Editing").Text);
        Assert.Empty(backend.Opened); // Soltar arquivos nunca toca som.
    });

    [Fact]
    public Task DroppedMp3LoadsItsPadWithoutPlaying() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        panel.DropFiles(0, [SoundboardMp3Fixture.Write(folder, "Tom.mp3")]);
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad1").Enabled);
        Assert.Equal("Tom", Assert.Single(panel.CapturePreferences().Pads).Name);
        Assert.Empty(backend.Opened);
    });

    [Fact]
    public Task DropBeyondTheLastPadShowsAllPadsAndCountsWhatWasLeft() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        var files = Enumerable.Range(1, 10).Select(index => WriteWav(folder, $"som{index}.wav")).ToArray();
        panel.DropFiles(SoundboardSession.PadCount - 4, files);
        Assert.Equal(SoundboardSession.PadCount, Pads(panel).Length);
        Assert.Equal(StudioStrings.Format("Soundboard.DropIgnored", 6), Find<Label>(panel, "Status").Text);
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, $"Pad{SoundboardSession.PadCount}").Enabled);
        Assert.Equal(SoundboardSession.PadCount, panel.CapturePreferences().Count);
        Assert.Equal("som4", panel.CapturePreferences().Pads[^1].Name);
    });

    [Fact]
    public Task DropWithoutWavExplainsAndChangesNothing() => OnPanel((panel, backend, dialogs, folder) =>
    {
        panel.DropFiles(0, [Path.Combine(folder, "musica.ogg")]);
        Assert.Equal(0, panel.CapturePreferences().Count);
        Assert.Equal(StudioStrings.Get("Soundboard.DropNoWav"), Find<Label>(panel, "Status").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task PadsAcceptOnlyDraggedSoundFiles() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        Assert.All(Pads(panel), pad => Assert.True(pad.AllowDrop && pad.Parent!.AllowDrop));
        Assert.Equal(DragDropEffects.Copy, SoundboardPanel.DropEffect(Files(@"C:\sons\a.txt", @"C:\sons\b.wav")));
        Assert.Equal(DragDropEffects.Copy, SoundboardPanel.DropEffect(Files(@"C:\sons\a.Mp3")));
        Assert.Equal(DragDropEffects.None, SoundboardPanel.DropEffect(Files(@"C:\sons\a.ogg")));
        Assert.Equal(DragDropEffects.None, SoundboardPanel.DropEffect(new DataObject(DataFormats.UnicodeText, "b.wav")));
        Assert.Equal(DragDropEffects.None, SoundboardPanel.DropEffect(null));

        // Pad sem som: o botão está desabilitado, então quem recebe a soltura é a célula do pad.
        var cell = Find<Button>(panel, "Pad2").Parent!;
        var data = Files(WriteWav(folder, "Gongo.wav"));
        var enter = new DragEventArgs(data, 0, 0, 0, DragDropEffects.All, DragDropEffects.None);
        Raise(cell, "OnDragEnter", enter);
        Assert.Equal(DragDropEffects.Copy, enter.Effect);
        Raise(cell, "OnDragDrop", new DragEventArgs(data, 0, 0, 0, DragDropEffects.All, DragDropEffects.Copy));
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad2").Enabled);
        Assert.Equal("Gongo", panel.CapturePreferences().Pads[1].Name);
        Assert.Empty(backend.Opened);

        static void Raise(Control control, string method, DragEventArgs args) =>
            typeof(Control).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(control, [args]);

        static DataObject Files(params string[] paths)
        {
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, paths);
            return data;
        }
    });

    [Fact]
    public Task GlobalKeysAreOffByDefaultAndCoverOnlyPadsThatCanBeTriggered() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        const HotkeyModifiers full = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.NoRepeat;
        var hotkeys = dialogs.Hotkeys;
        panel.SelectOutput(Output("saida"));
        string sound = WriteWav(folder, "a.wav");
        panel.LoadPreferences(new([
            new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, sound),
            new("", "#102030", SoundboardPlaybackMode.Hold, 0, null, sound), // Sem aviso de soltura: fica de fora.
            EmptyBankPad(),
            new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, sound, shortcut: "NumPad5"),
            new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, sound, shortcut: SoundboardPadPreferences.NoKey)]),
            canSave: true);
        var pad = Find<Button>(panel, "Pad1");
        await PreferencesUiTests.PumpUntilAsync(() => pad.Enabled);
        var toggle = Find<CheckBox>(panel, "GlobalKeys");
        var status = Find<Label>(panel, "GlobalKeyStatus");
        Assert.False(toggle.Checked);
        Assert.Empty(hotkeys.Registered);
        SoundboardPreferences? saved = null;
        panel.PreferencesChanged += value => saved = value;

        toggle.Checked = true;
        Assert.True(saved!.GlobalKeys);
        Assert.Equal([0, 1, 4], hotkeys.Registered.Keys.Order());
        Assert.Equal((full, Keys.Back), hotkeys.Registered[0]);
        Assert.Equal((full, Keys.F1), hotkeys.Registered[1]);
        // No teclado numérico o Shift mudaria a tecla.
        Assert.Equal((full & ~HotkeyModifiers.Shift, Keys.NumPad5), hotkeys.Registered[4]);
        Assert.Equal(StudioStrings.Format("Soundboard.GlobalKeysActive", 3), status.Text);
        Assert.Empty(backend.Opened); // Ligar os atalhos não toca som.

        hotkeys.Press(1);
        await PreferencesUiTests.PumpUntilAsync(() => pad.Text.Contains(StudioStrings.Get("Soundboard.StatePlaying")));
        hotkeys.Press(0);
        backend.Opened[0].Render(480);
        Assert.All(backend.Opened[0].Render(64), sample => Assert.Equal(0, sample));

        toggle.Checked = false;
        Assert.False(saved.GlobalKeys);
        Assert.Empty(hotkeys.Registered);
        Assert.Equal("", status.Text);
    });

    [Fact]
    public Task GlobalKeyInUseIsReportedAndFollowsThePadSettings() => OnPanel(async (panel, backend, dialogs, folder) =>
    {
        var hotkeys = dialogs.Hotkeys;
        hotkeys.Taken.Add(Keys.F1);
        panel.LoadPreferences(new([new("", "#102030", SoundboardPlaybackMode.Loop, 0, null, WriteWav(folder, "a.wav"))],
            globalKeys: true), canSave: true);
        var status = Find<Label>(panel, "GlobalKeyStatus");
        Assert.True(Find<CheckBox>(panel, "GlobalKeys").Checked);
        Assert.Equal(StudioStrings.Format("Soundboard.GlobalKeysTaken",
            $"Ctrl+Alt+Shift+F1 ({StudioStrings.Format("Soundboard.PadName", 1)})"), status.Text);
        Assert.Equal([0], hotkeys.Registered.Keys.Order());
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad1").Enabled);

        Find<ComboBox>(panel, "PadKey").SelectedItem = "Q";
        Assert.Equal(Keys.Q, hotkeys.Registered[1].Key);
        Assert.Equal(StudioStrings.Format("Soundboard.GlobalKeysActive", 2), status.Text);

        Find<ComboBox>(panel, "PadMode").SelectedIndex = (int)SoundboardPlaybackMode.Hold;
        Assert.Equal([0], hotkeys.Registered.Keys.Order());

        await panel.StopAsync();
        Assert.True(hotkeys.Disposed);
        Assert.Empty(hotkeys.Registered);
    });

    // Com os atalhos ligados nas preferências, os sons são lidos sem a tela ter sido aberta.
    [Fact]
    public Task SavedGlobalKeysWorkBeforeTheScreenIsOpened() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        var backend = new FakeSoundboardBackend();
        var hotkeys = new FakeHotkeys();
        using var panel = new SoundboardPanel(new SoundboardSession(backend, new TransportActivityGuard()), hotkeys: hotkeys);
        panel.SelectOutput(Output("saida"));
        panel.LoadPreferences(new([new("", "#102030", SoundboardPlaybackMode.OneShot, 0, null,
            WriteWav(directory.Path, "a.wav"))], globalKeys: true), canSave: true);
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad1").Enabled);
        hotkeys.Press(1);
        await PreferencesUiTests.PumpUntilAsync(() => backend.Opened.Count == 1 && backend.Opened[0].Started);
        await panel.StopAsync();
    });

    // Registro real do Windows: uma combinação só tem um dono, e WM_HOTKEY chega como evento.
    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task WindowsHotkeyHasASingleOwnerAndRaisesPressed() => PreferencesUiTests.OnSta(() =>
    {
        const HotkeyModifiers modifiers = HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift |
            HotkeyModifiers.NoRepeat;
        using var first = new SoundboardHotkeys();
        using var second = new SoundboardHotkeys();
        var pressed = new List<int>();
        first.Pressed += pressed.Add;

        Assert.True(first.Register(3, modifiers, Keys.F11));
        Assert.False(second.Register(3, modifiers, Keys.F11));
        SendMessage(first.Handle, 0x0312, 3, 0);
        SendMessage(first.Handle, 0x0312, 9, 0); // Identificador não registrado é ignorado.
        Assert.Equal([3], pressed);

        first.Unregister(3);
        Assert.True(second.Register(3, modifiers, Keys.F11));
        second.Dispose();
        Assert.True(first.Register(3, modifiers, Keys.F11)); // Descartar libera a combinação.
        return Task.CompletedTask;
    });

    // A gravação vem de um teste de microfone com captura simulada.
    [Fact]
    public Task TestRecordingIsSavedToThePadOnlyOnClick() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        var capture = new MicrophoneTestTests.FakeBackend();
        await using var microphone = new MicrophoneTestSession(capture);
        var backend = new FakeSoundboardBackend();
        string? target = null;
        int asked = 0;
        using var panel = new SoundboardPanel(new SoundboardSession(backend, new TransportActivityGuard()),
            new(() => null, _ => null, () => { asked++; return target; }), new FakeHotkeys(),
            new(() => microphone.Latest.CanExport, microphone.ExportRecordingAsync));
        using var host = new Form { ClientSize = new Size(720, 800), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
        panel.LoadPreferences(new(), canSave: true);
        SoundboardPreferences? saved = null;
        panel.PreferencesChanged += value => saved = value;
        var save = Find<Button>(panel, "SaveRecording");
        var status = Find<Label>(panel, "Status");
        Assert.False(save.Enabled); // Sem gravação não há o que salvar.

        await microphone.SelectAsync("entrada", "saida");
        await microphone.RecordAsync();
        var bytes = new byte[4800 * sizeof(float)];
        for (int frame = 0; frame < 4800; frame++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(frame * sizeof(float)), .25f);
        capture.Capture.Receive!(bytes);
        await microphone.StopAsync();
        await PreferencesUiTests.PumpUntilAsync(() => save.Enabled);

        save.PerformClick(); // Escolha cancelada: nada é gravado.
        target = Path.Combine(directory.Path, "Voz.mp3");
        save.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => status.Text == StudioStrings.Get("Soundboard.SaveNeedsWav"));
        Assert.False(File.Exists(target));
        Assert.Null(saved);

        target = Path.Combine(directory.Path, "Voz.wav");
        File.WriteAllText(target, "antigo"); // A confirmação de substituir é do diálogo do Windows.
        Find<RadioButton>(panel, "Edit2").Checked = true;
        save.PerformClick();
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "Pad2").Enabled);

        Assert.Equal(3, asked);
        Assert.Equal(target, saved!.Pads[1].FilePath);
        Assert.Equal("Voz", saved.Pads[1].Name);
        var clip = SoundboardWavReader.ReadFile(target);
        Assert.Equal((4800, 1, 48000), (clip.Frames, clip.Channels, clip.SampleRate));
        Assert.Equal(target, Assert.Single(Directory.GetFiles(directory.Path, "Voz*"))); // Sem temporário esquecido.
        Assert.Empty(backend.Opened); // Salvar nunca toca som.

        await microphone.ClearAsync();
        await PreferencesUiTests.PumpUntilAsync(() => !save.Enabled);
        Assert.Null(await microphone.ExportRecordingAsync());
        await panel.StopAsync();
    });

    private static SoundboardPadPreferences EmptyBankPad() => new("", "#2F6FDB", SoundboardPlaybackMode.OneShot, 0, null, null);

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    public Task ControlsFitTheMinimumWidth(string culture) => PreferencesUiTests.OnSta(async () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture); // Vale só para a thread deste teste.
        await using var session = new SoundboardSession(new FakeSoundboardBackend(), new TransportActivityGuard());
        using var panel = new SoundboardPanel(session, hotkeys: new FakeHotkeys());
        using var host = new Form { ClientSize = new Size(480, 900), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
        // Com os atalhos globais ligados aparece o texto de situação, que também precisa caber.
        panel.LoadPreferences(new([], globalKeys: true), canSave: true);
        var area = panel.RectangleToScreen(panel.ClientRectangle);
        area.Height = int.MaxValue / 2; // A altura rola; só a largura não pode transbordar.
        foreach (var field in PreferencesUiTests.Descendants(panel).Where(item => item is ButtonBase or NumericUpDown or ComboBox or TextBox { Parent: not UpDownBase } or Label))
        {
            var bounds = field.RectangleToScreen(field.ClientRectangle);
            Assert.True(area.Contains(bounds), LayoutOverflowDiagnostics.Message(field.Name + " " + field.Text, field, area, bounds));
        }
        await panel.StopAsync();
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task MainWindowKeepsTheBankUnderMicrophoneAndSavesIt() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        string sound = WriteWav(directory.Path, "Buzina.wav");
        var backend = new FakeSoundboardBackend();
        using (var form = new MainForm(new SettingsStore(directory.FilePath), _ => { },
            microphoneSession: new MicrophoneTestSession(new MicrophoneTestTests.FakeBackend()),
            soundboardSession: new SoundboardSession(backend, new TransportActivityGuard()),
            soundboardDialogs: new(() => sound, _ => null)) { ShowInTaskbar = false, Opacity = 0 })
        {
            form.Show();
            foreach (string key in new[] { "MainForm.MicrophoneTab", "Soundboard.Tab" })
            {
                var page = PreferencesUiTests.Descendants(form).OfType<TabPage>().Single(tab => tab.Text == StudioStrings.Get(key));
                ((TabControl)page.Parent!).SelectedTab = page;
            }
            var panel = PreferencesUiTests.Descendants(form).OfType<SoundboardPanel>().Single();
            // A tela fica bloqueada até as preferências serem carregadas.
            await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "ChooseFile").Enabled);
            Find<Button>(panel, "ChooseFile").PerformClick();
            await PreferencesUiTests.PumpUntilAsync(() => Find<Label>(panel, "SaveStatus").Text == StudioStrings.Get("Soundboard.SettingsSaved"));
            form.Close();
            await PreferencesUiTests.PumpUntilAsync(() => form.IsDisposed);
        }
        var loaded = await new SettingsStore(directory.FilePath).LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(sound, Assert.Single(loaded.Settings.Soundboard.Pads).FilePath);
        Assert.Empty(backend.Opened);
    });

    [Fact]
    [Trait("Category", "WindowsIntegration")]
    public Task MixerShortcutOpensTheSameSoundboardAndFocusesStopAll() => PreferencesUiTests.OnSta(async () =>
    {
        using var directory = new TemporarySettingsDirectory();
        var backend = new FakeSoundboardBackend();
        using var form = new MainForm(new SettingsStore(directory.FilePath), _ => { },
            microphoneSession: new MicrophoneTestSession(new MicrophoneTestTests.FakeBackend()),
            soundboardSession: new SoundboardSession(backend, new TransportActivityGuard())) { ShowInTaskbar = false, Opacity = 0 };
        form.Show();
        await form.StartupTask;
        var panel = Assert.Single(PreferencesUiTests.Descendants(form).OfType<SoundboardPanel>());
        var mixerPage = PreferencesUiTests.Descendants(form).OfType<TabPage>().Single(tab => tab.Text == StudioStrings.Get("Mixer.Tab"));
        ((TabControl)mixerPage.Parent!).SelectedTab = mixerPage;
        await PreferencesUiTests.PumpUntilAsync(() => Find<Button>(panel, "ChooseFile").Enabled);

        Find<Button>(form, "OpenSoundboard").PerformClick();

        var soundboardPage = (TabPage)panel.Parent!;
        var microphoneTabs = (TabControl)soundboardPage.Parent!;
        var microphonePage = (TabPage)microphoneTabs.Parent!;
        Assert.Same(soundboardPage, microphoneTabs.SelectedTab);
        Assert.Same(microphonePage, ((TabControl)microphonePage.Parent!).SelectedTab);
        Assert.Same(panel, Assert.Single(PreferencesUiTests.Descendants(form).OfType<SoundboardPanel>()));
        Assert.Same(Find<Button>(panel, "StopAll"), panel.ActiveControl);
        Assert.Empty(backend.Opened); // Abrir pelo Mixer nunca toca som.
        form.Close();
        await PreferencesUiTests.PumpUntilAsync(() => form.IsDisposed);
    });

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("en-US")]
    [InlineData("es-ES")]
    public Task MixerShortcutFitsTheMinimumWidth(string culture) => PreferencesUiTests.OnSta(async () =>
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture); // Vale só para a thread deste teste.
        using var panel = new ApplicationMixerPanel();
        using var host = new Form { ClientSize = new Size(480, 700), ShowInTaskbar = false, Opacity = 0 };
        host.Controls.Add(panel);
        host.Show();
        var button = Find<Button>(panel, "OpenSoundboard");
        Assert.Equal(StudioStrings.Get("Mixer.OpenSoundboard"), button.Text);
        var area = panel.RectangleToScreen(panel.ClientRectangle);
        var bounds = button.RectangleToScreen(button.ClientRectangle);
        Assert.True(area.Contains(bounds), LayoutOverflowDiagnostics.Message(button.Name, button, area, bounds));
        await panel.StopAsync();
    });

    private sealed class Dialogs
    {
        public string? File;
        public Color? Color;
        public bool ConfirmClear;
        public readonly List<int> ClearAsked = [];
        public readonly FakeHotkeys Hotkeys = new();
    }

    // Registro simulado: nenhum teste de tela pede atalhos ao Windows.
    private sealed class FakeHotkeys : ISoundboardHotkeys
    {
        public readonly Dictionary<int, (HotkeyModifiers Modifiers, Keys Key)> Registered = [];
        public readonly HashSet<Keys> Taken = [];
        public bool Disposed;

        public event Action<int>? Pressed;

        public bool Register(int id, HotkeyModifiers modifiers, Keys key)
        {
            if (Taken.Contains(key)) return false;
            Registered.Add(id, (modifiers, key));
            return true;
        }

        public void Unregister(int id) => Assert.True(Registered.Remove(id));
        public void Press(int id) => Pressed?.Invoke(id);

        public void Dispose()
        {
            Disposed = true;
            Registered.Clear();
        }
    }

    private static Task OnPanel(Func<SoundboardPanel, FakeSoundboardBackend, Dialogs, string, Task> test) =>
        PreferencesUiTests.OnSta(async () =>
        {
            using var directory = new TemporarySettingsDirectory();
            var backend = new FakeSoundboardBackend();
            var dialogs = new Dialogs();
            using var panel = new SoundboardPanel(new SoundboardSession(backend, new TransportActivityGuard()),
                new(() => dialogs.File, _ => dialogs.Color,
                    ConfirmClear: pad => { dialogs.ClearAsked.Add(pad); return dialogs.ConfirmClear; }), dialogs.Hotkeys);
            using var host = new Form { ClientSize = new Size(720, 800), ShowInTaskbar = false, Opacity = 0 };
            host.Controls.Add(panel);
            LayoutBatch.ShowWithSuspendedLayout(host, () => host.Show());
            panel.LoadPreferences(new(), canSave: true);
            try { await test(panel, backend, dialogs, directory.Path); }
            finally { await panel.StopAsync(); }
        });

    private static Button[] Pads(Control panel) => PreferencesUiTests.Descendants(panel).OfType<Button>()
        .Where(button => button.Name.Length > 3 && button.Name.StartsWith("Pad", StringComparison.Ordinal) && char.IsAsciiDigit(button.Name[3])).ToArray();
    private static T Find<T>(Control panel, string name) where T : Control =>
        PreferencesUiTests.Descendants(panel).OfType<T>().Single(control => control.Name == name);
    private static DeviceSnapshot Output(string id) =>
        new(id, "Fone", EndpointDirection.Playback, EndpointState.Active, true, false, null, null);

    private static string WriteWav(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        for (int frame = 0; frame < 48000; frame++) writer.WriteSample(.5f);
        return path;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
