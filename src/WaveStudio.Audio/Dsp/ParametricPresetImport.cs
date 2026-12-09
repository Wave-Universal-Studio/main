using System.Globalization;

namespace WaveStudio.Audio.Dsp;

// Importação segura de presets de texto no formato do Equalizer APO/Peace e do ParametricEQ.txt do
// AutoEQ (item 7 de NEXT_TASK). Só um subconjunto é aceito, e qualquer outra coisa recusa o arquivo
// inteiro (fail-closed): ignorar uma linha mudaria a curva sem o usuário saber. Nada é executado,
// incluído, lido do disco ou resolvido em rede; o texto já vem carregado pelo chamador.
//
// Aceito, com palavras-chave exatamente como o Equalizer APO as escreve (diferença de maiúsculas recusa):
//   linhas vazias e comentários iniciados por '#';
//   "Preamp: <dB> dB" (várias linhas somam, como no Equalizer APO; o total precisa ficar entre −30 e 0 dB);
//   "Filter[ <n>]: ON|OFF <tipo> <parâmetros>", com os tipos:
//     PK  Fc <Hz> Hz Gain <dB> dB Q <q>   → Peak
//     LSC Fc <Hz> Hz Gain <dB> dB Q <q>   → LowShelf (shelf do cookbook de Robert Bristow-Johnson com Q)
//     HSC Fc <Hz> Hz Gain <dB> dB Q <q>   → HighShelf
//     HP  Fc <Hz> Hz                      → HighPass com Q 1/√2
//     LP  Fc <Hz> Hz                      → LowPass com Q 1/√2
//     HPQ Fc <Hz> Hz Q <q>                → HighPass
//     LPQ Fc <Hz> Hz Q <q>                → LowPass
//     BP  Fc <Hz> Hz Q <q>                → BandPass
//     NO  Fc <Hz> Hz Q <q>                → Notch (sem o Q padrão do Equalizer APO, que exigiria conferência)
//   Os parâmetros podem vir em qualquer ordem, cada um uma vez. Números só com ponto decimal (cultura
//   invariante), sem expoente nem separador de milhar. Faixas iguais às do EQ paramétrico: 10 a 20.000 Hz,
//   ±15 dB, Q de 0,1 a 10 e até 16 filtros. Fora da faixa recusa em vez de limitar.
// Recusado: Include, Eval, If, Device, Channel, Stage, Copy, GraphicEQ, Convolution, Delay e qualquer
// outro comando; tipos LS/HS (inclinação), AP, IIR e outros; largura em oitavas (BW).
// Mesmos tipos e parâmetros não garantem resposta idêntica à de outro programa: a implementação dos
// filtros pode diferir. O resultado não liga nada sozinho: quem chama decide se cria ajustes ligados.
public enum ParametricPresetImportError
{
    None,
    TooLong,
    Empty,
    MalformedLine,
    UnsupportedCommand,
    UnsupportedFilterType,
    UnsupportedParameter,
    MissingParameter,
    OutOfRange,
    TooManyFilters
}

public sealed class ParametricPresetImportResult
{
    private ParametricPresetImportResult(ParametricPresetImportError error, int lineNumber,
        IReadOnlyList<ParametricFilterSettings> filters, double preampDb)
    {
        Error = error;
        LineNumber = lineNumber;
        Filters = filters;
        PreampDb = preampDb;
    }

    public ParametricPresetImportError Error { get; }

    public bool Succeeded => Error == ParametricPresetImportError.None;

    /// <summary>Linha do erro, contada a partir de 1; 0 quando o erro não pertence a uma linha.</summary>
    public int LineNumber { get; }

    /// <summary>Filtros na ordem do arquivo; vazio quando a importação falhou.</summary>
    public IReadOnlyList<ParametricFilterSettings> Filters { get; }

    public double PreampDb { get; }

    /// <summary>Cria os ajustes do EQ paramétrico. Ligar é decisão explícita de quem chama.</summary>
    public ParametricEqualizerSettings CreateSettings(bool enabled)
    {
        if (!Succeeded) throw new InvalidOperationException();
        return new ParametricEqualizerSettings(enabled, Filters, PreampDb);
    }

    internal static ParametricPresetImportResult Success(ParametricFilterSettings[] filters, double preampDb) =>
        new(ParametricPresetImportError.None, 0, Array.AsReadOnly(filters), preampDb);

    internal static ParametricPresetImportResult Failure(ParametricPresetImportError error, int lineNumber) =>
        new(error, lineNumber, Array.Empty<ParametricFilterSettings>(), 0);
}

public static class ParametricPresetImporter
{
    /// <summary>Limite de caracteres do texto; presets reais têm poucas centenas.</summary>
    public const int MaximumTextLength = 65536;

    private const NumberStyles NumberFormat = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    public static ParametricPresetImportResult Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaximumTextLength)
            return ParametricPresetImportResult.Failure(ParametricPresetImportError.TooLong, 0);

        var filters = new List<ParametricFilterSettings>();
        double preampDb = 0;
        int lastPreampLine = 0;
        var lines = text.Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            int lineNumber = index + 1;
            string line = lines[index];
            // A marca de ordem de bytes só pode aparecer no começo do arquivo.
            if (index == 0 && line.StartsWith('\uFEFF')) line = line[1..];
            line = line.Trim();
            if (line.Length == 0 || line[0] == '#') continue;

            int colon = line.IndexOf(':');
            if (colon < 0) return Fail(ParametricPresetImportError.MalformedLine, lineNumber);
            string command = line[..colon].Trim();
            string[] tokens = line[(colon + 1)..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            if (command == "Preamp")
            {
                if (tokens.Length != 2 || tokens[1] != "dB" || !TryParseNumber(tokens[0], out double value))
                    return Fail(ParametricPresetImportError.MalformedLine, lineNumber);
                preampDb += value;
                lastPreampLine = lineNumber;
                continue;
            }

            if (!IsFilterCommand(command))
                return Fail(ParametricPresetImportError.UnsupportedCommand, lineNumber);
            if (filters.Count == ParametricEqualizerSettings.MaxFilters)
                return Fail(ParametricPresetImportError.TooManyFilters, lineNumber);

            var error = TryParseFilter(tokens, out var filter);
            if (error != ParametricPresetImportError.None) return Fail(error, lineNumber);
            filters.Add(filter!);
        }

        if (filters.Count == 0) return Fail(ParametricPresetImportError.Empty, 0);
        if (!double.IsFinite(preampDb) || preampDb < ParametricEqualizerSettings.MinimumPreampDb ||
            preampDb > ParametricEqualizerSettings.MaximumPreampDb)
            return Fail(ParametricPresetImportError.OutOfRange, lastPreampLine);
        return ParametricPresetImportResult.Success([.. filters], preampDb);
    }

    private static ParametricPresetImportResult Fail(ParametricPresetImportError error, int lineNumber) =>
        ParametricPresetImportResult.Failure(error, lineNumber);

    // "Filter", "Filter1" e "Filter 12"; o número é só rótulo, como no Equalizer APO.
    private static bool IsFilterCommand(string command)
    {
        if (!command.StartsWith("Filter", StringComparison.Ordinal)) return false;
        var label = command.AsSpan("Filter".Length).TrimStart(' ');
        foreach (char character in label)
        {
            if (!char.IsAsciiDigit(character)) return false;
        }
        return true;
    }

    private static ParametricPresetImportError TryParseFilter(string[] tokens, out ParametricFilterSettings? filter)
    {
        filter = null;
        if (tokens.Length < 2) return ParametricPresetImportError.MalformedLine;
        bool enabled;
        if (tokens[0] == "ON") enabled = true;
        else if (tokens[0] == "OFF") enabled = false;
        else return ParametricPresetImportError.MalformedLine;

        // Gain exigido (true), proibido (false); Q exigido (true), proibido (false).
        (ParametricFilterType type, bool gain, bool q) shape;
        switch (tokens[1])
        {
            case "PK": shape = (ParametricFilterType.Peak, true, true); break;
            case "LSC": shape = (ParametricFilterType.LowShelf, true, true); break;
            case "HSC": shape = (ParametricFilterType.HighShelf, true, true); break;
            case "HP": shape = (ParametricFilterType.HighPass, false, false); break;
            case "LP": shape = (ParametricFilterType.LowPass, false, false); break;
            case "HPQ": shape = (ParametricFilterType.HighPass, false, true); break;
            case "LPQ": shape = (ParametricFilterType.LowPass, false, true); break;
            case "BP": shape = (ParametricFilterType.BandPass, false, true); break;
            case "NO": shape = (ParametricFilterType.Notch, false, true); break;
            default: return ParametricPresetImportError.UnsupportedFilterType;
        }

        double? frequency = null, gainDb = null, q = null;
        int position = 2;
        while (position < tokens.Length)
        {
            string key = tokens[position];
            string? unit = key switch { "Fc" => "Hz", "Gain" => "dB", "Q" => "", _ => null };
            if (unit is null) return ParametricPresetImportError.UnsupportedParameter;
            if ((key == "Gain" && !shape.gain) || (key == "Q" && !shape.q))
                return ParametricPresetImportError.UnsupportedParameter;
            int length = unit.Length == 0 ? 2 : 3;
            if (position + length > tokens.Length || !TryParseNumber(tokens[position + 1], out double value) ||
                (length == 3 && tokens[position + 2] != unit))
                return ParametricPresetImportError.MalformedLine;

            // Cada parâmetro só pode aparecer uma vez.
            bool repeated = key switch
            {
                "Fc" => frequency is not null,
                "Gain" => gainDb is not null,
                _ => q is not null
            };
            if (repeated) return ParametricPresetImportError.MalformedLine;
            if (key == "Fc") frequency = value;
            else if (key == "Gain") gainDb = value;
            else q = value;
            position += length;
        }

        if (frequency is null || (shape.gain && gainDb is null) || (shape.q && q is null))
            return ParametricPresetImportError.MissingParameter;
        if (!InRange(frequency.Value, ParametricFilterSettings.MinimumFrequencyHz, ParametricFilterSettings.MaximumFrequencyHz) ||
            (gainDb is double g && !InRange(g, ParametricFilterSettings.MinimumGainDb, ParametricFilterSettings.MaximumGainDb)) ||
            (q is double quality && !InRange(quality, ParametricFilterSettings.MinimumQ, ParametricFilterSettings.MaximumQ)))
            return ParametricPresetImportError.OutOfRange;

        filter = new ParametricFilterSettings(shape.type, frequency.Value, gainDb ?? 0,
            q ?? ParametricFilterSettings.DefaultQ, enabled);
        return ParametricPresetImportError.None;
    }

    private static bool InRange(double value, double minimum, double maximum) =>
        value >= minimum && value <= maximum;

    private static bool TryParseNumber(string token, out double value) =>
        double.TryParse(token, NumberFormat, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
