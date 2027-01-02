using System.Text.Json.Serialization;
using WaveStudio.Audio.Soundboard;

namespace WaveStudio.Desktop.Settings;

// Banco de pads do soundboard persistido nas preferências (esquema 8). Só guarda a configuração
// de cada pad: nome, cor, modo, volume, grupo exclusivo e caminho do arquivo. O arquivo de som
// nunca é aberto, lido, copiado ou alterado aqui; o PCM não entra nas preferências. Na primeira
// abertura e na migração o banco começa vazio, então nada é reproduzido nem carregado.
internal sealed class SoundboardPreferences
{
    public const int MaximumPads = 64;
    private readonly SoundboardPadPreferences[] pads;

    // Cópia defensiva: quem montou o banco não altera um array já validado.
    public SoundboardPadPreferences[] Pads => pads.ToArray();
    // Atalhos globais (F8-I15), desligados por padrão; como nos demais campos opcionais, só é gravado quando ligado.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool GlobalKeys { get; }
    internal int Count => pads.Length;

    internal SoundboardPreferences() : this([]) { }

    [JsonConstructor]
    public SoundboardPreferences(SoundboardPadPreferences[] pads, bool globalKeys = false)
    {
        if (pads is null || pads.Length > MaximumPads || pads.Any(pad => pad is null))
            throw SoundboardPadPreferences.Invalid();
        this.pads = pads.ToArray();
        GlobalKeys = globalKeys;
    }

    internal bool SameAs(SoundboardPreferences other) =>
        GlobalKeys == other.GlobalKeys && pads.Length == other.pads.Length && pads.Zip(other.pads).All(pair => pair.First.SameAs(pair.Second));

    // Pad que responde à tecla (F8-I12), ou -1. A escolha explícita vence o padrão F1–F12; se dois pads
    // escolherem a mesma tecla, vale o de menor número. Nenhuma escolha apaga a de outro pad.
    internal static int PadForKey(IReadOnlyList<SoundboardPadPreferences> pads, string key)
    {
        for (int index = 0; index < pads.Count; index++)
            if (pads[index].Shortcut == key) return index;
        for (int index = 0; index < SoundboardPadPreferences.DefaultKeys; index++)
            if (DefaultKey(index) == key && (index >= pads.Count || pads[index].Shortcut is null)) return index;
        return -1;
    }

    // Tecla que o pad deveria ter: a escolhida ou o padrão; nulo quando nenhuma.
    internal static string? WantedKey(IReadOnlyList<SoundboardPadPreferences> pads, int index)
    {
        string? key = pads[index].Shortcut ?? DefaultKey(index);
        return key == SoundboardPadPreferences.NoKey ? null : key;
    }

    // Tecla que de fato toca o pad, ou nulo quando nenhuma o toca.
    internal static string? KeyOf(IReadOnlyList<SoundboardPadPreferences> pads, int index) =>
        WantedKey(pads, index) is { } key && PadForKey(pads, key) == index ? key : null;

    private static string? DefaultKey(int index) => index < SoundboardPadPreferences.DefaultKeys ? $"F{index + 1}" : null;
}

// Um pad do banco. Todos os campos são gravados e nenhum pode faltar na leitura (nulo é gravado
// explicitamente para pad sem arquivo ou sem grupo). Volume e grupo seguem as faixas de
// SoundboardPad: volume só atenua (-60 a 0 dB) e grupo vai de 1 a 64.
internal sealed class SoundboardPadPreferences
{
    public const int MaximumNameLength = 64;
    public const int MaximumPathLength = 1024;
    // Sem escolha, F1 a F12 tocam os pads 1 a 12.
    public const int DefaultKeys = 12;
    // Valor gravado quando o usuário tira a tecla de um pad.
    public const string NoKey = "None";
    // Teclas aceitas, sem modificadores, na ordem da lista da tela. Os nomes são os de System.Windows.Forms.Keys.
    public static IReadOnlyList<string> Keys { get; } = Array.AsReadOnly<string>([
        .. Enumerable.Range(1, DefaultKeys).Select(number => $"F{number}"),
        .. Enumerable.Range(0, 10).Select(number => $"D{number}"),
        .. Enumerable.Range(0, 10).Select(number => $"NumPad{number}"),
        .. Enumerable.Range('A', 26).Select(letter => ((char)letter).ToString())]);

    public string Name { get; }
    // Cor no formato canônico #RRGGBB, com dígitos hexadecimais maiúsculos.
    public string Color { get; }
    public SoundboardPlaybackMode Mode { get; }
    public double VolumeDb { get; }
    public int? ExclusiveGroup { get; }
    // Caminho absoluto local do som escolhido pelo usuário; nulo significa pad vazio.
    public string? FilePath { get; }
    // Corte e fades (F8-I11). Nulo significa o som inteiro, e então o campo nem é gravado: bancos
    // anteriores continuam abrindo e um pad sem corte é gravado exatamente como antes.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SoundboardPadCut? Cut { get; }
    // Tecla escolhida para o pad (F8-I12). Nulo é o padrão (F1–F12 nos pads 1–12) e, como o corte, não é
    // gravado; NoKey deixa o pad sem tecla. Vale só com o foco na tela do soundboard.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Shortcut { get; }
    // Normalizar o pico do som do pad a -1 dBFS, só na memória. Falso é o padrão e, como o corte e a
    // tecla, não é gravado. É uma escolha do pad: continua ligada ao trocar o som.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Normalize { get; }
    // Tom em semitons, sem mudar a duração (F8-I18). Zero é o padrão e não é gravado.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Pitch { get; }
    // Velocidade em percentual, que muda duração e tom juntos (F8-I18). Nulo é 100% e não é gravado.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SpeedPercent { get; }

    [JsonConstructor]
    public SoundboardPadPreferences(string name, string color, SoundboardPlaybackMode mode, double volumeDb,
        int? exclusiveGroup, string? filePath, SoundboardPadCut? cut = null, string? shortcut = null, bool normalize = false,
        int pitch = 0, int? speedPercent = null)
    {
        if (!IsValidName(name) || !IsValidColor(color) || !Enum.IsDefined(mode) ||
            !double.IsFinite(volumeDb) || volumeDb < SoundboardPad.MinimumVolumeDb || volumeDb > 0 ||
            exclusiveGroup is < 1 or > SoundboardPad.MaximumExclusiveGroup ||
            filePath is not null && !IsValidFilePath(filePath) ||
            shortcut is not null && shortcut != NoKey && !Keys.Contains(shortcut) ||
            pitch is < -SoundboardClipEditing.MaximumPitchSemitones or > SoundboardClipEditing.MaximumPitchSemitones ||
            speedPercent is < SoundboardClipEditing.MinimumSpeedPercent or > SoundboardClipEditing.MaximumSpeedPercent)
            throw Invalid();

        Name = name;
        Color = color;
        Mode = mode;
        VolumeDb = volumeDb;
        ExclusiveGroup = exclusiveGroup;
        FilePath = filePath;
        Cut = cut is { IsNeutral: true } ? null : cut;
        Shortcut = shortcut;
        Normalize = normalize;
        Pitch = pitch;
        SpeedPercent = speedPercent == 100 ? null : speedPercent;
    }

    // Monta o pad do motor a partir de um som já decodificado por quem leu o arquivo.
    // Nenhum I/O acontece aqui; o pad do motor revalida volume e grupo.
    internal SoundboardPad ToPad(SoundboardClip clip) => new(clip, Mode, VolumeDb, ExclusiveGroup);

    internal bool SameAs(SoundboardPadPreferences other) =>
        string.Equals(Name, other.Name, StringComparison.Ordinal) &&
        string.Equals(Color, other.Color, StringComparison.Ordinal) && Mode == other.Mode &&
        VolumeDb == other.VolumeDb && ExclusiveGroup == other.ExclusiveGroup &&
        string.Equals(FilePath, other.FilePath, StringComparison.Ordinal) && Equals(Cut, other.Cut) &&
        string.Equals(Shortcut, other.Shortcut, StringComparison.Ordinal) && Normalize == other.Normalize &&
        Pitch == other.Pitch && SpeedPercent == other.SpeedPercent;

    internal static InvalidDataException Invalid() => new(StudioStrings.Get("StudioSettings.InvalidSoundboard"));

    // Nome livre do usuário (pode ser vazio): sem caracteres de controle nem espaços nas pontas.
    private static bool IsValidName(string? name) =>
        name is not null && name.Length <= MaximumNameLength && !name.Any(char.IsControl) &&
        string.Equals(name, name.Trim(), StringComparison.Ordinal);

    private static bool IsValidColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigitUpper);

    // Só caminhos locais absolutos e já na forma canônica (a mesma que Path.GetFullPath devolve, sem
    // tocar o disco). Caminhos de rede, de dispositivo (\\?\, \\.\) e fluxos alternativos (":" fora da
    // unidade) são recusados. A existência do arquivo não é conferida: o som pode estar em um disco
    // removível, e quem carregar o pad lê o arquivo somente para leitura e trata a falha.
    private static bool IsValidFilePath(string path)
    {
        if (path.Length is < 3 or > MaximumPathLength || path.Any(char.IsControl) ||
            path.IndexOfAny(['"', '<', '>', '|', '*', '?']) >= 0 || path.IndexOf(':', 2) >= 0 ||
            !Path.IsPathFullyQualified(path) ||
            IsSeparator(path[0]) && IsSeparator(path[1]) ||
            IsSeparator(path[^1]) || path[^1] is '.' or ' ')
            return false;
        try { return string.Equals(Path.GetFullPath(path), path, StringComparison.Ordinal); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return false; }

        static bool IsSeparator(char value) => value is '\\' or '/';
    }
}

// Corte e fades de um pad, em milissegundos: quanto tirar do começo e do fim do som e a duração das
// rampas do trecho que sobra. Vale só na memória; o arquivo de som nunca é alterado. Um corte maior
// que o som não é ajustado em silêncio: a carga informa e o pad fica sem som.
internal sealed record SoundboardPadCut
{
    public const int MaximumTrimMs = SoundboardClip.MaximumSeconds * 1000;
    public const int MaximumFadeMs = 60_000;

    public int TrimStartMs { get; }
    public int TrimEndMs { get; }
    public int FadeInMs { get; }
    public int FadeOutMs { get; }

    internal bool IsNeutral => TrimStartMs == 0 && TrimEndMs == 0 && FadeInMs == 0 && FadeOutMs == 0;

    [JsonConstructor]
    public SoundboardPadCut(int trimStartMs, int trimEndMs, int fadeInMs, int fadeOutMs)
    {
        if (trimStartMs is < 0 or > MaximumTrimMs || trimEndMs is < 0 or > MaximumTrimMs ||
            fadeInMs is < 0 or > MaximumFadeMs || fadeOutMs is < 0 or > MaximumFadeMs)
            throw SoundboardPadPreferences.Invalid();

        TrimStartMs = trimStartMs;
        TrimEndMs = trimEndMs;
        FadeInMs = fadeInMs;
        FadeOutMs = fadeOutMs;
    }

    // Devolve o trecho com as rampas, ou nulo quando o corte não deixa nenhum quadro. Rampas maiores
    // que o trecho são encurtadas: a de entrada tem prioridade e a de saída usa o que sobrar.
    internal SoundboardClip? Apply(SoundboardClip clip)
    {
        int start = Frames(TrimStartMs);
        int count = clip.Frames - start - Frames(TrimEndMs);
        if (count < 1) return null;
        var result = count == clip.Frames ? clip : SoundboardClipEditing.Trim(clip, start, count);
        int fadeIn = Math.Min(Frames(FadeInMs), count);
        int fadeOut = Math.Min(Frames(FadeOutMs), count - fadeIn);
        return fadeIn == 0 && fadeOut == 0 ? result : SoundboardClipEditing.ApplyFades(result, fadeIn, fadeOut);

        // No pior caso (600 s a 192 kHz) são 115.200.000 quadros: cabe em int.
        int Frames(int milliseconds) => (int)((long)milliseconds * clip.SampleRate / 1000);
    }
}
