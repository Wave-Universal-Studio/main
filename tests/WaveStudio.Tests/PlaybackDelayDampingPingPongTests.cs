using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Damping (passa-baixas na realimentação) e ping-pong do delay de reprodução (EFX-I2) com PCM
// sintético, sem dispositivo, rota ou arquivo.
public sealed class PlaybackDelayDampingPingPongTests
{
    [Fact]
    public void DampingAndPingPongAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.Null(PlaybackDelaySettings.Off.DampingHz);
        Assert.False(PlaybackDelaySettings.Off.PingPong);
        Assert.Null(new PlaybackDelaySettings(true).DampingHz);
        Assert.False(new PlaybackDelaySettings(true).PingPong);

        var lowest = new PlaybackDelaySettings(true, dampingHz: 500, pingPong: true);
        Assert.Equal(500d, lowest.DampingHz ?? double.NaN);
        Assert.True(lowest.PingPong);
        Assert.True(lowest.IsActive);
        Assert.Equal(10000d, new PlaybackDelaySettings(false, 2000, .9, 1, 10000).DampingHz ?? double.NaN);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, dampingHz: 499.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, dampingHz: 10000.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(false, dampingHz: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, dampingHz: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackDelaySettings(true, dampingHz: double.PositiveInfinity));
    }

    [Fact]
    public void PingPongRequiresStereoEvenWhenInactive()
    {
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(48000, 1, new PlaybackDelaySettings(true, pingPong: true)));
        Assert.Throws<NotSupportedException>(() => new PlaybackDelay(44100, 1, new PlaybackDelaySettings(false, pingPong: true)));
        Assert.Equal(16800, new PlaybackDelay(48000, 2, new PlaybackDelaySettings(true, pingPong: true)).DelayFrames);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void InactiveDampingAndPingPongPassValidSamplesUnchanged(int rate)
    {
        foreach (var settings in new[] { new PlaybackDelaySettings(false, 1, .9, 1, 500, true), new PlaybackDelaySettings(true, 1, .9, 0, 10000, true) })
        {
            var delay = new PlaybackDelay(rate, 2, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            delay.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Fact]
    public void DampingLeavesTheFirstRepetitionCleanAndFiltersTheNextOnes()
    {
        // 10 ms a 48 kHz são 480 quadros. Impulso, realimentação 0,5, mix 1 e damping de 1 kHz:
        // a primeira repetição é o impulso intacto em 480; a segunda é 0,5 vezes a resposta ao
        // impulso do passa-baixas, 0,5·a·(1 − a)^j a partir de 960, com a = 1 − e^(−2π·1000/48000).
        const int delayFrames = 480;
        double a = 1 - Math.Exp(-2 * Math.PI * 1000 / 48000);
        var pcm = new float[3 * delayFrames];
        pcm[0] = 1;

        new PlaybackDelay(48000, 1, new PlaybackDelaySettings(true, 10, .5, 1, 1000)).Process(pcm);

        for (int n = 0; n < 2 * delayFrames; n++)
            Assert.Equal(n == delayFrames ? 1f : 0f, pcm[n]);
        for (int j = 0; j < delayFrames; j++)
            Assert.Equal(.5 * a * Math.Pow(1 - a, j), pcm[2 * delayFrames + j], 1e-7);
        Assert.InRange(pcm[2 * delayFrames], .0613f, .0614f);
    }

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(1f, 1f)]
    public void PingPongAlternatesSidesStartingOnTheLeft(float left, float right)
    {
        // 5 ms a 44,1 kHz dão 221 quadros. Realimentação 0,5 e mix 0,5: o original fica no
        // próprio lado com metade do nível; a média (L + R)/2 repete à esquerda em D, à direita
        // em 2D, à esquerda em 3D e assim por diante, cada repetição 0,5 vez a anterior (exato).
        const int delayFrames = 221;
        var pcm = new float[2 * delayFrames * 10];
        pcm[0] = left;
        pcm[1] = right;

        new PlaybackDelay(44100, 2, new PlaybackDelaySettings(true, 5, .5, .5, pingPong: true)).Process(pcm);

        float average = (left + right) / 2;
        for (int frame = 0; frame < pcm.Length / 2; frame++)
        {
            int repetition = frame / delayFrames;
            float expectedLeft = 0, expectedRight = 0;
            if (frame == 0)
            {
                expectedLeft = .5f * left;
                expectedRight = .5f * right;
            }
            else if (frame % delayFrames == 0)
            {
                float value = .5f * average / (1 << (repetition - 1));
                if (repetition % 2 == 1) expectedLeft = value;
                else expectedRight = value;
            }
            Assert.Equal(expectedLeft, pcm[2 * frame]);
            Assert.Equal(expectedRight, pcm[2 * frame + 1]);
        }
    }

    [Fact]
    public void PingPongSanitizesInvalidSamplesBeforeTheAverage()
    {
        // 1 ms a 48 kHz são 48 quadros; mix 1, sem realimentação: a esquerda repete a média
        // (L + R)/2 e a direita fica em silêncio. Onde o direito era inválido, ele vale zero e a
        // média cai de 0,5 para 0,25.
        var pcm = new float[2 * 1000];
        for (int frame = 0; frame < 1000; frame++) pcm[2 * frame] = pcm[2 * frame + 1] = .5f;
        pcm[2 * 10 + 1] = float.NaN;
        pcm[2 * 20 + 1] = float.NegativeInfinity;
        pcm[2 * 30 + 1] = 2e12f;

        new PlaybackDelay(48000, 2, new PlaybackDelaySettings(true, 1, 0, 1, pingPong: true)).Process(pcm);

        for (int frame = 0; frame < 1000; frame++)
        {
            float expected = frame < 48 ? 0f : frame is 58 or 68 or 78 ? .25f : .5f;
            Assert.Equal(expected, pcm[2 * frame]);
            Assert.Equal(0f, pcm[2 * frame + 1]);
        }
    }

    [Theory]
    [InlineData(48000, 1, 12.5, .9, .5, 2000d, false)]
    [InlineData(44100, 2, 73.3, .7, 1d, 500d, false)]
    [InlineData(44100, 2, 1d, .35, .3, 0d, true)]
    [InlineData(48000, 2, 250d, .9, .8, 10000d, true)]
    public void OutputMatchesAnIndependentReference(int rate, int channels, double delayMs, double feedback, double mix, double dampingHz, bool pingPong)
    {
        // dampingHz 0 nos dados do teste significa sem damping.
        double? damping = dampingHz > 0 ? dampingHz : null;
        var settings = new PlaybackDelaySettings(true, delayMs, feedback, mix, damping, pingPong);
        var random = new Random(20261208 + rate + channels);
        var input = new float[channels * rate];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.6 - .8);
        var pcm = input.ToArray();

        var delay = new PlaybackDelay(rate, channels, settings);
        delay.Process(pcm);

        double a = damping is double cutoff ? 1 - Math.Exp(-2 * Math.PI * cutoff / rate) : 1;
        var expected = Reference(input, channels, delay.DelayFrames, feedback, mix, a, damping.HasValue, pingPong);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Theory]
    [InlineData(500d)]
    [InlineData(10000d)]
    public void DampingKeepsUnitGainAtDcSoThePeakBoundIsUnchanged(double dampingHz)
    {
        // Contínuo de 0,5 com realimentação 0,9: com ou sem damping (ganho 1 no contínuo), as
        // repetições convergem para 0,5/(1 − 0,9) = 5 e não passam disso. O pico continua sem
        // limitação aqui; a ligação futura precisa de teto depois.
        var pcm = Enumerable.Repeat(.5f, 48 * 400).ToArray();

        new PlaybackDelay(48000, 1, new PlaybackDelaySettings(true, 1, .9, 1, dampingHz)).Process(pcm);

        Assert.InRange(pcm[^1], 4.999f, 5.0001f);
        Assert.True(pcm.Max() <= 5.0001f);
    }

    [Fact]
    public void DampedTailsEndInExactSilenceWithoutSubnormals()
    {
        // 1 ms a 44,1 kHz são 44 quadros; realimentação 0,9 e damping de 2 kHz. A linha e o
        // filtro zeram valores abaixo de 1e-30: na emulação numérica do algoritmo o último valor
        // diferente de zero fica perto do quadro 29.169 (663ª repetição). O teste aceita folga:
        // ainda há cauda depois de 600 repetições e tudo é zero exato a partir de 700.
        const int delayFrames = 44;
        var pcm = new float[delayFrames * 800];
        pcm[0] = 1;

        new PlaybackDelay(44100, 1, new PlaybackDelaySettings(true, 1, .9, 1, 2000)).Process(pcm);

        Assert.All(pcm, sample => Assert.False(float.IsSubnormal(sample)));
        Assert.Contains(pcm.AsSpan(delayFrames * 600, delayFrames * 50).ToArray(), sample => sample != 0);
        Assert.All(pcm.AsSpan(delayFrames * 700).ToArray(), sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void DampedPingPongContinuesAcrossBlocksAndResetClearsTheFilter()
    {
        var settings = new PlaybackDelaySettings(true, 73.3, .6, .45, 1500, true);
        var random = new Random(9);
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

        // Depois do Reset, a linha e o filtro voltam ao silêncio, como num processador recém-criado.
        delay.Reset();
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        delay.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);
    }

    // Referência em double pelos índices, montada por canal e por quadro em vetores inteiros:
    // w guarda a entrada da linha, d[n] = w[n − D] (silêncio antes do início), z é d filtrado
    // (z[n] = z[n − 1] + a·(d[n] − z[n − 1]), ou z = d sem damping). Sem ping-pong,
    // w_c[n] = x_c[n] + f·z_c[n]; com ping-pong, w_L[n] = (x_L[n] + x_R[n])/2 + f·z_R[n] e
    // w_R[n] = f·z_L[n]. Saída: (1 − mix)·x_c[n] + mix·d_c[n].
    private static double[] Reference(float[] input, int channels, int delayFrames, double feedback, double mix,
        double a, bool damping, bool pingPong)
    {
        int frames = input.Length / channels;
        var w = new double[channels, frames];
        var d = new double[channels, frames];
        var z = new double[channels, frames];
        var output = new double[input.Length];
        for (int n = 0; n < frames; n++)
        {
            for (int c = 0; c < channels; c++)
            {
                d[c, n] = n < delayFrames ? 0 : w[c, n - delayFrames];
                double previous = n == 0 ? 0 : z[c, n - 1];
                z[c, n] = damping ? previous + a * (d[c, n] - previous) : d[c, n];
            }
            if (pingPong)
            {
                w[0, n] = (input[2 * n] + (double)input[2 * n + 1]) / 2 + feedback * z[1, n];
                w[1, n] = feedback * z[0, n];
            }
            else
            {
                for (int c = 0; c < channels; c++) w[c, n] = input[channels * n + c] + feedback * z[c, n];
            }
            for (int c = 0; c < channels; c++)
                output[channels * n + c] = (1 - mix) * input[channels * n + c] + mix * d[c, n];
        }
        return output;
    }
}
