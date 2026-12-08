using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Cauda difusa do reverb de reprodução (EFX-I4) com PCM sintético, sem dispositivo, rota ou
// arquivo.
public sealed class PlaybackReverbTailTests
{
    // Tabelas da especificação, repetidas aqui para que os testes não dependam das do processador.
    private static readonly double[] LeftCombMs = [29.7, 37.1, 41.1, 43.7];
    private static readonly double[] RightCombMs = [31.3, 35.9, 39.7, 45.1];
    private static readonly double[] LeftAllpassMs = [5, 1.7];
    private static readonly double[] RightAllpassMs = [5.3, 1.9];
    private const double AllpassGain = .7;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        var off = PlaybackReverbTailSettings.Off;
        Assert.False(off.Enabled);
        Assert.False(off.IsActive);
        Assert.Equal(1.5, off.DecaySeconds);
        Assert.Equal(.25, off.Mix);
        Assert.Null(off.DampingHz);
        Assert.False(new PlaybackReverbTailSettings(false, 10, 1, 500).IsActive);
        Assert.False(new PlaybackReverbTailSettings(true, mix: 0).IsActive);
        Assert.True(new PlaybackReverbTailSettings(true).IsActive);

        var lowest = new PlaybackReverbTailSettings(true, .2, 0, 500);
        Assert.Equal(.2, lowest.DecaySeconds);
        Assert.Equal(0d, lowest.Mix);
        Assert.Equal(500d, lowest.DampingHz ?? double.NaN);
        var highest = new PlaybackReverbTailSettings(true, 10, 1, 10000);
        Assert.Equal(10d, highest.DecaySeconds);
        Assert.Equal(1d, highest.Mix);
        Assert.Equal(10000d, highest.DampingHz ?? double.NaN);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, .19));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, 10.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(false, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, mix: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, dampingHz: 499.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, dampingHz: 10000.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(false, dampingHz: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbTailSettings(true, dampingHz: double.NaN));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new PlaybackReverbTailSettings(true);
        Assert.Throws<ArgumentNullException>(() => new PlaybackReverbTail(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverbTail(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverbTail(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverbTail(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverbTail(48000, 3, settings));

        var stereo = new PlaybackReverbTail(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { PlaybackReverbTailSettings.Off, new PlaybackReverbTailSettings(false, 10, 1, 500), new PlaybackReverbTailSettings(true, .2, 0, 10000) })
        {
            var tail = new PlaybackReverbTail(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            tail.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Fact]
    public void DelaysRoundToWholeFramesAndFeedbacksFollowTheDecay()
    {
        // 5 ms a 44,1 kHz são exatamente 220,5 quadros (221, meio para longe do zero); 29,7 ms a
        // 48 kHz são 1.425,6 (1.426).
        var cases = new (int Rate, int[] LeftComb, int[] RightComb, int[] LeftAllpass, int[] RightAllpass)[]
        {
            (48000, new[] { 1426, 1781, 1973, 2098 }, new[] { 1502, 1723, 1906, 2165 }, new[] { 240, 82 }, new[] { 254, 91 }),
            (44100, new[] { 1310, 1636, 1813, 1927 }, new[] { 1380, 1583, 1751, 1989 }, new[] { 221, 75 }, new[] { 234, 84 }),
        };
        foreach (var (rate, leftComb, rightComb, leftAllpass, rightAllpass) in cases)
        {
            foreach (double decay in new[] { .2, 1.5, 10 })
            {
                var tail = new PlaybackReverbTail(rate, 2, new PlaybackReverbTailSettings(true, decay));

                Assert.Equal(4, tail.LeftCombFrames.Count);
                Assert.Equal(4, tail.RightCombFrames.Count);
                Assert.Equal(4, tail.LeftCombFeedbacks.Count);
                Assert.Equal(4, tail.RightCombFeedbacks.Count);
                Assert.Equal(2, tail.LeftAllpassFrames.Count);
                Assert.Equal(2, tail.RightAllpassFrames.Count);
                for (int comb = 0; comb < 4; comb++)
                {
                    Assert.Equal(leftComb[comb], tail.LeftCombFrames[comb]);
                    Assert.Equal(rightComb[comb], tail.RightCombFrames[comb]);
                    Assert.Equal(Frames(LeftCombMs[comb], rate), leftComb[comb]);
                    Assert.Equal(Frames(RightCombMs[comb], rate), rightComb[comb]);

                    // Cada volta de d quadros perde d/(taxa·decay) dos 60 dB: g^(taxa·decay/d) = 10^−3.
                    AssertFeedback(leftComb[comb], tail.LeftCombFeedbacks[comb], rate, decay);
                    AssertFeedback(rightComb[comb], tail.RightCombFeedbacks[comb], rate, decay);
                }
                for (int stage = 0; stage < 2; stage++)
                {
                    Assert.Equal(leftAllpass[stage], tail.LeftAllpassFrames[stage]);
                    Assert.Equal(rightAllpass[stage], tail.RightAllpassFrames[stage]);
                    Assert.Equal(Frames(LeftAllpassMs[stage], rate), leftAllpass[stage]);
                    Assert.Equal(Frames(RightAllpassMs[stage], rate), rightAllpass[stage]);
                }
            }
        }
    }

    [Fact]
    public void ImpulseReachesTheTailAfterTheShortestCombWithoutCrossingChannels()
    {
        // Impulso só no esquerdo a 48 kHz: o original sai com 1 − mix, há silêncio até o pente
        // mais curto (1.426 quadros) e ali chega (1 − g)/4 do pente, multiplicado por −0,7 em cada
        // passa-tudo (as linhas deles ainda estão vazias): 0,49·mix·(1 − g)/4. O direito fica em
        // silêncio exato. Depois o mesmo só no direito, com o pente mais curto dele (1.502).
        const double mix = .8;
        foreach (int side in new[] { 0, 1 })
        {
            var pcm = new float[2 * 3000];
            pcm[side] = 1;
            var tail = new PlaybackReverbTail(48000, 2, new PlaybackReverbTailSettings(true, 1.5, mix));
            tail.Process(pcm);

            int shortest = side == 0 ? 1426 : 1502;
            double feedback = side == 0 ? tail.LeftCombFeedbacks[0] : tail.RightCombFeedbacks[0];
            Assert.Equal(1 - mix, pcm[side], 1e-7);
            for (int frame = 1; frame < shortest; frame++) Assert.Equal(0f, pcm[2 * frame + side]);
            Assert.Equal(AllpassGain * AllpassGain * mix * (1 - feedback) / 4, pcm[2 * shortest + side], 1e-7);
            for (int frame = 0; frame < 3000; frame++) Assert.Equal(0f, pcm[2 * frame + 1 - side]);
        }
    }

    [Fact]
    public void MonoMatchesTheLeftChannelOfStereo()
    {
        var random = new Random(41);
        var mono = new float[44100];
        for (int n = 0; n < mono.Length; n++) mono[n] = (float)(random.NextDouble() * 1.6 - .8);
        var stereo = new float[2 * mono.Length];
        for (int n = 0; n < mono.Length; n++) stereo[2 * n] = mono[n];
        var settings = new PlaybackReverbTailSettings(true, .8, .6, 4000);

        new PlaybackReverbTail(44100, 1, settings).Process(mono);
        new PlaybackReverbTail(44100, 2, settings).Process(stereo);

        for (int n = 0; n < mono.Length; n++) Assert.Equal(stereo[2 * n], mono[n]);
    }

    [Theory]
    [InlineData(48000, 2, 1.5, .3, 0d)]
    [InlineData(44100, 1, .2, 1d, 500d)]
    [InlineData(44100, 2, 10d, .6, 10000d)]
    [InlineData(48000, 1, 2.7, .8, 2500d)]
    public void OutputMatchesAnIndependentReference(int rate, int channels, double decay, double mix, double dampingHz)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        var random = new Random(20261208);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.6 - .8);
        var pcm = input.ToArray();

        new PlaybackReverbTail(rate, channels, new PlaybackReverbTailSettings(true, decay, mix, damping)).Process(pcm);

        var expected = Reference(input, channels, rate, decay, mix, damping);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Fact]
    public void ActiveTailSanitizesInvalidSamplesBeforeTheLines()
    {
        var input = Enumerable.Repeat(.5f, 2 * 8000).ToArray();
        input[20] = float.NaN;
        input[41] = float.NegativeInfinity;
        input[600] = 2e12f;
        var sanitized = input.Select(sample => PreviewDsp.IsValidSample(sample) ? sample : 0f).ToArray();
        var pcm = input.ToArray();

        new PlaybackReverbTail(48000, 2, new PlaybackReverbTailSettings(true, 1, .7, 3000)).Process(pcm);

        var expected = Reference(sanitized, 2, 48000, 1, .7, 3000);
        for (int index = 0; index < pcm.Length; index++)
        {
            Assert.True(float.IsFinite(pcm[index]));
            Assert.Equal(expected[index], pcm[index], 1e-6);
        }
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(500d)]
    [InlineData(10000d)]
    public void ConstantInputSettlesAtItsOwnLevel(double dampingHz)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        // Contínuo de 0,5 com mix 1 e decay 0,3 s a 48 kHz: silêncio até o pente mais curto e,
        // depois que a cauda se forma, o mesmo 0,5 (ganho 1 no contínuo, com ou sem damping).
        var pcm = Enumerable.Repeat(.5f, 2 * 48000).ToArray();

        new PlaybackReverbTail(48000, 1, new PlaybackReverbTailSettings(true, .3, 1, damping)).Process(pcm);

        for (int n = 0; n < 1426; n++) Assert.Equal(0f, pcm[n]);
        Assert.NotEqual(0f, pcm[1426]);
        for (int n = 72000; n < pcm.Length; n++) Assert.Equal(.5, pcm[n], 1e-6);
    }

    [Theory]
    [InlineData(.5)]
    [InlineData(2d)]
    public void ImpulseEnergyFallsThirtyDecibelsInHalfTheDecay(double decay)
    {
        // Todos os pentes caem 60 dB em `decay`; em metade dele a energia de uma janela de 50 ms
        // cai 30 dB (conferido com folga de 1,5 dB pelas posições discretas dos ecos). Com damping
        // de 2 kHz os agudos caem mais rápido e a energia total cai mais.
        double plain = ImpulseEnergyDropDb(decay, null);
        double damped = ImpulseEnergyDropDb(decay, 2000);

        Assert.InRange(plain, -31.5, -28.5);
        Assert.True(damped < plain - 1.5, $"com damping {damped:F2} dB, sem {plain:F2} dB");
    }

    [Theory]
    [InlineData(10d, 0d)]
    [InlineData(.2, 500d)]
    public void OutputStaysFiniteAndBelowTheDocumentedBound(double decay, double dampingHz)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        // Pentes nunca passam do pico da entrada e cada passa-tudo soma até 1 + 2·0,7 = 2,4 vezes:
        // com mix 1, ruído de pico 1 nunca passa de 5,76.
        var random = new Random(77);
        var pcm = new float[2 * 44100];
        for (int index = 0; index < pcm.Length; index++) pcm[index] = (float)(random.NextDouble() * 2 - 1);

        new PlaybackReverbTail(44100, 2, new PlaybackReverbTailSettings(true, decay, 1, damping)).Process(pcm);

        foreach (float sample in pcm)
        {
            Assert.True(float.IsFinite(sample));
            Assert.True(Math.Abs(sample) <= 5.76 + 1e-6);
        }
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(3000d)]
    public void TailReturnsToExactSilenceWithoutSubnormals(double dampingHz)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        // Ruído nos primeiros 2.000 quadros e depois silêncio, estéreo a 44,1 kHz com decay 0,2 s:
        // a cauda dura, mas os valores abaixo de 1e-30 viram zero exato (cerca de 2 s depois);
        // o último segundo dos 4 s é silêncio exato e nenhuma amostra fica subnormal.
        const int noisyFrames = 2000;
        const int rate = 44100;
        var random = new Random(3);
        var pcm = new float[2 * 4 * rate];
        for (int index = 0; index < 2 * noisyFrames; index++) pcm[index] = (float)(random.NextDouble() * 1.6 - .8);

        new PlaybackReverbTail(rate, 2, new PlaybackReverbTailSettings(true, .2, .7, damping)).Process(pcm);

        Assert.NotEqual(0f, pcm[2 * (noisyFrames + rate / 2)]);
        Assert.NotEqual(0f, pcm[2 * (noisyFrames + rate / 2) + 1]);
        for (int index = 0; index < pcm.Length; index++)
        {
            Assert.False(float.IsSubnormal(pcm[index]), $"subnormal em {index}");
            if (index >= 2 * 3 * rate) Assert.Equal(0f, pcm[index]);
        }
    }

    [Fact]
    public void TailContinuesAcrossBlocksAndResetEmptiesTheLines()
    {
        var settings = new PlaybackReverbTailSettings(true, 1.37, .55, 6000);
        var random = new Random(8);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.8 - .9);

        var whole = input.ToArray();
        new PlaybackReverbTail(44100, 2, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo segundo de quadros.
        var chunked = input.ToArray();
        var tail = new PlaybackReverbTail(44100, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            tail.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);

        // Depois do Reset, linhas e filtros voltam ao silêncio, como num processador recém-criado.
        tail.Reset();
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        tail.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);
    }

    private static void AssertFeedback(int frames, double feedback, int rate, double decay)
    {
        Assert.True(feedback > 0 && feedback < 1, $"realimentação {feedback} fora de (0, 1)");
        Assert.Equal(-60d, 20 * Math.Log10(feedback) * rate * decay / frames, 1e-9);
    }

    private static int Frames(double ms, int rate) =>
        (int)Math.Round(ms * rate / 1000, MidpointRounding.AwayFromZero);

    // Queda, em dB, da energia de uma janela de 50 ms que começa em 150 ms para a janela que
    // começa metade do decay depois, na resposta ao impulso da cauda pura (mix 1, mono, 48 kHz).
    private static double ImpulseEnergyDropDb(double decay, double? damping)
    {
        const int rate = 48000;
        var pcm = new float[(int)(rate * (decay * .75 + .3))];
        pcm[0] = 1;
        new PlaybackReverbTail(rate, 1, new PlaybackReverbTailSettings(true, decay, 1, damping)).Process(pcm);

        int window = rate / 20;
        int first = rate * 15 / 100;
        int second = first + (int)(decay / 2 * rate);
        double early = 0, late = 0;
        for (int n = 0; n < window; n++)
        {
            early += (double)pcm[first + n] * pcm[first + n];
            late += (double)pcm[second + n] * pcm[second + n];
        }
        return 10 * Math.Log10(late / early);
    }

    // Cauda calculada por canal sobre o histórico inteiro, com índices absolutos e silêncio antes
    // do início: pentes w[n] = (1 − g)·x[n] + g·r[n] com g = 0,001^(d/(taxa·decay)) e r o próprio
    // w[n − d] (ou ele passado pelo passa-baixas), média dos quatro, dois passa-tudo
    // v[n] = s[n] + 0,7·v[n − D] com saída v[n − D] − 0,7·v[n], e y = (1 − mix)·x + mix·cauda.
    private static double[] Reference(float[] input, int channels, int rate, double decay, double mix, double? damping)
    {
        var output = new double[input.Length];
        int frames = input.Length / channels;
        double a = damping is double cutoff ? 1 - Math.Exp(-2 * Math.PI * cutoff / rate) : 1;
        for (int channel = 0; channel < channels; channel++)
        {
            double[] combMs = channel == 0 ? LeftCombMs : RightCombMs;
            double[] allpassMs = channel == 0 ? LeftAllpassMs : RightAllpassMs;
            var x = new double[frames];
            for (int n = 0; n < frames; n++) x[n] = input[n * channels + channel];

            var stage = new double[frames];
            foreach (double ms in combMs)
            {
                int d = Frames(ms, rate);
                double g = Math.Pow(.001, (double)d / (rate * decay));
                var w = new double[frames];
                double z = 0;
                for (int n = 0; n < frames; n++)
                {
                    double delayed = n >= d ? w[n - d] : 0;
                    if (damping is not null) z += a * (delayed - z);
                    double feedbackSource = damping is null ? delayed : z;
                    w[n] = (1 - g) * x[n] + g * feedbackSource;
                    stage[n] += delayed / 4;
                }
            }
            foreach (double ms in allpassMs)
            {
                int d = Frames(ms, rate);
                var v = new double[frames];
                var next = new double[frames];
                for (int n = 0; n < frames; n++)
                {
                    double delayed = n >= d ? v[n - d] : 0;
                    v[n] = stage[n] + AllpassGain * delayed;
                    next[n] = delayed - AllpassGain * v[n];
                }
                stage = next;
            }
            for (int n = 0; n < frames; n++) output[n * channels + channel] = (1 - mix) * x[n] + mix * stage[n];
        }
        return output;
    }
}
