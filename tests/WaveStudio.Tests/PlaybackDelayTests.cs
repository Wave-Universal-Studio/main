using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Delay de reprodução com realimentação (EFX-I1) com PCM sintético, sem dispositivo, rota ou
// arquivo.
public sealed class PlaybackDelayTests
{
    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        var off = PlaybackDelaySettings.Off;
        Assert.False(off.Enabled);
        Assert.False(off.IsActive);
        Assert.Equal(350d, off.DelayMs);
        Assert.Equal(.35, off.Feedback);
        Assert.Equal(.3, off.Mix);
        Assert.False(new PlaybackDelaySettings(false, 100, .5, 1).IsActive);
        Assert.False(new PlaybackDelaySettings(true, mix: 0).IsActive);
        Assert.True(new PlaybackDelaySettings(true).IsActive);

        var lowest = new PlaybackDelaySettings(true, 1, 0, 0);
        Assert.Equal(1d, lowest.DelayMs);
        Assert.Equal(0d, lowest.Feedback);
        Assert.Equal(0d, lowest.Mix);
        var highest = new PlaybackDelaySettings(true, 2000, .9, 1);
        Assert.Equal(2000d, highest.DelayMs);
        Assert.Equal(.9, highest.Feedback);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, .99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, 2000.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(false, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, feedback: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, feedback: .91));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, feedback: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, feedback: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, mix: double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new PlaybackDelaySettings(true);
        Assert.Throws<ArgumentNullException>(() => new PlaybackDelay(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(48000, 3, settings));

        var stereo = new PlaybackDelay(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { PlaybackDelaySettings.Off, new PlaybackDelaySettings(false, 1, .9, 1), new PlaybackDelaySettings(true, 1, .9, 0) })
        {
            var delay = new PlaybackDelay(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            delay.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    [InlineData(44100, 1d, 44)]
    [InlineData(48000, 1d, 48)]
    [InlineData(44100, 5d, 221)]
    [InlineData(44100, 10d, 441)]
    [InlineData(44100, 22.68, 1000)]
    [InlineData(48000, 350d, 16800)]
    [InlineData(44100, 2000d, 88200)]
    [InlineData(48000, 2000d, 96000)]
    public void DelayIsRoundedToWholeFrames(int rate, double delayMs, int expectedFrames)
    {
        // 5 ms a 44,1 kHz são exatamente 220,5 quadros: o meio arredonda para longe do zero.
        Assert.Equal(expectedFrames, new PlaybackDelay(rate, 2, new PlaybackDelaySettings(true, delayMs)).DelayFrames);
    }

    [Fact]
    public void SingleRepetitionWithoutFeedbackRepeatsTheImpulseOnce()
    {
        // 10 ms a 48 kHz são 480 quadros; sem realimentação há uma única repetição.
        const double mix = .4;
        var pcm = new float[2000];
        pcm[0] = 1;

        new PlaybackDelay(48000, 1, new PlaybackDelaySettings(true, 10, 0, mix)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = n switch { 0 => (float)(1 - mix), 480 => (float)mix, _ => 0f };
            Assert.Equal(expected, pcm[n]);
        }
    }

    [Fact]
    public void FeedbackRepeatsDecayGeometricallyAndChannelsStaySeparate()
    {
        // 5 ms a 44,1 kHz dão 221 quadros. Impulso só no esquerdo, realimentação 0,5 e mix 1:
        // a k-ésima repetição vale 0,5^(k − 1), exato em binário; o direito continua em silêncio.
        const int delayFrames = 221;
        var pcm = new float[2 * delayFrames * 12];
        pcm[0] = 1;

        new PlaybackDelay(44100, 2, new PlaybackDelaySettings(true, 5, .5, 1)).Process(pcm);

        for (int frame = 0; frame < pcm.Length / 2; frame++)
        {
            int repetition = frame / delayFrames;
            float expected = frame % delayFrames == 0 && repetition > 0 ? 1f / (1 << (repetition - 1)) : 0f;
            Assert.Equal(expected, pcm[2 * frame]);
            Assert.Equal(0f, pcm[2 * frame + 1]);
        }
    }

    [Theory]
    [InlineData(48000, 2, 12.5, .9, .5)]
    [InlineData(44100, 1, 1d, .7, 1d)]
    [InlineData(44100, 2, 73.3, .35, .3)]
    [InlineData(48000, 1, 250d, .6, .8)]
    public void OutputMatchesAnIndependentFeedbackCombReference(int rate, int channels, double delayMs, double feedback, double mix)
    {
        var settings = new PlaybackDelaySettings(true, delayMs, feedback, mix);
        var random = new Random(20261208);
        var input = new float[channels * rate];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.6 - .8);
        var pcm = input.ToArray();

        var delay = new PlaybackDelay(rate, channels, settings);
        delay.Process(pcm);

        var expected = Reference(input, channels, delay.DelayFrames, feedback, mix);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Fact]
    public void ActiveDelaySanitizesInvalidSamplesBeforeTheLine()
    {
        // 1 ms a 48 kHz são 48 quadros; com mix 1 e sem realimentação a saída é só a repetição.
        var pcm = Enumerable.Repeat(.5f, 1000).ToArray();
        pcm[10] = float.NaN;
        pcm[20] = float.NegativeInfinity;
        pcm[30] = 2e12f;

        new PlaybackDelay(48000, 1, new PlaybackDelaySettings(true, 1, 0, 1)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = n < 48 || n is 58 or 68 or 78 ? 0f : .5f;
            Assert.Equal(expected, pcm[n]);
        }
    }

    [Fact]
    public void PeakIsNotLimitedWhenRepetitionsAddInPhase()
    {
        // Contínuo de 0,5 com realimentação 0,9: as repetições somam até 0,5/(1 − 0,9) = 5,
        // dez vezes o pico da entrada. Documentado: a ligação futura precisa de teto depois.
        var pcm = Enumerable.Repeat(.5f, 48 * 200).ToArray();

        new PlaybackDelay(48000, 1, new PlaybackDelaySettings(true, 1, .9, 1)).Process(pcm);

        Assert.InRange(pcm[^1], 4.99f, 5.0001f);
        Assert.True(pcm.Max() <= 5.0001f);
    }

    [Fact]
    public void LongTailsEndInExactSilenceWithoutSubnormals()
    {
        // 1 ms a 44,1 kHz são 44 quadros; com realimentação 0,9 a repetição k vale 0,9^(k − 1).
        // A linha zera valores abaixo de 1e-30: 0,9^656 já fica abaixo, então a última
        // repetição audível no cálculo é a 656ª e tudo depois dela é zero exato.
        const int delayFrames = 44;
        var pcm = new float[delayFrames * 700];
        pcm[0] = 1;

        new PlaybackDelay(44100, 1, new PlaybackDelaySettings(true, 1, .9, 1)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            Assert.False(float.IsSubnormal(pcm[n]), $"subnormal em {n}");
            int repetition = n / delayFrames;
            if (n % delayFrames == 0 && repetition is > 0 and <= 656)
                Assert.True(pcm[n] > 0, $"repetição {repetition} zerada cedo demais");
            else
                Assert.Equal(0f, pcm[n]);
        }
    }

    [Fact]
    public void RepetitionsContinueAcrossBlocksAndResetEmptiesTheLine()
    {
        var settings = new PlaybackDelaySettings(true, 73.3, .6, .45);
        var random = new Random(8);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.8 - .9);

        var whole = input.ToArray();
        new PlaybackDelay(44100, 2, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo segundo de quadros.
        var chunked = input.ToArray();
        var delay = new PlaybackDelay(44100, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            delay.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);

        // Depois do Reset, a linha volta ao silêncio, como num processador recém-criado.
        delay.Reset();
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        delay.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);
    }

    // Pente com realimentação calculado direto pelos índices em double: w[n] = x[n] + f·w[n − D]
    // e y[n] = (1 − mix)·x[n] + mix·w[n − D], com silêncio antes do início.
    private static double[] Reference(float[] input, int channels, int delayFrames, double feedback, double mix)
    {
        var line = new double[input.Length];
        var output = new double[input.Length];
        int offset = delayFrames * channels;
        for (int index = 0; index < input.Length; index++)
        {
            double delayed = index < offset ? 0 : line[index - offset];
            line[index] = input[index] + feedback * delayed;
            output[index] = (1 - mix) * input[index] + mix * delayed;
        }
        return output;
    }
}
