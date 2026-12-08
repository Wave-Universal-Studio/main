using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Virtual bass de reprodução (EFX-I9: harmônicos dos graves por retificador de onda completa) com
// PCM sintético, sem dispositivo, rota ou arquivo. Os níveis esperados vêm da série de Fourier do
// seno retificado e da magnitude dos biquads de Robert Bristow-Johnson recalculada aqui; as folgas
// foram conferidas antes por emulação em Python com float32 (não é teste do projeto).
public sealed class VirtualBassTests
{
    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormatsAndSettingsValidateTheirRanges()
    {
        var settings = new VirtualBassSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VirtualBass(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new VirtualBass(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new VirtualBass(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new VirtualBass(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VirtualBass(48000, 3, settings));

        var stereo = new VirtualBass(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);

        // Padrões: desligado, corte de 100 Hz, harmônicos em 0 dB e graves originais mantidos.
        var off = VirtualBassSettings.Off;
        Assert.False(off.Enabled);
        Assert.Equal(100d, off.CutoffHz);
        Assert.Equal(0d, off.HarmonicsDb);
        Assert.False(off.RemoveOriginalLows);
        Assert.Equal(4d, VirtualBass.HarmonicsBandRatio);

        // Extremos aceitos e valores logo fora das faixas.
        _ = new VirtualBass(48000, 1, new VirtualBassSettings(true, 40, -24, true));
        _ = new VirtualBass(44100, 2, new VirtualBassSettings(true, 200, 12));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassSettings(true, cutoffHz: 39.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassSettings(true, cutoffHz: 200.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassSettings(false, cutoffHz: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassSettings(true, harmonicsDb: -24.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassSettings(true, harmonicsDb: 12.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new VirtualBassSettings(true, harmonicsDb: double.PositiveInfinity));
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void DisabledVirtualBassPassesValidSamplesUnchangedAndSanitizesInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { VirtualBassSettings.Off, new VirtualBassSettings(false, 200, 12, true) })
        {
            var bass = new VirtualBass(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            bass.Process(pcm);
            bass.Reset();

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void FiftyHertzToneGainsOnlyEvenHarmonicsAtTheRectifierLevels(int rate)
    {
        // Seno de 50 Hz a −12 dBFS nos dois canais, corte de 100 Hz, 0 dB, graves originais mantidos.
        var input = Sine(rate, 2, 50, -12, 2);
        var output = input.ToArray();
        new VirtualBass(rate, 2, new VirtualBassSettings(true)).Process(output);

        // Os harmônicos somam-se igualmente aos dois canais.
        for (int frame = 0; frame < output.Length / 2; frame++)
            Assert.Equal(output[2 * frame], output[2 * frame + 1]);

        // O acréscimo no último segundo (50 períodos inteiros, transitórios já extintos).
        var added = new double[rate];
        for (int i = 0; i < rate; i++) added[i] = (double)output[2 * (rate + i)] - input[2 * (rate + i)];

        double amplitude = Math.Pow(10, -12d / 20);
        double extracted = amplitude * Math.Pow(Magnitude(lowPass: true, 100, 50, rate), 2);
        // Seno retificado: 2f com 4B/(3π) e 4f com 4B/(15π); a intensidade de 0 dB multiplica por 3π/4.
        double second = extracted * Math.Pow(Magnitude(lowPass: false, 100, 100, rate), 2) * Magnitude(lowPass: true, 400, 100, rate);
        double fourth = extracted / 5 * Math.Pow(Magnitude(lowPass: false, 100, 200, rate), 2) * Magnitude(lowPass: true, 400, 200, rate);

        Assert.InRange(Amplitude(added, 100, rate) / second, 1 - 5e-4, 1 + 5e-4);
        Assert.InRange(Amplitude(added, 200, rate) / fourth, 1 - 5e-4, 1 + 5e-4);
        // Sem fundamental nem harmônicos ímpares: o retificador de onda completa só gera pares.
        Assert.True(Amplitude(added, 50, rate) < 1e-6);
        Assert.True(Amplitude(added, 150, rate) < 1e-6);
        Assert.True(Amplitude(added, 250, rate) < 1e-6);
    }

    [Theory]
    [InlineData(44100, 100, 0)]
    [InlineData(48000, 200, 12)]
    [InlineData(48000, 40, 12)]
    public void ContentWellAboveTheCutoffIsLeftAlmostUnchangedAfterTheOnset(int rate, double cutoff, double harmonicsDb)
    {
        // Seno de 2 kHz a −6 dBFS: o passa-baixas de extração quase não deixa nada; depois do
        // transitório do início (primeiro meio segundo), o acréscimo fica abaixo de −80 dBFS.
        var input = Sine(rate, 2, 2000, -6, 1);
        var output = input.ToArray();
        new VirtualBass(rate, 2, new VirtualBassSettings(true, cutoff, harmonicsDb)).Process(output);

        for (int i = rate; i < output.Length; i++)
            Assert.True(Math.Abs((double)output[i] - input[i]) < 1e-4, $"amostra {i}");
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void RemovingOriginalLowsAttenuatesTheFundamentalAndKeepsTheHarmonics(int rate)
    {
        double amplitude = Math.Pow(10, -12d / 20);
        var low = Sine(rate, 1, 50, -12, 2);
        new VirtualBass(rate, 1, new VirtualBassSettings(true, removeOriginalLows: true)).Process(low);
        var tail = Tail(low, rate);

        // Fundamental de 50 Hz pelo passa-altas Linkwitz-Riley de 100 Hz (cerca de −24,6 dB).
        double fundamental = amplitude * Math.Pow(Magnitude(lowPass: false, 100, 50, rate), 2);
        Assert.InRange(20 * Math.Log10(fundamental / amplitude), -24.7, -24.5);
        Assert.InRange(Amplitude(tail, 50, rate) / fundamental, 1 - 5e-4, 1 + 5e-4);
        double second = amplitude * Math.Pow(Magnitude(lowPass: true, 100, 50, rate), 2)
            * Math.Pow(Magnitude(lowPass: false, 100, 100, rate), 2) * Magnitude(lowPass: true, 400, 100, rate);
        Assert.InRange(Amplitude(tail, 100, rate) / second, 1 - 5e-4, 1 + 5e-4);

        // 1 kHz atravessa com o ganho do passa-altas (fase girada, amplitude praticamente 1).
        var high = Sine(rate, 1, 1000, -6, 2);
        new VirtualBass(rate, 1, new VirtualBassSettings(true, removeOriginalLows: true)).Process(high);
        double expected = Math.Pow(10, -6d / 20) * Math.Pow(Magnitude(lowPass: false, 100, 1000, rate), 2);
        Assert.InRange(Amplitude(Tail(high, rate), 1000, rate) / expected, 1 - 5e-4, 1 + 5e-4);
    }

    [Fact]
    public void HarmonicsScaleWithTheIntensityAndExactlyWithTheInputAmplitude()
    {
        const int rate = 48000;
        // Graves diferentes por canal (50 Hz a −6 dBFS e 70 Hz a −9 dBFS).
        var input = Sine(rate, 2, 50, -6, 1);
        var right = Sine(rate, 1, 70, -9, 1);
        for (int frame = 0; frame < rate; frame++) input[2 * frame + 1] = right[frame];

        // Retificador e filtros são homogêneos: metade da entrada dá exatamente metade da saída.
        foreach (bool remove in new[] { false, true })
        {
            var full = input.ToArray();
            var half = input.Select(sample => sample * .5f).ToArray();
            new VirtualBass(rate, 2, new VirtualBassSettings(true, 100, 6, remove)).Process(full);
            new VirtualBass(rate, 2, new VirtualBassSettings(true, 100, 6, remove)).Process(half);
            for (int i = 0; i < full.Length; i++) Assert.Equal(full[i] * .5f, half[i]);
        }

        // A intensidade multiplica só o acréscimo: +6 dB e −24 dB em relação a 0 dB.
        var reference = Added(input, rate, 0);
        foreach (double db in new[] { 6d, -24d })
        {
            var scaled = Added(input, rate, db);
            double factor = Math.Pow(10, db / 20);
            for (int i = 0; i < reference.Length; i++)
                Assert.True(Math.Abs(scaled[i] - factor * reference[i]) < 1e-6, $"{db} dB, amostra {i}");
        }
        Assert.True(reference.Max(value => Math.Abs(value)) > .1);
    }

    [Fact]
    public void AntiphaseBassAndSilenceGenerateNoHarmonics()
    {
        const int rate = 44100;
        // Graves só no lateral (L = s, R = −s): o central é zero, então nada é somado.
        var antiphase = Sine(rate, 2, 50, -6, 1);
        for (int frame = 0; frame < rate; frame++) antiphase[2 * frame + 1] = -antiphase[2 * frame];
        var output = antiphase.ToArray();
        new VirtualBass(rate, 2, new VirtualBassSettings(true, 100, 12)).Process(output);
        Assert.Equal(antiphase, output);

        // Silêncio continua silêncio exato, inclusive com os graves originais removidos.
        var silence = new float[2 * rate];
        new VirtualBass(rate, 2, new VirtualBassSettings(true, 200, 12, true)).Process(silence);
        Assert.All(silence, sample => Assert.Equal(0f, sample));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MonoMatchesTheLeftChannelOfIdenticalStereo(bool removeOriginalLows)
    {
        const int rate = 48000;
        var settings = new VirtualBassSettings(true, 80, 3, removeOriginalLows);
        var mono = Sine(rate, 1, 45, -10, 1);
        var stereo = Sine(rate, 2, 45, -10, 1);
        new VirtualBass(rate, 1, settings).Process(mono);
        new VirtualBass(rate, 2, settings).Process(stereo);

        for (int frame = 0; frame < rate; frame++)
        {
            Assert.Equal(mono[frame], stereo[2 * frame]);
            Assert.Equal(mono[frame], stereo[2 * frame + 1]);
        }
    }

    [Fact]
    public void VirtualBassContinuesAcrossBlocksResetsAndDoesNotAllocate()
    {
        const int rate = 44100;
        var settings = new VirtualBassSettings(true, 120, 6, true);
        var input = Sine(rate, 2, 55, -8, 1);
        var right = Sine(rate, 1, 3000, -12, 1);
        for (int frame = 0; frame < rate; frame++) input[2 * frame + 1] += right[frame];

        var whole = input.ToArray();
        new VirtualBass(rate, 2, settings).Process(whole);

        var chunked = input.ToArray();
        var bass = new VirtualBass(rate, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7, 256, 257];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            bass.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);

        // Depois do Reset, o processador se comporta como um recém-criado.
        bass.Reset();
        var again = input.ToArray();
        bass.Process(again);
        Assert.Equal(whole, again);

        // Nem o Process nem o Reset alocam.
        var block = input.AsSpan(0, 2 * 4096).ToArray();
        bass.Process(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        bass.Process(block);
        bass.Reset();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // Acréscimo (saída − entrada) do canal esquerdo com a intensidade indicada.
    private static double[] Added(float[] input, int rate, double harmonicsDb)
    {
        var output = input.ToArray();
        new VirtualBass(rate, 2, new VirtualBassSettings(true, 100, harmonicsDb)).Process(output);
        var added = new double[rate];
        for (int frame = 0; frame < rate; frame++) added[frame] = (double)output[2 * frame] - input[2 * frame];
        return added;
    }

    // Último segundo de um sinal mono de dois segundos.
    private static double[] Tail(float[] mono, int rate)
    {
        var tail = new double[rate];
        for (int i = 0; i < rate; i++) tail[i] = mono[rate + i];
        return tail;
    }

    // Amplitude do componente em `hz` por DFT sobre a janela inteira (períodos inteiros).
    private static double Amplitude(double[] signal, double hz, int rate)
    {
        double real = 0, imaginary = 0;
        for (int n = 0; n < signal.Length; n++)
        {
            var (sine, cosine) = Math.SinCos(2 * Math.PI * hz * n / rate);
            real += signal[n] * cosine;
            imaginary -= signal[n] * sine;
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / signal.Length;
    }

    // Magnitude linear de um biquad Butterworth (Q = 1/√2) de Robert Bristow-Johnson em `hz`.
    private static double Magnitude(bool lowPass, double cutoff, double hz, int rate)
    {
        var (sine, cosine) = Math.SinCos(2 * Math.PI * cutoff / rate);
        double alpha = sine / (2 / Math.Sqrt(2));
        double edge = lowPass ? (1 - cosine) / 2 : (1 + cosine) / 2;
        double b0 = edge, b1 = lowPass ? 2 * edge : -2 * edge, b2 = edge;
        double a0 = 1 + alpha, a1 = -2 * cosine, a2 = 1 - alpha;
        double omega = 2 * Math.PI * hz / rate;
        System.Numerics.Complex z = System.Numerics.Complex.FromPolarCoordinates(1, -omega);
        var numerator = b0 + b1 * z + b2 * z * z;
        var denominator = a0 + a1 * z + a2 * z * z;
        return (numerator / denominator).Magnitude;
    }

    // Seno no mesmo valor em todos os canais, começando na fase zero, como na emulação.
    private static float[] Sine(int rate, int channels, double hz, double db, double seconds)
    {
        double amplitude = Math.Pow(10, db / 20);
        int frames = (int)Math.Round(rate * seconds);
        var pcm = new float[channels * frames];
        for (int frame = 0; frame < frames; frame++)
        {
            float sample = (float)(amplitude * Math.Sin(2 * Math.PI * hz * frame / rate));
            for (int channel = 0; channel < channels; channel++) pcm[channels * frame + channel] = sample;
        }
        return pcm;
    }
}
