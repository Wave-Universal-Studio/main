using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Teto de saída dos efeitos de reprodução (EFX-I6: limitador de pico depois do delay e do
// reverb) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class PlaybackOutputLimiterTests
{
    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormatsAndSettingsValidateTheirRanges()
    {
        var settings = new LimiterSettings(true);
        Assert.Throws<ArgumentNullException>(() => new PlaybackOutputLimiter(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new PlaybackOutputLimiter(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackOutputLimiter(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackOutputLimiter(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackOutputLimiter(48000, 3, settings));

        var stereo = new PlaybackOutputLimiter(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
        Assert.Equal(0, stereo.LimitedFrames);

        // Teto padrão de −1 dBFS e extremos de −24 e 0 dBFS, convertidos para float.
        Assert.Equal((float)Math.Pow(10, -1d / 20), stereo.Ceiling);
        Assert.Equal((float)Math.Pow(10, -24d / 20), new PlaybackOutputLimiter(48000, 1, new LimiterSettings(true, -24, 1)).Ceiling);
        Assert.Equal(1f, new PlaybackOutputLimiter(48000, 1, new LimiterSettings(true, 0, 500)).Ceiling);

        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(true, ceilingDb: -24.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(true, ceilingDb: .01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(false, ceilingDb: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(true, releaseMs: .99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LimiterSettings(true, releaseMs: 500.01));
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void DisabledLimiterPassesValidSamplesUnchangedAndSanitizesInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { LimiterSettings.Off, new LimiterSettings(false, -24, 1) })
        {
            var limiter = new PlaybackOutputLimiter(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            limiter.Process(pcm);
            limiter.Reset();

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
            Assert.Equal(0, limiter.LimitedFrames);
        }
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void SignalThatNeverPassesTheCeilingComesOutBitForBit(int rate, int channels)
    {
        // Ruído até ±0,89, abaixo do teto de −1 dBFS (0,8913): o ganho fica 1 e nada muda,
        // inclusive o −0.
        var random = new Random(11);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.78 - .89);
        input[0] = -0f;
        var pcm = input.ToArray();

        var limiter = new PlaybackOutputLimiter(rate, channels, new LimiterSettings(true));
        limiter.Process(pcm);

        Assert.Equal(0, limiter.LimitedFrames);
        for (int index = 0; index < pcm.Length; index++)
            Assert.Equal(BitConverter.SingleToInt32Bits(input[index]), BitConverter.SingleToInt32Bits(pcm[index]));
    }

    [Fact]
    public void ActiveLimiterSanitizesInvalidSamplesBeforeLimiting()
    {
        // NaN e infinito viram silêncio antes do limitador e não contam como pico; ±1e12 ainda é
        // amostra válida e sai no teto.
        var limiter = new PlaybackOutputLimiter(48000, 2, new LimiterSettings(true, -1, 20));
        float[] pcm = [float.NaN, .5f, float.PositiveInfinity, -.25f, float.NegativeInfinity, 2e12f];

        limiter.Process(pcm);

        Assert.Equal(new[] { 0f, .5f, 0f, -.25f, 0f, 0f }, pcm);
        Assert.Equal(0, limiter.LimitedFrames);

        float[] huge = [-1e12f, 0];
        limiter.Process(huge);
        Assert.Equal(-limiter.Ceiling, huge[0]);
        Assert.Equal(0f, huge[1]);
        Assert.Equal(1, limiter.LimitedFrames);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void StereoPeakIsCaughtImmediatelyWithTheSameGainOnBothChannels(int rate)
    {
        // Quadro (0,5; −2) com teto de −1 dBFS: o ganho é teto/2 nos dois canais, então o direito
        // sai exatamente no teto e o esquerdo com um quarto dele (a imagem não se desloca).
        double ceiling = Math.Pow(10, -1d / 20);
        var limiter = new PlaybackOutputLimiter(rate, 2, new LimiterSettings(true, -1, 20));
        float[] pcm = [.5f, -2f];

        limiter.Process(pcm);

        Assert.Equal((float)(.5 * (ceiling / 2)), pcm[0]);
        Assert.Equal(-limiter.Ceiling, pcm[1]);
        Assert.Equal(1, limiter.LimitedFrames);

        // Em mono, o mesmo pico só no canal leva o próprio canal ao teto.
        var mono = new PlaybackOutputLimiter(rate, 1, new LimiterSettings(true, -1, 20));
        float[] single = [-2f, .5f];
        mono.Process(single);
        Assert.Equal(-mono.Ceiling, single[0]);
        Assert.True(single[1] < .5f);
        Assert.Equal(1, mono.LimitedFrames);
    }

    [Fact]
    public void GainRecoversExponentiallyAfterAPeak()
    {
        // Mono a 48 kHz, teto de −6 dBFS e release de 20 ms: o pico 2 leva o ganho a g0 = teto/2;
        // o contínuo 0,25 que vem depois está abaixo do teto e sai com
        // 0,25·(1 + (g0 − 1)·r^k), r = e^(−1/(0,02·48.000)), crescendo sem chegar a 0,25.
        const int frames = 2000;
        double ceiling = Math.Pow(10, -6d / 20);
        double g0 = ceiling / 2;
        double r = Math.Exp(-1 / (20 * .001 * 48000));
        var pcm = new float[1 + frames];
        pcm[0] = 2;
        for (int frame = 1; frame <= frames; frame++) pcm[frame] = .25f;

        var limiter = new PlaybackOutputLimiter(48000, 1, new LimiterSettings(true, -6, 20));
        limiter.Process(pcm);

        Assert.Equal(limiter.Ceiling, pcm[0]);
        Assert.Equal(1, limiter.LimitedFrames);
        for (int k = 1; k <= frames; k++)
        {
            Assert.Equal(.25 * (1 + (g0 - 1) * Math.Pow(r, k)), pcm[k], 1e-7);
            Assert.True(pcm[k] >= pcm[k - 1] || k == 1);
            Assert.True(pcm[k] < .25f);
        }
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-1d)]
    [InlineData(-24d)]
    public void DelayAndReverbChainStaysWithinTheCeiling(double ceilingDb)
    {
        // Ruído forte (±4) por delay com realimentação máxima e reverb longo, estéreo a 44,1 kHz:
        // sem o limitador o pico passa do teto; com ele, toda amostra fica dentro de ±teto, finita.
        const int rate = 44100;
        var random = new Random(5);
        var pcm = new float[2 * rate];
        for (int index = 0; index < pcm.Length; index++) pcm[index] = (float)(random.NextDouble() * 8 - 4);

        new PlaybackDelay(rate, 2, new PlaybackDelaySettings(true, 120, PlaybackDelaySettings.MaximumFeedback, .5, 4000, true)).Process(pcm);
        new PlaybackReverb(rate, 2, new PlaybackReverbSettings(true, 20, 1.5, 6, null, .7, .5)).Process(pcm);
        var limiter = new PlaybackOutputLimiter(rate, 2, new LimiterSettings(true, ceilingDb, 50));
        Assert.True(pcm.Max(MathF.Abs) > limiter.Ceiling);

        limiter.Process(pcm);

        Assert.True(limiter.LimitedFrames > 0);
        foreach (float sample in pcm)
        {
            Assert.True(float.IsFinite(sample));
            Assert.True(MathF.Abs(sample) <= limiter.Ceiling, $"amostra {sample} acima do teto {limiter.Ceiling}");
        }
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
        new PlaybackOutputLimiter(48000, 1, settings).Process(mono);
        new PlaybackOutputLimiter(48000, 2, settings).Process(stereo);

        for (int frame = 0; frame < mono.Length; frame++)
        {
            Assert.Equal(mono[frame], stereo[2 * frame]);
            Assert.Equal(0f, stereo[2 * frame + 1]);
        }
    }

    [Fact]
    public void LimiterContinuesAcrossBlocksResetsAndDoesNotAllocate()
    {
        var settings = new LimiterSettings(true, -3, 50);
        var random = new Random(13);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 3.6 - 1.8);

        var whole = input.ToArray();
        var reference = new PlaybackOutputLimiter(44100, 2, settings);
        reference.Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo segundo de quadros.
        var chunked = input.ToArray();
        var limiter = new PlaybackOutputLimiter(44100, 2, settings);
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
        Assert.True(limiter.LimitedFrames > 0);

        // Depois do Reset, o ganho volta a 1 e o contador zera, como num limitador recém-criado.
        limiter.Reset();
        Assert.Equal(0, limiter.LimitedFrames);
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        limiter.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);

        // Nem o Process nem o Reset alocam.
        var block = input.AsSpan(0, 2 * 4096).ToArray();
        limiter.Process(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        limiter.Process(block);
        limiter.Reset();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
