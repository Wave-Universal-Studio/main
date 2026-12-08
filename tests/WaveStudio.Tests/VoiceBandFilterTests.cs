using System.Numerics;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Filtro de faixa de voz (F9-I5) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoiceBandFilterTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.False(BandFilterSettings.Off.Enabled);
        Assert.False(BandFilterSettings.Off.IsActive);
        Assert.False(new BandFilterSettings(true, mix: 0).IsActive);
        Assert.True(new BandFilterSettings(true).IsActive);

        var defaults = new BandFilterSettings(true);
        Assert.Equal(300d, defaults.LowCutHz);
        Assert.Equal(3400d, defaults.HighCutHz);
        Assert.Equal(1d, defaults.Mix);

        var lowest = new BandFilterSettings(true, 100, 2000, 0);
        Assert.Equal(100d, lowest.LowCutHz);
        Assert.Equal(2000d, lowest.HighCutHz);
        Assert.Equal(0d, lowest.Mix);
        var highest = new BandFilterSettings(true, 1000, 8000, 1);
        Assert.Equal(1000d, highest.LowCutHz);
        Assert.Equal(8000d, highest.HighCutHz);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, 99.9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, 1000.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, highCutHz: 1999.9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, highCutHz: 8000.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, highCutHz: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BandFilterSettings(true, mix: double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new BandFilterSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VoiceBandFilter(Rate, 1, null!));
        Assert.Throws<NotSupportedException>(() => new VoiceBandFilter(96000, 1, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceBandFilter(Rate, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceBandFilter(Rate, 3, settings));

        var stereo = new VoiceBandFilter(Rate, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { BandFilterSettings.Off, new BandFilterSettings(false, 1000, 2000, 1), new BandFilterSettings(true, 1000, 2000, 0) })
        {
            var filter = new VoiceBandFilter(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            filter.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    // Na faixa, o ganho é praticamente 1; em cada corte, −3 dB (1/√2); a um terço do corte de
    // graves, cerca de (1/3)^4. Os dois últimos casos misturam o original.
    [InlineData(48000, 300d, 3400d, 1d, 1000d, .999943)]
    [InlineData(44100, 300d, 3400d, 1d, 300d, .707107)]
    [InlineData(48000, 300d, 3400d, 1d, 3400d, .707107)]
    [InlineData(44100, 300d, 3400d, 1d, 100d, .012338)]
    [InlineData(48000, 1000d, 2000d, 1d, 1000d, .705776)]
    [InlineData(44100, 100d, 8000d, .5, 7000d, .289743)]
    [InlineData(48000, 500d, 3000d, .4, 250d, .600401)]
    public void SteadyStateFollowsTheButterworthResponse(int rate, double lowCutHz, double highCutHz, double mix, double toneHz, double expectedGain)
    {
        // Depois do transitório, um seno sai com o ganho e a fase de (1 − mix) + mix·H, em que
        // H é o produto dos Butterworth de quarta ordem passa-altas e passa-baixas obtidos pela
        // transformada bilinear com pré-distorção no corte (forma fechada, independente dos
        // coeficientes do biquad).
        const int frames = 8000;
        const double amplitude = .8;
        var pcm = Sine(toneHz, rate, frames, amplitude);
        new VoiceBandFilter(rate, 1, new BandFilterSettings(true, lowCutHz, highCutHz, mix)).Process(pcm);

        var response = (1 - mix) + mix * Butterworth(rate, lowCutHz, highCutHz, toneHz);
        Assert.InRange(response.Magnitude, expectedGain - 1e-5, expectedGain + 1e-5);

        double omega = 2 * Math.PI * toneHz / rate;
        for (int n = frames - 1000; n < frames; n++)
        {
            double expected = amplitude * response.Magnitude * Math.Sin(omega * n + response.Phase);
            Assert.Equal(expected, pcm[n], 1e-5);
        }
    }

    [Fact]
    public void StereoChannelsAreFilteredIndependently()
    {
        // Cada canal estéreo sai idêntico ao mesmo sinal filtrado em mono: nenhum estado é
        // compartilhado. Um canal em silêncio continua exatamente em silêncio.
        var settings = new BandFilterSettings(true, 400, 2500, .7);
        const int frames = 4800;
        var left = Sine(440, Rate, frames, .6);
        var right = Sine(3000, Rate, frames, -.4);
        var stereo = new float[2 * frames];
        var leftOnly = new float[2 * frames];
        for (int frame = 0; frame < frames; frame++)
        {
            stereo[2 * frame] = left[frame];
            stereo[2 * frame + 1] = right[frame];
            leftOnly[2 * frame] = left[frame];
        }

        new VoiceBandFilter(Rate, 2, settings).Process(stereo);
        new VoiceBandFilter(Rate, 2, settings).Process(leftOnly);
        new VoiceBandFilter(Rate, 1, settings).Process(left);
        new VoiceBandFilter(Rate, 1, settings).Process(right);

        for (int frame = 0; frame < frames; frame++)
        {
            Assert.Equal(left[frame], stereo[2 * frame]);
            Assert.Equal(right[frame], stereo[2 * frame + 1]);
            Assert.Equal(left[frame], leftOnly[2 * frame]);
            Assert.Equal(0f, leftOnly[2 * frame + 1]);
        }
    }

    [Fact]
    public void ActiveFilterSanitizesInvalidSamplesBeforeTheFilters()
    {
        // Um filtro que recebe amostras inválidas deve sair idêntico a outro que recebe
        // silêncio nessas posições: nada inválido chega aos estados dos biquads.
        var settings = new BandFilterSettings(true, 100, 8000, .5);
        var clean = Sine(700, Rate, 4800, .5);
        var noisy = clean.ToArray();
        for (int n = 7; n < noisy.Length; n += 97)
        {
            noisy[n] = (n % 3) switch { 0 => float.NaN, 1 => float.PositiveInfinity, _ => -2e12f };
            clean[n] = 0;
        }

        new VoiceBandFilter(Rate, 1, settings).Process(clean);
        new VoiceBandFilter(Rate, 1, settings).Process(noisy);

        Assert.Equal(clean, noisy);
        Assert.All(noisy, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void DirectCurrentIsRemovedAndTheStateDecaysAfterTheInputStops()
    {
        // O passa-altas tira o nível contínuo: depois de meio segundo de entrada constante, a
        // saída volta a zero. Depois de ruído, meio segundo de silêncio basta para os estados
        // decaírem. O teste não exige pico limitado, porque o filtro não o garante.
        var random = new Random(20261208);
        foreach (int rate in new[] { 44100, 48000 })
        foreach (var settings in new[] { new BandFilterSettings(true, 100, 8000, 1), new BandFilterSettings(true, 1000, 2000, 1), new BandFilterSettings(true) })
        {
            var constant = new float[2 * rate];
            Array.Fill(constant, .5f);
            new VoiceBandFilter(rate, 2, settings).Process(constant);
            for (int index = constant.Length / 2; index < constant.Length; index++)
                Assert.True(MathF.Abs(constant[index]) < 1e-6f, $"{rate} Hz, amostra {index}: {constant[index]}");

            var pcm = new float[2 * (rate / 4) + 2 * (rate / 2)];
            for (int index = 0; index < 2 * (rate / 4); index++) pcm[index] = (float)(random.NextDouble() * 2 - 1);
            new VoiceBandFilter(rate, 2, settings).Process(pcm);
            Assert.All(pcm, sample => Assert.True(float.IsFinite(sample)));
            for (int index = pcm.Length - 2 * (rate / 10); index < pcm.Length; index++)
                Assert.True(MathF.Abs(pcm[index]) < 1e-6f, $"{rate} Hz, amostra {index}: {pcm[index]}");
        }
    }

    [Fact]
    public void FilteringContinuesAcrossBlocksAndResetRestartsIt()
    {
        var settings = new BandFilterSettings(true, 250, 4000, .8);
        var input = Sine(311.13, 44100, 44100 / 2, .7);
        for (int n = 0; n < input.Length; n += 50) input[n] += .2f;

        var whole = input.ToArray();
        new VoiceBandFilter(44100, 1, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo meio segundo de quadros.
        var chunked = input.ToArray();
        var filter = new VoiceBandFilter(44100, 1, settings);
        int[] sizes = [1, 0, 127, 480, 1024, 7, 4410];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(sizes[i % sizes.Length], chunked.Length - start);
            filter.Process(chunked.AsSpan(start, size));
            start += size;
        }
        for (int n = 0; n < whole.Length; n++) Assert.Equal(whole[n], chunked[n]);

        // Depois do Reset, os estados voltam a zero, como num filtro recém-criado.
        filter.Reset();
        var again = input.AsSpan(0, 3000).ToArray();
        filter.Process(again);
        for (int n = 0; n < again.Length; n++) Assert.Equal(whole[n], again[n]);
    }

    // Resposta do par de Butterworth de quarta ordem pela transformada bilinear com
    // pré-distorção: em z = e^jω, s/ωc = j·tan(ω/2)/tan(π·corte/taxa). Cada seção tem
    // denominador p² + p/Q + 1; o passa-altas tem numerador p² e o passa-baixas, 1.
    private static Complex Butterworth(int rate, double lowCutHz, double highCutHz, double toneHz)
    {
        double tangent = Math.Tan(Math.PI * toneHz / rate);
        var highPass = new Complex(0, tangent / Math.Tan(Math.PI * lowCutHz / rate));
        var lowPass = new Complex(0, tangent / Math.Tan(Math.PI * highCutHz / rate));
        Complex response = 1;
        foreach (double q in new[] { 1 / (2 * Math.Cos(Math.PI / 8)), 1 / (2 * Math.Cos(3 * Math.PI / 8)) })
        {
            response *= highPass * highPass / (highPass * highPass + highPass / q + 1);
            response /= lowPass * lowPass + lowPass / q + 1;
        }
        return response;
    }

    private static float[] Sine(double frequency, int rate, int frames, double amplitude)
    {
        var samples = new float[frames];
        for (int n = 0; n < frames; n++) samples[n] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * n / rate));
        return samples;
    }
}
