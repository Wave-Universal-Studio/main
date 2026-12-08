using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Reflexões iniciais do reverb de reprodução (EFX-I3) com PCM sintético, sem dispositivo, rota
// ou arquivo.
public sealed class PlaybackEarlyReflectionsTests
{
    // Tabela da especificação, repetida aqui para que os testes não dependam da do processador.
    private static readonly double[] LeftMs = [7, 11, 17, 23, 31, 41, 53, 67];
    private static readonly double[] RightMs = [9, 13, 19, 29, 37, 47, 59, 71];
    private static readonly double[] Levels = [1, .84, .71, .6, .5, .42, .35, .3];
    private const double LevelSum = 4.72;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        var off = PlaybackEarlyReflectionsSettings.Off;
        Assert.False(off.Enabled);
        Assert.False(off.IsActive);
        Assert.Equal(1d, off.RoomSize);
        Assert.Equal(.3, off.Mix);
        Assert.False(new PlaybackEarlyReflectionsSettings(false, 2, 1).IsActive);
        Assert.False(new PlaybackEarlyReflectionsSettings(true, mix: 0).IsActive);
        Assert.True(new PlaybackEarlyReflectionsSettings(true).IsActive);

        var lowest = new PlaybackEarlyReflectionsSettings(true, .5, 0);
        Assert.Equal(.5, lowest.RoomSize);
        Assert.Equal(0d, lowest.Mix);
        var highest = new PlaybackEarlyReflectionsSettings(true, 2, 1);
        Assert.Equal(2d, highest.RoomSize);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, .49));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, 2.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(false, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackEarlyReflectionsSettings(true, mix: double.NaN));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new PlaybackEarlyReflectionsSettings(true);
        Assert.Throws<ArgumentNullException>(() => new PlaybackEarlyReflections(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new PlaybackEarlyReflections(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackEarlyReflections(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackEarlyReflections(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackEarlyReflections(48000, 3, settings));

        var stereo = new PlaybackEarlyReflections(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { PlaybackEarlyReflectionsSettings.Off, new PlaybackEarlyReflectionsSettings(false, 2, 1), new PlaybackEarlyReflectionsSettings(true, .5, 0) })
        {
            var reflections = new PlaybackEarlyReflections(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            reflections.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    [InlineData(48000, 1d, 336, 3216, 432, 3408)]
    [InlineData(44100, 1d, 309, 2955, 397, 3131)]
    [InlineData(44100, .5, 154, 1477, 198, 1566)]
    [InlineData(48000, 2d, 672, 6432, 864, 6816)]
    public void TapTimesScaleWithRoomSizeAndRoundToWholeFrames(int rate, double roomSize, int firstLeft, int lastLeft, int firstRight, int lastRight)
    {
        // 7 ms a 44,1 kHz são 308,7 quadros (309); 3,5 ms são 154,35 (154); 4,5 ms são 198,45 (198).
        var reflections = new PlaybackEarlyReflections(rate, 2, new PlaybackEarlyReflectionsSettings(true, roomSize));

        Assert.Equal(8, reflections.LeftTapFrames.Count);
        Assert.Equal(8, reflections.RightTapFrames.Count);
        Assert.Equal(firstLeft, reflections.LeftTapFrames[0]);
        Assert.Equal(lastLeft, reflections.LeftTapFrames[^1]);
        Assert.Equal(firstRight, reflections.RightTapFrames[0]);
        Assert.Equal(lastRight, reflections.RightTapFrames[^1]);
        for (int tap = 0; tap < 8; tap++)
        {
            Assert.Equal(Frames(LeftMs[tap], roomSize, rate), reflections.LeftTapFrames[tap]);
            Assert.Equal(Frames(RightMs[tap], roomSize, rate), reflections.RightTapFrames[tap]);
            if (tap > 0)
            {
                Assert.True(reflections.LeftTapFrames[tap] > reflections.LeftTapFrames[tap - 1]);
                Assert.True(reflections.RightTapFrames[tap] > reflections.RightTapFrames[tap - 1]);
            }
        }
    }

    [Fact]
    public void ImpulseProducesEightNormalizedReflectionsOnEachSideWithoutCrossing()
    {
        // A 48 kHz com tamanho 1, os tempos são inteiros em quadros (ms × 48). Impulso só no
        // esquerdo no quadro 0 e só no direito no quadro 5000: cada lado repete o próprio impulso
        // nas próprias oito posições com ganho mix·nível/4,72, e o outro lado fica em silêncio.
        const double mix = .6;
        const int rightStart = 5000;
        var pcm = new float[2 * 10000];
        pcm[0] = 1;
        pcm[2 * rightStart + 1] = 1;

        new PlaybackEarlyReflections(48000, 2, new PlaybackEarlyReflectionsSettings(true, 1, mix)).Process(pcm);

        var expectedLeft = new double[10000];
        var expectedRight = new double[10000];
        expectedLeft[0] = 1 - mix;
        expectedRight[rightStart] = 1 - mix;
        for (int tap = 0; tap < 8; tap++)
        {
            expectedLeft[(int)(LeftMs[tap] * 48)] = mix * Levels[tap] / LevelSum;
            expectedRight[rightStart + (int)(RightMs[tap] * 48)] = mix * Levels[tap] / LevelSum;
        }
        for (int frame = 0; frame < 10000; frame++)
        {
            Assert.Equal(expectedLeft[frame], pcm[2 * frame], 1e-7);
            Assert.Equal(expectedRight[frame], pcm[2 * frame + 1], 1e-7);
        }
    }

    [Fact]
    public void MonoUsesOnlyTheLeftTapTimes()
    {
        const double mix = 1;
        var pcm = new float[4000];
        pcm[0] = 1;

        var reflections = new PlaybackEarlyReflections(48000, 1, new PlaybackEarlyReflectionsSettings(true, 1, mix));
        reflections.Process(pcm);

        var expected = new double[pcm.Length];
        for (int tap = 0; tap < 8; tap++) expected[(int)(LeftMs[tap] * 48)] = mix * Levels[tap] / LevelSum;
        for (int n = 0; n < pcm.Length; n++) Assert.Equal(expected[n], pcm[n], 1e-7);
    }

    [Theory]
    [InlineData(48000, 2, 1d, .3)]
    [InlineData(44100, 1, .5, 1d)]
    [InlineData(44100, 2, 2d, .6)]
    [InlineData(48000, 1, 1.37, .8)]
    public void OutputMatchesAnIndependentSparseConvolutionReference(int rate, int channels, double roomSize, double mix)
    {
        var random = new Random(20261208);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.6 - .8);
        var pcm = input.ToArray();

        new PlaybackEarlyReflections(rate, channels, new PlaybackEarlyReflectionsSettings(true, roomSize, mix)).Process(pcm);

        var expected = Reference(input, channels, rate, roomSize, mix);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Fact]
    public void ActiveReflectionsSanitizeInvalidSamplesBeforeTheLine()
    {
        var input = Enumerable.Repeat(.5f, 2 * 8000).ToArray();
        input[20] = float.NaN;
        input[41] = float.NegativeInfinity;
        input[600] = 2e12f;
        var sanitized = input.Select(sample => PreviewDsp.IsValidSample(sample) ? sample : 0f).ToArray();
        var pcm = input.ToArray();

        new PlaybackEarlyReflections(48000, 2, new PlaybackEarlyReflectionsSettings(true, 1, .7)).Process(pcm);

        var expected = Reference(sanitized, 2, 48000, 1, .7);
        for (int index = 0; index < pcm.Length; index++)
        {
            Assert.True(float.IsFinite(pcm[index]));
            Assert.Equal(expected[index], pcm[index], 1e-6);
        }
    }

    [Theory]
    [InlineData(.5, 1d)]
    [InlineData(2d, .5)]
    [InlineData(1d, 1d)]
    public void PeakNeverExceedsTheInputPeakOfTheChannel(double roomSize, double mix)
    {
        // Ganhos positivos de soma 1 e sem mistura entre canais: ruído cheio (±1) no esquerdo e
        // ruído com metade do nível no direito saem, cada um, sem passar do pico do próprio canal.
        var random = new Random(77);
        var pcm = new float[2 * 44100];
        for (int frame = 0; frame < pcm.Length / 2; frame++)
        {
            pcm[2 * frame] = (float)(random.NextDouble() * 2 - 1);
            pcm[2 * frame + 1] = (float)(random.NextDouble() - .5);
        }
        float leftPeak = 0, rightPeak = 0;
        for (int frame = 0; frame < pcm.Length / 2; frame++)
        {
            leftPeak = Math.Max(leftPeak, Math.Abs(pcm[2 * frame]));
            rightPeak = Math.Max(rightPeak, Math.Abs(pcm[2 * frame + 1]));
        }

        new PlaybackEarlyReflections(44100, 2, new PlaybackEarlyReflectionsSettings(true, roomSize, mix)).Process(pcm);

        for (int frame = 0; frame < pcm.Length / 2; frame++)
        {
            Assert.True(Math.Abs(pcm[2 * frame]) <= leftPeak + 1e-6, $"esquerdo passou do pico em {frame}");
            Assert.True(Math.Abs(pcm[2 * frame + 1]) <= rightPeak + 1e-6, $"direito passou do pico em {frame}");
        }
    }

    [Fact]
    public void ConstantInputRisesStepByStepAndKeepsItsLevel()
    {
        // Contínuo de 0,5 com mix 1 e tamanho 2 a 48 kHz: silêncio até o primeiro reflexo (672
        // quadros), degraus crescentes a cada reflexo e 0,5 a partir do último (6.432 quadros).
        var pcm = Enumerable.Repeat(.5f, 8000).ToArray();

        new PlaybackEarlyReflections(48000, 1, new PlaybackEarlyReflectionsSettings(true, 2, 1)).Process(pcm);

        double level = 0;
        int nextTap = 0;
        for (int n = 0; n < pcm.Length; n++)
        {
            while (nextTap < 8 && n >= (int)(LeftMs[nextTap] * 96)) level += .5 * Levels[nextTap++] / LevelSum;
            Assert.Equal(level, pcm[n], 1e-6);
        }
        Assert.Equal(.5, pcm[^1], 1e-6);
        Assert.Equal(0f, pcm[671]);
    }

    [Fact]
    public void OutputReturnsToExactSilenceAfterTheLongestReflection()
    {
        // Ruído nos primeiros 2.000 quadros e depois silêncio, estéreo a 44,1 kHz com tamanho 1:
        // o último reflexo do esquerdo chega 2.955 quadros depois e o do direito 3.131; dali em
        // diante a saída é zero exato, sem cauda nem subnormais.
        const int noisyFrames = 2000;
        var random = new Random(3);
        var pcm = new float[2 * 7000];
        for (int index = 0; index < 2 * noisyFrames; index++) pcm[index] = (float)(random.NextDouble() * 1.6 - .8);

        new PlaybackEarlyReflections(44100, 2, new PlaybackEarlyReflectionsSettings(true, 1, .7)).Process(pcm);

        int lastLeft = noisyFrames - 1 + 2955;
        int lastRight = noisyFrames - 1 + 3131;
        Assert.NotEqual(0f, pcm[2 * lastLeft]);
        Assert.NotEqual(0f, pcm[2 * lastRight + 1]);
        for (int frame = 0; frame < pcm.Length / 2; frame++)
        {
            Assert.False(float.IsSubnormal(pcm[2 * frame]), $"subnormal no esquerdo em {frame}");
            Assert.False(float.IsSubnormal(pcm[2 * frame + 1]), $"subnormal no direito em {frame}");
            if (frame > lastLeft) Assert.Equal(0f, pcm[2 * frame]);
            if (frame > lastRight) Assert.Equal(0f, pcm[2 * frame + 1]);
        }
    }

    [Fact]
    public void ReflectionsContinueAcrossBlocksAndResetEmptiesTheLine()
    {
        var settings = new PlaybackEarlyReflectionsSettings(true, 1.37, .55);
        var random = new Random(8);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.8 - .9);

        var whole = input.ToArray();
        new PlaybackEarlyReflections(44100, 2, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo segundo de quadros.
        var chunked = input.ToArray();
        var reflections = new PlaybackEarlyReflections(44100, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            reflections.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);

        // Depois do Reset, a linha volta ao silêncio, como num processador recém-criado.
        reflections.Reset();
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        reflections.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);
    }

    private static int Frames(double ms, double roomSize, int rate) =>
        (int)Math.Round(ms * roomSize * rate / 1000, MidpointRounding.AwayFromZero);

    // Convolução esparsa calculada direto pelos índices em double, canal por canal, com silêncio
    // antes do início: y[n] = (1 − mix)·x[n] + mix·Σ (nível_k/4,72)·x[n − d_k].
    private static double[] Reference(float[] input, int channels, int rate, double roomSize, double mix)
    {
        var output = new double[input.Length];
        int frames = input.Length / channels;
        for (int channel = 0; channel < channels; channel++)
        {
            double[] tapMs = channel == 0 ? LeftMs : RightMs;
            for (int frame = 0; frame < frames; frame++)
            {
                double value = (1 - mix) * input[frame * channels + channel];
                for (int tap = 0; tap < 8; tap++)
                {
                    int source = frame - Frames(tapMs[tap], roomSize, rate);
                    if (source >= 0) value += mix * Levels[tap] / LevelSum * input[source * channels + channel];
                }
                output[frame * channels + channel] = value;
            }
        }
        return output;
    }
}
