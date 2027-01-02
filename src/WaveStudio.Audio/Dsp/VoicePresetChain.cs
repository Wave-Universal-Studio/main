namespace WaveStudio.Audio.Dsp;

// Presets de efeito de voz (F9-I7). Off é o padrão (valor zero do enum).
public enum VoiceEffectPreset
{
    Off,
    Robot,
    Radio,
    Telephone,
    Megaphone
}

// Receita fixa de um preset: os ajustes de cada estágio da cadeia. Estágio que o preset não usa
// fica com os ajustes Off e não é criado pela cadeia.
public sealed class VoicePresetRecipe
{
    private static readonly VoicePresetRecipe OffRecipe = new(VoiceEffectPreset.Off,
        BandFilterSettings.Off, MicrophoneSaturationSettings.Off, RingModulatorSettings.Off);

    // Robô: só o modulador em anel, com portadora grave de 50 Hz e mix total.
    private static readonly VoicePresetRecipe RobotRecipe = new(VoiceEffectPreset.Robot,
        BandFilterSettings.Off, MicrophoneSaturationSettings.Off, new RingModulatorSettings(true, 50, 1));

    // Rádio: faixa de 400 Hz a 4 kHz com saturação moderada.
    private static readonly VoicePresetRecipe RadioRecipe = new(VoiceEffectPreset.Radio,
        new BandFilterSettings(true, 400, 4000, 1),
        new MicrophoneSaturationSettings(true, driveDb: 9, intensity: .5, mix: 1),
        RingModulatorSettings.Off);

    // Telefone: faixa clássica de 300 Hz a 3,4 kHz com saturação leve.
    private static readonly VoicePresetRecipe TelephoneRecipe = new(VoiceEffectPreset.Telephone,
        new BandFilterSettings(true, 300, 3400, 1),
        new MicrophoneSaturationSettings(true, driveDb: 6, intensity: .3, mix: 1),
        RingModulatorSettings.Off);

    // Megafone: faixa estreita de 700 Hz a 2,8 kHz com saturação forte e saída 3 dB abaixo.
    private static readonly VoicePresetRecipe MegaphoneRecipe = new(VoiceEffectPreset.Megaphone,
        new BandFilterSettings(true, 700, 2800, 1),
        new MicrophoneSaturationSettings(true, driveDb: 18, outputDb: -3, intensity: 1, mix: 1),
        RingModulatorSettings.Off);

    public VoiceEffectPreset Preset { get; }

    // Primeiro estágio: filtro de faixa (VoiceBandFilter).
    public BandFilterSettings BandFilter { get; }

    // Segundo estágio: a saturação tanh com sobreamostragem 2x da dinâmica do microfone.
    public MicrophoneSaturationSettings Saturation { get; }

    // Terceiro estágio: modulador em anel (VoiceRingModulator).
    public RingModulatorSettings RingModulator { get; }

    public bool IsActive => BandFilter.IsActive || Saturation.IsActive || RingModulator.IsActive;

    private VoicePresetRecipe(VoiceEffectPreset preset, BandFilterSettings bandFilter,
        MicrophoneSaturationSettings saturation, RingModulatorSettings ringModulator)
    {
        Preset = preset;
        BandFilter = bandFilter;
        Saturation = saturation;
        RingModulator = ringModulator;
    }

    public static VoicePresetRecipe For(VoiceEffectPreset preset) => preset switch
    {
        VoiceEffectPreset.Off => OffRecipe,
        VoiceEffectPreset.Robot => RobotRecipe,
        VoiceEffectPreset.Radio => RadioRecipe,
        VoiceEffectPreset.Telephone => TelephoneRecipe,
        VoiceEffectPreset.Megaphone => MegaphoneRecipe,
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };
}

// Cadeia de um preset de voz: filtro de faixa, saturação e modulador em anel, nesta ordem, só
// com os estágios que a receita usa, e um teto digital de ±1 (0 dBFS) no fim. O filtro de faixa
// pode passar do pico da entrada e o modulador em anel não atenua uma entrada acima de 1, então o
// teto é o que garante que um preset ativo nunca entrega amostra acima de ±1; as amostras
// limitadas são contadas em CeilingLimitedSamples. Amostras inválidas (NaN, infinito ou fora de
// ±1e12) viram silêncio antes dos estágios, mesmo com o preset Off; com Off, as amostras válidas
// passam bit a bit intactas e o teto não é aplicado. Os estágios são criados só no construtor
// (o Process não cria objetos). Processa só PCM em memória: não abre dispositivo, rota nem
// arquivo. Entra como etapa da cadeia de voz do teste de microfone (MicrophoneVoiceChain).
public sealed class VoicePresetChain
{
    public const float Ceiling = 1f;

    private readonly int channels;
    private readonly bool active;
    private readonly VoiceBandFilter? bandFilter;
    private readonly MicrophoneDynamicsSaturation? saturation;
    private readonly VoiceRingModulator? ringModulator;

    public VoiceEffectPreset Preset { get; }

    // Amostras levadas ao teto desde a criação ou o último Reset.
    public long CeilingLimitedSamples { get; private set; }

    public VoicePresetChain(int sampleRate, int channels, VoiceEffectPreset preset)
    {
        VoicePresetRecipe recipe = VoicePresetRecipe.For(preset);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.channels = channels;
        Preset = preset;
        active = recipe.IsActive;
        if (recipe.BandFilter.IsActive) bandFilter = new VoiceBandFilter(sampleRate, channels, recipe.BandFilter);
        if (recipe.Saturation.IsActive) saturation = new MicrophoneDynamicsSaturation(sampleRate, channels, recipe.Saturation);
        if (recipe.RingModulator.IsActive) ringModulator = new VoiceRingModulator(sampleRate, channels, recipe.RingModulator);
    }

    public void Process(Span<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));

        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (!PreviewDsp.IsValidSample(sample)) sample = 0;
        }
        if (!active) return;

        bandFilter?.Process(interleaved);
        saturation?.Process(interleaved);
        ringModulator?.Process(interleaved);

        long limited = 0;
        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (sample > Ceiling) { sample = Ceiling; limited++; }
            else if (sample < -Ceiling) { sample = -Ceiling; limited++; }
        }
        CeilingLimitedSamples += limited;
    }

    // Zera os estados de todos os estágios e a contagem do teto, como numa cadeia recém-criada.
    public void Reset()
    {
        bandFilter?.Reset();
        saturation?.Reset();
        ringModulator?.Reset();
        CeilingLimitedSamples = 0;
    }
}
