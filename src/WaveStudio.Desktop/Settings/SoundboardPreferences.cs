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
    internal int Count => pads.Length;

    internal SoundboardPreferences() : this([]) { }

    [JsonConstructor]
    public SoundboardPreferences(SoundboardPadPreferences[] pads)
    {
        if (pads is null || pads.Length > MaximumPads || pads.Any(pad => pad is null))
            throw SoundboardPadPreferences.Invalid();
        this.pads = pads.ToArray();
    }

    internal bool SameAs(SoundboardPreferences other) =>
        pads.Length == other.pads.Length && pads.Zip(other.pads).All(pair => pair.First.SameAs(pair.Second));
}

// Um pad do banco. Todos os campos são gravados e nenhum pode faltar na leitura (nulo é gravado
// explicitamente para pad sem arquivo ou sem grupo). Volume e grupo seguem as faixas de
// SoundboardPad: volume só atenua (-60 a 0 dB) e grupo vai de 1 a 64.
internal sealed class SoundboardPadPreferences
{
    public const int MaximumNameLength = 64;
    public const int MaximumPathLength = 1024;

    public string Name { get; }
    // Cor no formato canônico #RRGGBB, com dígitos hexadecimais maiúsculos.
    public string Color { get; }
    public SoundboardPlaybackMode Mode { get; }
    public double VolumeDb { get; }
    public int? ExclusiveGroup { get; }
    // Caminho absoluto local do som escolhido pelo usuário; nulo significa pad vazio.
    public string? FilePath { get; }

    [JsonConstructor]
    public SoundboardPadPreferences(string name, string color, SoundboardPlaybackMode mode, double volumeDb,
        int? exclusiveGroup, string? filePath)
    {
        if (!IsValidName(name) || !IsValidColor(color) || !Enum.IsDefined(mode) ||
            !double.IsFinite(volumeDb) || volumeDb < SoundboardPad.MinimumVolumeDb || volumeDb > 0 ||
            exclusiveGroup is < 1 or > SoundboardPad.MaximumExclusiveGroup ||
            filePath is not null && !IsValidFilePath(filePath))
            throw Invalid();

        Name = name;
        Color = color;
        Mode = mode;
        VolumeDb = volumeDb;
        ExclusiveGroup = exclusiveGroup;
        FilePath = filePath;
    }

    // Monta o pad do motor a partir de um som já decodificado por quem leu o arquivo.
    // Nenhum I/O acontece aqui; o pad do motor revalida volume e grupo.
    internal SoundboardPad ToPad(SoundboardClip clip) => new(clip, Mode, VolumeDb, ExclusiveGroup);

    internal bool SameAs(SoundboardPadPreferences other) =>
        string.Equals(Name, other.Name, StringComparison.Ordinal) &&
        string.Equals(Color, other.Color, StringComparison.Ordinal) && Mode == other.Mode &&
        VolumeDb == other.VolumeDb && ExclusiveGroup == other.ExclusiveGroup &&
        string.Equals(FilePath, other.FilePath, StringComparison.Ordinal);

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
