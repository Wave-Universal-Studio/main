using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Teto de saída com lookahead (EFX-I12: limitador de pico que atrasa o áudio para baixar o ganho
// em rampa antes do pico) com PCM sintético, sem dispositivo, rota ou arquivo. Os valores
// esperados da rampa e do release vêm das fórmulas documentadas na classe e foram conferidos por
// emulação em Python contra o cálculo direto (mínimo e média recalculados quadro a quadro).
public sealed class PlaybackLookaheadLimiterTests
{
    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormatsAndLookaheadOutOfRange()
    {
        var settings = new LimiterSettings(true);
        Assert.Throws<ArgumentNullException>(() => new PlaybackLookaheadLimiter(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new PlaybackLookaheadLimiter(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackLookaheadLimiter(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackLookaheadLimiter(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackLookaheadLimiter(48000, 3, settings));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackLookaheadLimiter(48000, 2, settings, .49));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackLookaheadLimiter(48000, 2, settings, 20.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackLookaheadLimiter(48000, 2, settings, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackLookaheadLimiter(48000, 2, settings, double.PositiveInfinity));

        var stereo = new PlaybackLookaheadLimiter(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
        Assert.Equal(0, stereo.LimitedFrames);
        Assert.Equal((float)Math.Pow(10, -1d / 20), stereo.Ceiling);

        // Lookahead em quadros inteiros, meio para longe do zero: 5 ms a 44,1 kHz = 220,5 → 221.
        Assert.Equal(221, stereo.LatencyFrames);
        Assert.Equal(240, new PlaybackLookaheadLimiter(48000, 1, settings).LatencyFrames);
        Assert.Equal(22, new PlaybackLookaheadLimiter(44100, 1, settings, .5).LatencyFrames);
        Assert.Equal(24, new PlaybackLookaheadLimiter(48000, 2, settings, .5).LatencyFrames);
        Assert.Equal(882, new PlaybackLookaheadLimiter(44100, 2, settings, 20).LatencyFrames);
        Assert.Equal(960, new PlaybackLookaheadLimiter(48000, 1, settings, 20).LatencyFrames);

        // Desligado não atrasa.
        Assert.Equal(0, new PlaybackLookaheadLimiter(48000, 2, LimiterSettings.Off, 20).LatencyFrames);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void DisabledLimiterPassesValidSamplesUnchangedWithoutDelayAndSanitizesInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { LimiterSettings.Off, new LimiterSettings(false, -24, 1) })
        {
            var limiter = new PlaybackLookaheadLimiter(rate, channels, settings, 20);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            limiter.Process(pcm);
            limiter.Reset();

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
            Assert.Equal(0, limiter.LimitedFrames);
        }
    }

    [Theory]
    [InlineData(44100, 1, .5)]
    [InlineData(48000, 2, 5)]
    [InlineData(44100, 2, 20)]
    public void SignalThatNeverPassesTheCeilingComesOutDelayedBitForBit(int rate, int channels, double lookaheadMs)
    {
        // Ruído até ±0,89, abaixo do teto de −1 dBFS (0,8913): o ganho fica 1 exato e a saída é a
        // entrada atrasada de L quadros, inclusive o −0; os L primeiros quadros saem em silêncio.
        var random = new Random(11);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.78 - .89);
        input[0] = -0f;
        var pcm = input.ToArray();

        var limiter = new PlaybackLookaheadLimiter(rate, channels, new LimiterSettings(true), lookaheadMs);
        limiter.Process(pcm);

        Assert.Equal(0, limiter.LimitedFrames);
        int delay = limiter.LatencyFrames * channels;
        for (int index = 0; index < delay; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(0f), BitConverter.SingleToInt32Bits(pcm[index]));
        for (int index = delay; index < pcm.Length; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(input[index - delay]), BitConverter.SingleToInt32Bits(pcm[index]));
    }

    [Fact]
    public void ActiveLimiterSanitizesInvalidSamplesBeforeLimiting()
    {
        // NaN e infinito viram silêncio antes do limitador e não contam como pico; ±1e12 ainda é
        // amostra válida e sai no teto, L quadros depois.
        var limiter = new PlaybackLookaheadLimiter(48000, 2, new LimiterSettings(true, -1, 20), .5);
        int delay = limiter.LatencyFrames;
        var pcm = new float[2 * (delay + 3)];
        pcm[0] = float.NaN;
        pcm[1] = .5f;
        pcm[2] = float.PositiveInfinity;
        pcm[3] = 2e12f;
        pcm[4] = -1e12f;

        limiter.Process(pcm);

        Assert.Equal(1, limiter.LimitedFrames);
        Assert.Equal(0f, pcm[2 * delay]);
        Assert.True(pcm[2 * delay + 1] is > 0f and < .5f, $"o pico seguinte já reduz o ganho: {pcm[2 * delay + 1]}");
        Assert.Equal(0f, pcm[2 * delay + 2]);
        Assert.Equal(0f, pcm[2 * delay + 3]);
        Assert.Equal(-limiter.Ceiling, pcm[2 * delay + 4], 1e-6f);
        Assert.True(pcm[2 * delay + 4] >= -limiter.Ceiling);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void GainRampsDownBeforeThePeakReachesTheCeilingThereAndRecoversByRelease(int rate)
    {
        // Mono, teto de −6 dBFS (c = 0,5012), release de 20 ms, lookahead de 5 ms (L quadros):
        // contínuo 0,25 (abaixo do teto), degrau de 1 entre os quadros s = 1.000 e e = 1.500 e
        // 0,25 de novo. O quadro de entrada j sai na posição j + L com ganho
        //   g[j] = 1                                   para j < s − L,
        //   g[j] = 1 − (j − s + L + 1)·(1 − c)/(L + 1)  para s − L ≤ j ≤ s (rampa em L + 1 quadros),
        //   g[j] = c                                   para s ≤ j < e,
        //   g[j] = 1 + (c − 1)·r^(j − e + 1)            para j ≥ e (release, r = e^(−1/(0,02·taxa))).
        const int start = 1000, end = 1500, frames = 5000;
        double c = Math.Pow(10, -6d / 20);
        double r = Math.Exp(-1 / (20 * .001 * rate));
        var input = new float[frames];
        for (int frame = 0; frame < frames; frame++) input[frame] = frame is >= start and < end ? 1f : .25f;
        var pcm = input.ToArray();

        var limiter = new PlaybackLookaheadLimiter(rate, 1, new LimiterSettings(true, -6, 20));
        int lookahead = limiter.LatencyFrames;
        limiter.Process(pcm);

        Assert.Equal(end - start, limiter.LimitedFrames);
        for (int frame = 0; frame < lookahead; frame++) Assert.Equal(0f, pcm[frame]);

        double maximumDrop = (1 - c) / (lookahead + 1);
        double previousGain = 1;
        for (int j = 0; j + lookahead < frames; j++)
        {
            double expected = j < start - lookahead ? 1
                : j <= start ? 1 - (j - start + lookahead + 1) * (1 - c) / (lookahead + 1)
                : j < end ? c
                : 1 + (c - 1) * Math.Pow(r, j - end + 1);
            float output = pcm[j + lookahead];
            Assert.Equal(input[j] * expected, output, 1e-7);
            Assert.True(MathF.Abs(output) <= limiter.Ceiling);

            // A queda do ganho por quadro nunca passa de (1 − c)/(L + 1): sem corte da forma de onda.
            double gain = output / input[j];
            Assert.True(previousGain - gain <= maximumDrop + 1e-6, $"queda {previousGain - gain} no quadro {j}");
            previousGain = gain;
        }

        // Sem lookahead (EFX-I6), o mesmo degrau derruba o ganho de 1 para c num único quadro.
        var immediate = input.ToArray();
        new PlaybackOutputLimiter(rate, 1, new LimiterSettings(true, -6, 20)).Process(immediate);
        Assert.Equal(.25f, immediate[start - 1]);
        Assert.Equal(c, immediate[start], 1e-7);
        Assert.True(1 - immediate[start] / input[start] > 100 * maximumDrop);
    }

    [Theory]
    [InlineData(0d, .5)]
    [InlineData(-1d, 5)]
    [InlineData(-24d, 20)]
    public void DelayAndReverbChainStaysWithinTheCeiling(double ceilingDb, double lookaheadMs)
    {
        // Ruído forte (±4) por delay com realimentação máxima e reverb longo, estéreo a 44,1 kHz,
        // mais picos isolados de ±1e12: sem o limitador o pico passa do teto; com ele, toda amostra
        // fica dentro de ±teto, finita.
        const int rate = 44100;
        var random = new Random(5);
        var pcm = new float[2 * rate];
        for (int index = 0; index < pcm.Length; index++) pcm[index] = (float)(random.NextDouble() * 8 - 4);

        new PlaybackDelay(rate, 2, new PlaybackDelaySettings(true, 120, PlaybackDelaySettings.MaximumFeedback, .5, 4000, true)).Process(pcm);
        new PlaybackReverb(rate, 2, new PlaybackReverbSettings(true, 20, 1.5, 6, null, .7, .5)).Process(pcm);
        pcm[1001] = 1e12f;
        pcm[30000] = -1e12f;
        var limiter = new PlaybackLookaheadLimiter(rate, 2, new LimiterSettings(true, ceilingDb, 50), lookaheadMs);
        Assert.True(pcm.Max(MathF.Abs) > limiter.Ceiling);

        limiter.Process(pcm);

        Assert.True(limiter.LimitedFrames > 0);
        foreach (float sample in pcm)
        {
            Assert.True(float.IsFinite(sample));
            Assert.True(MathF.Abs(sample) <= limiter.Ceiling, $"amostra {sample} acima do teto {limiter.Ceiling}");
        }
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void StereoPeakUsesTheSameGainOnBothChannelsAndMonoOnlyItsOwnChannel(int rate)
    {
        // Quadro (0,5; −2) com teto de −1 dBFS: no quadro do pico o ganho é teto/2 nos dois canais,
        // então o direito sai no teto e o esquerdo com um quarto dele (a imagem não se desloca).
        double ceiling = Math.Pow(10, -1d / 20);
        var limiter = new PlaybackLookaheadLimiter(rate, 2, new LimiterSettings(true, -1, 20), .5);
        int delay = limiter.LatencyFrames;
        var pcm = new float[2 * (delay + 1)];
        pcm[0] = .5f;
        pcm[1] = -2f;

        limiter.Process(pcm);

        Assert.Equal(.5 * (ceiling / 2), pcm[2 * delay], 1e-7);
        Assert.Equal(-limiter.Ceiling, pcm[2 * delay + 1], 1e-6f);
        Assert.True(pcm[2 * delay + 1] >= -limiter.Ceiling);
        Assert.Equal(1, limiter.LimitedFrames);

        // Em mono, o mesmo pico só no canal leva o próprio canal ao teto.
        var mono = new PlaybackLookaheadLimiter(rate, 1, new LimiterSettings(true, -1, 20), .5);
        var single = new float[delay + 2];
        single[0] = -2f;
        single[1] = .5f;
        mono.Process(single);
        Assert.Equal(-mono.Ceiling, single[delay], 1e-6f);
        Assert.True(single[delay + 1] is > 0f and < .5f);
        Assert.Equal(1, mono.LimitedFrames);
    }

    [Fact]
    public void MonoMatchesTheLeftChannelOfStereoWithASilentRight()
    {
        var random = new Random(9);
        var mono = new float[48000];
        for (int index = 0; index < mono.Length; index++) mono[index] = (float)(random.NextDouble() * 3 - 1.5);
        var stereo = new float[2 * mono.Length];
        for (int frame = 0; frame < mono.Length; frame++) stereo[2 * frame] = mono[frame];

        var settings = new LimiterSettings(true, -3, 35);
        new PlaybackLookaheadLimiter(48000, 1, settings, 3).Process(mono);
        new PlaybackLookaheadLimiter(48000, 2, settings, 3).Process(stereo);

        for (int frame = 0; frame < mono.Length; frame++)
        {
            Assert.Equal(mono[frame], stereo[2 * frame]);
            Assert.Equal(0f, stereo[2 * frame + 1]);
        }
    }

    [Fact]
    public void LimiterContinuesAcrossBlocksAndResetsLikeANewInstance()
    {
        var settings = new LimiterSettings(true, -3, 50);
        var random = new Random(13);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 3.6 - 1.8);

        double ceiling = Math.Pow(10, -3d / 20);
        int overCeiling = 0;
        for (int frame = 0; frame < input.Length / 2; frame++)
            if (Math.Max(Math.Abs(input[2 * frame]), Math.Abs(input[2 * frame + 1])) > ceiling) overCeiling++;

        var whole = input.ToArray();
        var reference = new PlaybackLookaheadLimiter(44100, 2, settings);
        reference.Process(whole);
        Assert.Equal(overCeiling, reference.LimitedFrames);

        // Blocos de tamanhos variados, incluindo vazio e menores que o lookahead, cobrem o mesmo
        // segundo de quadros.
        var chunked = input.ToArray();
        var limiter = new PlaybackLookaheadLimiter(44100, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7, 256, 257];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            limiter.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);
        Assert.Equal(reference.LimitedFrames, limiter.LimitedFrames);

        // Depois do Reset, linha de atraso, ganho e contador voltam ao estado inicial.
        limiter.Reset();
        Assert.Equal(0, limiter.LimitedFrames);
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        limiter.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);
    }

    // Medição exata de alocação em subprocesso (AllocationIsolation), como os demais ensaios exatos.
    [Fact]
    public Task ProcessAndResetAllocateNothing() =>
        AllocationIsolation.Run<PlaybackLookaheadLimiterTests>(MeasureAllocation, TestContext.Current.CancellationToken);

    private static void MeasureAllocation()
    {
        var random = new Random(17);
        var block = new float[2 * 4096];
        for (int index = 0; index < block.Length; index++) block[index] = (float)(random.NextDouble() * 4 - 2);
        var limiter = new PlaybackLookaheadLimiter(48000, 2, new LimiterSettings(true, -6, 30), 20);

        limiter.Process(block.ToArray());
        var work = block.ToArray();
        long before = GC.GetAllocatedBytesForCurrentThread();
        limiter.Process(work);
        limiter.Reset();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(0, limiter.LimitedFrames);
    }
}
