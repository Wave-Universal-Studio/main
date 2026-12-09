using System.Globalization;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Importação segura de presets Equalizer APO/Peace e AutoEQ (item 7 de NEXT_TASK). Só texto em
// memória: sem arquivo, dispositivo, rota ou áudio. Os presets abaixo são sintéticos, escritos para o
// teste no formato desses programas, e não cópias de presets publicados.
public sealed class ParametricPresetImportTests
{
    // Mesmo formato do ParametricEQ.txt do AutoEQ, com valores inventados.
    private const string AutoEqStyle =
        "Preamp: -6.4 dB\n" +
        "Filter 1: ON LSC Fc 105 Hz Gain 5.5 dB Q 0.70\n" +
        "Filter 2: ON PK Fc 160 Hz Gain -2.9 dB Q 0.53\n" +
        "Filter 3: ON PK Fc 950 Hz Gain 1.2 dB Q 1.41\n" +
        "Filter 4: ON PK Fc 2400 Hz Gain -3.75 dB Q 2.2\n" +
        "Filter 5: ON PK Fc 3500 Hz Gain 4 dB Q 3.06\n" +
        "Filter 6: ON PK Fc 5200 Hz Gain -1.8 dB Q 4.5\n" +
        "Filter 7: ON PK Fc 7100 Hz Gain 2.6 dB Q 5.1\n" +
        "Filter 8: ON PK Fc 9000 Hz Gain -4.2 dB Q 2.9\n" +
        "Filter 9: ON PK Fc 12500 Hz Gain 1 dB Q 0.95\n" +
        "Filter 10: ON HSC Fc 10000 Hz Gain -3.1 dB Q 0.70\n";

    private static readonly ParametricFilterSettings[] AutoEqStyleFilters =
    [
        new(ParametricFilterType.LowShelf, 105, 5.5, .70),
        new(ParametricFilterType.Peak, 160, -2.9, .53),
        new(ParametricFilterType.Peak, 950, 1.2, 1.41),
        new(ParametricFilterType.Peak, 2400, -3.75, 2.2),
        new(ParametricFilterType.Peak, 3500, 4, 3.06),
        new(ParametricFilterType.Peak, 5200, -1.8, 4.5),
        new(ParametricFilterType.Peak, 7100, 2.6, 5.1),
        new(ParametricFilterType.Peak, 9000, -4.2, 2.9),
        new(ParametricFilterType.Peak, 12500, 1, .95),
        new(ParametricFilterType.HighShelf, 10000, -3.1, .70)
    ];

    [Fact]
    public void AutoEqStylePresetImportsEveryFilterExactlyAndStaysOffUntilAsked()
    {
        var result = ParametricPresetImporter.Parse(AutoEqStyle);

        Assert.True(result.Succeeded);
        Assert.Equal(ParametricPresetImportError.None, result.Error);
        Assert.Equal(0, result.LineNumber);
        Assert.Equal(-6.4, result.PreampDb);
        Assert.Equal(AutoEqStyleFilters, result.Filters.ToArray());

        var off = result.CreateSettings(enabled: false);
        Assert.False(off.Enabled);
        Assert.Equal(0d, off.GetResponseDb(48000, 105));

        // A curva importada é a mesma de ajustes montados à mão, bit a bit.
        var imported = result.CreateSettings(enabled: true);
        var manual = new ParametricEqualizerSettings(true, AutoEqStyleFilters, -6.4);
        foreach (int rate in new[] { 44100, 48000 })
        {
            foreach (double frequency in new[] { 20d, 105, 160, 1000, 3500, 10000, 20000 })
                Assert.Equal(manual.GetResponseDb(rate, frequency), imported.GetResponseDb(rate, frequency));
        }
    }

    [Fact]
    public void EveryAcceptedFilterTypeMapsToTheParametricEqualizer()
    {
        const string text =
            "Filter: ON HP Fc 25 Hz\n" +
            "Filter: ON LP Fc 18000 Hz\n" +
            "Filter: ON HPQ Fc 30 Hz Q 0.5\n" +
            "Filter: ON LPQ Fc 16000 Hz Q 1.2\n" +
            "Filter: ON BP Fc 1000 Hz Q 2\n" +
            "Filter: ON NO Fc 60 Hz Q 8\n" +
            "Filter: ON PK Fc 10 Hz Gain -15 dB Q 0.1\n" +
            "Filter: ON LSC Fc 20000 Hz Gain 15 dB Q 10\n" +
            "Filter: ON HSC Fc 8000 Hz Gain 0 dB Q 0.7071\n";

        var result = ParametricPresetImporter.Parse(text);

        Assert.True(result.Succeeded);
        Assert.Equal(0d, result.PreampDb);
        Assert.Equal(new ParametricFilterSettings[]
        {
            new(ParametricFilterType.HighPass, 25),
            new(ParametricFilterType.LowPass, 18000),
            new(ParametricFilterType.HighPass, 30, 0, .5),
            new(ParametricFilterType.LowPass, 16000, 0, 1.2),
            new(ParametricFilterType.BandPass, 1000, 0, 2),
            new(ParametricFilterType.Notch, 60, 0, 8),
            new(ParametricFilterType.Peak, 10, -15, .1),
            new(ParametricFilterType.LowShelf, 20000, 15, 10),
            new(ParametricFilterType.HighShelf, 8000, 0, .7071)
        }, result.Filters.ToArray());
        // HP e LP sem Q usam o Butterworth de segunda ordem.
        Assert.Equal(ParametricFilterSettings.DefaultQ, result.Filters[0].Q);
        Assert.Equal(ParametricFilterSettings.DefaultQ, result.Filters[1].Q);
    }

    [Fact]
    public void CommentsBlankLinesLineEndingsLabelsOrderOffAndRepeatedPreampAreAccepted()
    {
        const string text =
            "\uFEFF# Preset escrito à mão\r\n" +
            "\r\n" +
            "   \t\r\n" +
            "Preamp: -2 dB\r\n" +
            "  # comentário recuado\r\n" +
            "Filter1: OFF PK Fc 1000 Hz Gain 3 dB Q 1\r\n" +
            "\tFilter 12 :\tON   PK   Q 2   Gain -1.5 dB   Fc 250 Hz  \r\n" +
            "Filter: ON HPQ Q .5 Fc 40 Hz\n" +
            "Preamp: -1.25 dB\r\n" +
            "Preamp: +0.25 dB";

        var result = ParametricPresetImporter.Parse(text);

        Assert.True(result.Succeeded);
        // Como no Equalizer APO, várias linhas de pré-amplificação somam.
        Assert.Equal(-3d, result.PreampDb);
        Assert.Equal(new ParametricFilterSettings[]
        {
            new(ParametricFilterType.Peak, 1000, 3, 1, enabled: false),
            new(ParametricFilterType.Peak, 250, -1.5, 2),
            new(ParametricFilterType.HighPass, 40, 0, .5)
        }, result.Filters.ToArray());
    }

    [Fact]
    public void NumbersUseInvariantCultureWhateverTheCurrentCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            var dot = ParametricPresetImporter.Parse("Preamp: -1.5 dB\nFilter: ON PK Fc 1000.5 Hz Gain 2.25 dB Q 1.5");
            Assert.True(dot.Succeeded);
            Assert.Equal(-1.5, dot.PreampDb);
            Assert.Equal(new ParametricFilterSettings(ParametricFilterType.Peak, 1000.5, 2.25, 1.5), Assert.Single(dot.Filters));

            // A vírgula decimal da cultura atual não vira número.
            var comma = ParametricPresetImporter.Parse("Filter: ON PK Fc 1000 Hz Gain 2,25 dB Q 1");
            Assert.Equal(ParametricPresetImportError.MalformedLine, comma.Error);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("Include: outro.txt")]
    [InlineData("Eval: x = 1")]
    [InlineData("If: sampleRate == 48000")]
    [InlineData("Device: Alto-falantes")]
    [InlineData("Channel: L")]
    [InlineData("Stage: pre-mix")]
    [InlineData("Copy: L=R")]
    [InlineData("GraphicEQ: 25 3; 40 2")]
    [InlineData("Convolution: sala.wav")]
    [InlineData("Delay: 10 ms")]
    [InlineData("filter: ON PK Fc 1000 Hz Gain 3 dB Q 1")]
    [InlineData("Filters: ON PK Fc 1000 Hz Gain 3 dB Q 1")]
    [InlineData("PREAMP: -3 dB")]
    public void AnyOtherCommandRejectsTheWholePreset(string line)
    {
        var result = ParametricPresetImporter.Parse($"Filter 1: ON PK Fc 1000 Hz Gain 3 dB Q 1\n{line}\nFilter 2: ON PK Fc 2000 Hz Gain 1 dB Q 1");

        AssertFailure(result, ParametricPresetImportError.UnsupportedCommand, 2);
    }

    [Theory]
    [InlineData("ON LS Fc 100 Hz Gain 3 dB")]
    [InlineData("ON HS Fc 8000 Hz Gain 3 dB")]
    [InlineData("ON LS 6dB Fc 100 Hz Gain 3 dB")]
    [InlineData("ON AP Fc 1000 Hz Q 1")]
    [InlineData("ON IIR Order 2 Coefficients 1 0 0 1 0 0")]
    [InlineData("ON None")]
    [InlineData("ON pk Fc 1000 Hz Gain 3 dB Q 1")]
    public void UnsupportedFilterTypesAreRejected(string parameters)
    {
        AssertFailure(ParametricPresetImporter.Parse("Filter: " + parameters), ParametricPresetImportError.UnsupportedFilterType, 1);
    }

    [Theory]
    [InlineData("ON PK Fc 1000 Hz Gain 3 dB BW Oct 1")]
    [InlineData("ON PK Fc 1000 Hz Gain 3 dB Q 1 extra")]
    [InlineData("ON HP Fc 20 Hz Q 0.5")]
    [InlineData("ON LP Fc 20000 Hz Gain 1 dB")]
    [InlineData("ON HPQ Fc 20 Hz Gain 1 dB Q 0.7")]
    [InlineData("ON BP Fc 1000 Hz Gain 1 dB Q 1")]
    [InlineData("ON NO Fc 1000 Hz Gain -3 dB Q 1")]
    public void ParametersOutsideTheAcceptedShapeAreRejected(string parameters)
    {
        AssertFailure(ParametricPresetImporter.Parse("Filter: " + parameters), ParametricPresetImportError.UnsupportedParameter, 1);
    }

    [Theory]
    [InlineData("ON PK Fc 1000 Hz Gain 3 dB")]
    [InlineData("ON PK Fc 1000 Hz Q 1")]
    [InlineData("ON PK Gain 3 dB Q 1")]
    [InlineData("ON LSC Fc 100 Hz Gain 3 dB")]
    [InlineData("ON HP")]
    [InlineData("ON LPQ Fc 1000 Hz")]
    [InlineData("ON NO Fc 60 Hz")]
    public void MissingParametersAreRejected(string parameters)
    {
        AssertFailure(ParametricPresetImporter.Parse("Filter: " + parameters), ParametricPresetImportError.MissingParameter, 1);
    }

    [Theory]
    [InlineData("Filter: MAYBE PK Fc 1000 Hz Gain 3 dB Q 1")]
    [InlineData("Filter: on PK Fc 1000 Hz Gain 3 dB Q 1")]
    [InlineData("Filter: ON")]
    [InlineData("Filter:")]
    [InlineData("Filter: ON PK Fc 1000 Gain 3 dB Q 1")]
    [InlineData("Filter: ON PK Fc 1000 hz Gain 3 dB Q 1")]
    [InlineData("Filter: ON PK Fc 1000 Hz Gain 3 Q 1")]
    [InlineData("Filter: ON PK Fc 1000 Hz Gain 3 dB Q")]
    [InlineData("Filter: ON PK Fc 1000 Hz Fc 2000 Hz Gain 3 dB Q 1")]
    [InlineData("Filter: ON PK Fc 1e3 Hz Gain 3 dB Q 1")]
    [InlineData("Filter: ON PK Fc 1,000 Hz Gain 3 dB Q 1")]
    [InlineData("Filter: ON PK Fc NaN Hz Gain 3 dB Q 1")]
    [InlineData("Filter: ON PK Fc 1000 Hz Gain Infinity dB Q 1")]
    [InlineData("Filter ON PK Fc 1000 Hz Gain 3 dB Q 1")]
    [InlineData("Preamp: -3")]
    [InlineData("Preamp: -3 dB extra")]
    [InlineData("Preamp: três dB")]
    public void MalformedLinesAreRejected(string line)
    {
        AssertFailure(ParametricPresetImporter.Parse("# cabeçalho\n" + line), ParametricPresetImportError.MalformedLine, 2);
    }

    [Theory]
    [InlineData("Filter: ON PK Fc 9.99 Hz Gain 3 dB Q 1", 2)]
    [InlineData("Filter: ON PK Fc 20000.01 Hz Gain 3 dB Q 1", 2)]
    [InlineData("Filter: ON PK Fc 1000 Hz Gain 15.01 dB Q 1", 2)]
    [InlineData("Filter: ON LSC Fc 100 Hz Gain -15.01 dB Q 1", 2)]
    [InlineData("Filter: ON PK Fc 1000 Hz Gain 3 dB Q 0.09", 2)]
    [InlineData("Filter: ON HPQ Fc 30 Hz Q 10.01", 2)]
    // Desligado também precisa caber no EQ: ligar depois não pode mudar a validade.
    [InlineData("Filter: OFF PK Fc 1000 Hz Gain 20 dB Q 1", 2)]
    public void ValuesOutsideTheEqualizerRangeAreRejectedInsteadOfLimited(string line, int lineNumber)
    {
        AssertFailure(ParametricPresetImporter.Parse("Filter: ON PK Fc 500 Hz Gain 1 dB Q 1\n" + line),
            ParametricPresetImportError.OutOfRange, lineNumber);
    }

    [Theory]
    [InlineData("Preamp: 0.5 dB", 1)]
    [InlineData("Preamp: -30.5 dB", 1)]
    public void PreampOutsideTheEqualizerRangeIsRejected(string preamp, int lineNumber)
    {
        AssertFailure(ParametricPresetImporter.Parse(preamp + "\nFilter: ON PK Fc 1000 Hz Gain -3 dB Q 1"),
            ParametricPresetImportError.OutOfRange, lineNumber);
    }

    [Fact]
    public void PreampIsCheckedAfterSummingAndBlamesItsLastLine()
    {
        // −20 e −15 cabem sozinhos, mas a soma (−35) não; +2 e −3 somam −1, que cabe.
        AssertFailure(ParametricPresetImporter.Parse("Preamp: -20 dB\nFilter: ON PK Fc 1000 Hz Gain 3 dB Q 1\nPreamp: -15 dB\n# fim"),
            ParametricPresetImportError.OutOfRange, 3);
        var summed = ParametricPresetImporter.Parse("Preamp: 2 dB\nPreamp: -3 dB\nFilter: ON PK Fc 1000 Hz Gain 3 dB Q 1");
        Assert.True(summed.Succeeded);
        Assert.Equal(-1d, summed.PreampDb);
    }

    [Fact]
    public void SixteenFiltersAreAcceptedAndTheSeventeenthIsRejected()
    {
        var lines = Enumerable.Range(1, ParametricEqualizerSettings.MaxFilters)
            .Select(index => $"Filter {index}: ON PK Fc {index * 100} Hz Gain 1 dB Q 1").ToList();
        var full = ParametricPresetImporter.Parse(string.Join('\n', lines));
        Assert.True(full.Succeeded);
        Assert.Equal(ParametricEqualizerSettings.MaxFilters, full.Filters.Count);

        lines.Insert(0, "Preamp: -3 dB");
        lines.Add("Filter 17: ON PK Fc 5000 Hz Gain 1 dB Q 1");
        AssertFailure(ParametricPresetImporter.Parse(string.Join('\n', lines)), ParametricPresetImportError.TooManyFilters, 18);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\r\n  ")]
    [InlineData("# só comentário\n# outro")]
    [InlineData("Preamp: -6 dB")]
    public void PresetWithoutFiltersIsEmpty(string text)
    {
        AssertFailure(ParametricPresetImporter.Parse(text), ParametricPresetImportError.Empty, 0);
    }

    [Fact]
    public void TextLengthIsBoundedBeforeParsing()
    {
        const string filter = "Filter: ON PK Fc 1000 Hz Gain 3 dB Q 1\n#";
        string atLimit = filter + new string('x', ParametricPresetImporter.MaximumTextLength - filter.Length);
        Assert.Equal(ParametricPresetImporter.MaximumTextLength, atLimit.Length);
        Assert.True(ParametricPresetImporter.Parse(atLimit).Succeeded);

        AssertFailure(ParametricPresetImporter.Parse(atLimit + "x"), ParametricPresetImportError.TooLong, 0);
        // Acima do limite recusa antes de olhar o conteúdo, mesmo com comando proibido no começo.
        AssertFailure(ParametricPresetImporter.Parse("Include: x\n" + atLimit), ParametricPresetImportError.TooLong, 0);
    }

    [Fact]
    public void FailedImportCannotCreateSettingsAndNullTextThrows()
    {
        var failed = ParametricPresetImporter.Parse("Include: x");
        Assert.Throws<InvalidOperationException>(() => failed.CreateSettings(enabled: false));
        Assert.Throws<ArgumentNullException>(() => ParametricPresetImporter.Parse(null!));
    }

    private static void AssertFailure(ParametricPresetImportResult result, ParametricPresetImportError error, int lineNumber)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(error, result.Error);
        Assert.Equal(lineNumber, result.LineNumber);
        Assert.Empty(result.Filters);
        Assert.Equal(0d, result.PreampDb);
    }
}
