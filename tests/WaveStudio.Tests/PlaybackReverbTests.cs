using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Reverb completo de reprodução (EFX-I5: pré-atraso, reflexões iniciais e cauda difusa
// combinadas) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class PlaybackReverbTests
{
    // Tabelas das especificações do EFX-I3 e do EFX-I4, repetidas aqui para que a referência
    // independente não dependa das dos processadores.
    private static readonly double[] LeftTapMs = [7, 11, 17, 23, 31, 41, 53, 67];
    private static readonly double[] RightTapMs = [9, 13, 19, 29, 37, 47, 59, 71];
    private static readonly double[] TapLevels = [1, .84, .71, .6, .5, .42, .35, .3];
    private const double TapLevelSum = 4.72;
    private static readonly double[] LeftCombMs = [29.7, 37.1, 41.1, 43.7];
    private static readonly double[] RightCombMs = [31.3, 35.9, 39.7, 45.1];
    private static readonly double[] LeftAllpassMs = [5, 1.7];
    private static readonly double[] RightAllpassMs = [5.3, 1.9];
    private const double AllpassGain = .7;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        var off = PlaybackReverbSettings.Off;
        Assert.False(off.Enabled);
        Assert.False(off.IsActive);
        Assert.Equal(10d, off.PreDelayMs);
        Assert.Equal(1d, off.RoomSize);
        Assert.Equal(1.5, off.DecaySeconds);
        Assert.Null(off.DampingHz);
        Assert.Equal(.5, off.TailBalance);
        Assert.Equal(.25, off.Mix);
        Assert.False(new PlaybackReverbSettings(false, 100, 2, 10, 500, 1, 1).IsActive);
        Assert.False(new PlaybackReverbSettings(true, mix: 0).IsActive);
        Assert.True(new PlaybackReverbSettings(true).IsActive);

        var lowest = new PlaybackReverbSettings(true, 0, .5, .2, 500, 0, 0);
        Assert.Equal(0d, lowest.PreDelayMs);
        Assert.Equal(.5, lowest.RoomSize);
        Assert.Equal(.2, lowest.DecaySeconds);
        Assert.Equal(500d, lowest.DampingHz ?? double.NaN);
        Assert.Equal(0d, lowest.TailBalance);
        Assert.Equal(0d, lowest.Mix);
        var highest = new PlaybackReverbSettings(true, 100, 2, 10, 10000, 1, 1);
        Assert.Equal(100d, highest.PreDelayMs);
        Assert.Equal(2d, highest.RoomSize);
        Assert.Equal(10d, highest.DecaySeconds);
        Assert.Equal(10000d, highest.DampingHz ?? double.NaN);
        Assert.Equal(1d, highest.TailBalance);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, 100.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(false, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, roomSize: .49));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, roomSize: 2.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, decaySeconds: .19));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, decaySeconds: 10.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(false, decaySeconds: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, dampingHz: 499.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, dampingHz: 10000.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, dampingHz: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, tailBalance: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, tailBalance: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, tailBalance: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlaybackReverbSettings(false, mix: double.NaN));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new PlaybackReverbSettings(true);
        Assert.Throws<ArgumentNullException>(() => new PlaybackReverb(48000, 2, null!));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverb(96000, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverb(0, 2, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverb(48000, 0, settings));
        Assert.Throws<NotSupportedException>(() => new PlaybackReverb(48000, 3, settings));

        var stereo = new PlaybackReverb(44100, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { PlaybackReverbSettings.Off, new PlaybackReverbSettings(false, 100, 2, 10, 500, 1, 1), new PlaybackReverbSettings(true, 0, .5, .2, 10000, 0, 0) })
        {
            var reverb = new PlaybackReverb(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue, -2e12f, 1e12f];

            reverb.Process(pcm);
            reverb.Reset();

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0, 0, 1e12f }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    [InlineData(44100, 5d, 221)]
    [InlineData(48000, 10d, 480)]
    [InlineData(44100, 0d, 0)]
    [InlineData(48000, 100d, 4800)]
    [InlineData(44100, 100d, 4410)]
    [InlineData(44100, 12.34, 544)]
    public void PreDelayRoundsToWholeFrames(int rate, double preDelayMs, int expected)
    {
        // 5 ms a 44,1 kHz são exatamente 220,5 quadros (221, meio para longe do zero); 12,34 ms
        // são 544,194 (544).
        Assert.Equal(expected, new PlaybackReverb(rate, 2, new PlaybackReverbSettings(true, preDelayMs)).PreDelayFrames);
        Assert.Equal(expected, Frames(preDelayMs, rate));
    }

    [Fact]
    public void ImpulseReachesReflectionsAndTailAfterThePreDelayWithoutCrossingChannels()
    {
        // Impulso só num lado a 48 kHz com pré-atraso de 10 ms (480 quadros): o original sai com
        // 1 − mix e há silêncio até 480 mais a primeira reflexão do lado (336 quadros no esquerdo,
        // 432 no direito), que chega com mix·(1 − b)·1/4,72. A cauda chega depois de 480 mais o
        // pente mais curto do lado (1.426 ou 1.502, onde não há reflexão) com
        // mix·b·0,49·(1 − g)/4, como no EFX-I4. O outro lado fica em silêncio exato.
        const double mix = .8, balance = .4;
        foreach (int side in new[] { 0, 1 })
        {
            var pcm = new float[2 * 3000];
            pcm[side] = 1;
            new PlaybackReverb(48000, 2, new PlaybackReverbSettings(true, 10, 1, 1.5, null, balance, mix)).Process(pcm);

            int firstReflection = 480 + (side == 0 ? 336 : 432);
            int shortestComb = side == 0 ? 1426 : 1502;
            double feedback = Math.Pow(10, -3.0 * shortestComb / (48000 * 1.5));
            Assert.Equal(1 - mix, pcm[side], 1e-7);
            for (int frame = 1; frame < firstReflection; frame++) Assert.Equal(0f, pcm[2 * frame + side]);
            Assert.Equal(mix * (1 - balance) / TapLevelSum, pcm[2 * firstReflection + side], 1e-7);
            Assert.Equal(mix * balance * AllpassGain * AllpassGain * (1 - feedback) / 4, pcm[2 * (480 + shortestComb) + side], 1e-7);
            for (int frame = 0; frame < 3000; frame++) Assert.Equal(0f, pcm[2 * frame + 1 - side]);
        }
    }

    [Fact]
    public void MonoMatchesTheLeftChannelOfStereo()
    {
        var random = new Random(51);
        var mono = new float[44100];
        for (int n = 0; n < mono.Length; n++) mono[n] = (float)(random.NextDouble() * 1.6 - .8);
        var stereo = new float[2 * mono.Length];
        for (int n = 0; n < mono.Length; n++) stereo[2 * n] = mono[n];
        var settings = new PlaybackReverbSettings(true, 23, 1.4, .8, 4000, .35, .6);

        new PlaybackReverb(44100, 1, settings).Process(mono);
        new PlaybackReverb(44100, 2, settings).Process(stereo);

        for (int n = 0; n < mono.Length; n++) Assert.Equal(stereo[2 * n], mono[n]);
    }

    [Theory]
    [InlineData(48000, 2, 10d, 1d, 1.5, 0d, .5, .25)]
    [InlineData(44100, 1, 0d, .5, .2, 500d, .2, 1d)]
    [InlineData(44100, 2, 100d, 2d, 10d, 10000d, .9, .6)]
    [InlineData(48000, 1, 37.3, 1.3, 2.7, 2500d, 1d, .8)]
    public void OutputMatchesAnIndependentReference(int rate, int channels, double preDelayMs, double roomSize,
        double decay, double dampingHz, double balance, double mix)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        var random = new Random(20261208);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.6 - .8);
        var pcm = input.ToArray();

        new PlaybackReverb(rate, channels, new PlaybackReverbSettings(true, preDelayMs, roomSize, decay, damping, balance, mix)).Process(pcm);

        var expected = Reference(input, channels, rate, preDelayMs, roomSize, decay, damping, balance, mix);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-5);
    }

    [Theory]
    [InlineData(44100, 2, 0d)]
    [InlineData(48000, 1, 1d)]
    public void BalanceExtremesWithoutPreDelayMatchTheSeparateProcessors(int rate, int channels, double balance)
    {
        // Sem pré-atraso, equilíbrio 0 é exatamente as reflexões do EFX-I3 e equilíbrio 1 a cauda
        // do EFX-I4, com o mesmo mix (diferença só do arredondamento intermediário para float).
        const double mix = .7;
        var random = new Random(9);
        var input = new float[channels * rate / 2];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.8 - .9);
        var pcm = input.ToArray();
        var expected = input.ToArray();

        new PlaybackReverb(rate, channels, new PlaybackReverbSettings(true, 0, 1.6, .9, 3000, balance, mix)).Process(pcm);
        if (balance == 0)
            new PlaybackEarlyReflections(rate, channels, new PlaybackEarlyReflectionsSettings(true, 1.6, mix)).Process(expected);
        else
            new PlaybackReverbTail(rate, channels, new PlaybackReverbTailSettings(true, .9, mix, 3000)).Process(expected);

        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Fact]
    public void ActiveReverbSanitizesInvalidSamplesBeforeThePreDelay()
    {
        var input = Enumerable.Repeat(.5f, 2 * 8000).ToArray();
        input[20] = float.NaN;
        input[41] = float.NegativeInfinity;
        input[600] = 2e12f;
        var sanitized = input.Select(sample => PreviewDsp.IsValidSample(sample) ? sample : 0f).ToArray();
        var pcm = input.ToArray();

        new PlaybackReverb(48000, 2, new PlaybackReverbSettings(true, 15, 1, 1, 3000, .6, .7)).Process(pcm);

        var expected = Reference(sanitized, 2, 48000, 15, 1, 1, 3000, .6, .7);
        for (int index = 0; index < pcm.Length; index++)
        {
            Assert.True(float.IsFinite(pcm[index]));
            Assert.Equal(expected[index], pcm[index], 1e-5);
        }
    }

    [Theory]
    [InlineData(0d, 1296)]
    [InlineData(.5, 1296)]
    [InlineData(1d, 2386)]
    public void ConstantInputSettlesAtItsOwnLevelForAnyBalance(double balance, int firstWetFrame)
    {
        // Contínuo de 0,5 com mix 1, pré-atraso de 20 ms (960 quadros) e decay 0,3 s, mono a
        // 48 kHz: silêncio até o pré-atraso mais a primeira reflexão (336) ou, só com cauda, mais
        // o pente mais curto (1.426); depois que o reverb se forma, o mesmo 0,5 (reflexões e cauda
        // têm ganho 1 no contínuo).
        var pcm = Enumerable.Repeat(.5f, 2 * 48000).ToArray();

        new PlaybackReverb(48000, 1, new PlaybackReverbSettings(true, 20, 1, .3, null, balance, 1)).Process(pcm);

        for (int n = 0; n < firstWetFrame; n++) Assert.Equal(0f, pcm[n]);
        Assert.NotEqual(0f, pcm[firstWetFrame]);
        for (int n = 72000; n < pcm.Length; n++) Assert.Equal(.5, pcm[n], 1e-6);
    }

    [Theory]
    [InlineData(10d, 0d, 1d, 1d)]
    [InlineData(.2, 500d, .6, .7)]
    [InlineData(1.5, 0d, 0d, 1d)]
    public void OutputStaysFiniteAndBelowTheDocumentedBound(double decay, double dampingHz, double balance, double mix)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        // Ruído de pico 1: a saída nunca passa de (1 − mix) + mix·((1 − b) + b·5,76).
        double bound = 1 - mix + mix * (1 - balance + balance * 5.76);
        var random = new Random(77);
        var pcm = new float[2 * 44100];
        for (int index = 0; index < pcm.Length; index++) pcm[index] = (float)(random.NextDouble() * 2 - 1);

        new PlaybackReverb(44100, 2, new PlaybackReverbSettings(true, 30, 2, decay, damping, balance, mix)).Process(pcm);

        foreach (float sample in pcm)
        {
            Assert.True(float.IsFinite(sample));
            Assert.True(Math.Abs(sample) <= bound + 1e-6, $"{sample} acima de {bound}");
        }
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(3000d)]
    public void ReverbReturnsToExactSilenceWithoutSubnormals(double dampingHz)
    {
        double? damping = dampingHz > 0 ? dampingHz : null;
        // Ruído nos primeiros 2.000 quadros e depois silêncio, estéreo a 44,1 kHz com pré-atraso de
        // 100 ms, tamanho 2 e decay 0,2 s: as reflexões zeram depois da mais longa e a cauda zera
        // abaixo de 1e-30; o último segundo dos 4 s é silêncio exato e nada fica subnormal.
        const int noisyFrames = 2000;
        const int rate = 44100;
        var random = new Random(3);
        var pcm = new float[2 * 4 * rate];
        for (int index = 0; index < 2 * noisyFrames; index++) pcm[index] = (float)(random.NextDouble() * 1.6 - .8);

        new PlaybackReverb(rate, 2, new PlaybackReverbSettings(true, 100, 2, .2, damping, .5, .7)).Process(pcm);

        Assert.NotEqual(0f, pcm[2 * (noisyFrames + rate / 2)]);
        Assert.NotEqual(0f, pcm[2 * (noisyFrames + rate / 2) + 1]);
        for (int index = 0; index < pcm.Length; index++)
        {
            Assert.False(float.IsSubnormal(pcm[index]), $"subnormal em {index}");
            if (index >= 2 * 3 * rate) Assert.Equal(0f, pcm[index]);
        }
    }

    [Fact]
    public void ReverbContinuesAcrossBlocksResetsAndDoesNotAllocate()
    {
        var settings = new PlaybackReverbSettings(true, 37.3, 1.2, 1.37, 6000, .45, .55);
        var random = new Random(8);
        var input = new float[2 * 44100];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 1.8 - .9);

        var whole = input.ToArray();
        new PlaybackReverb(44100, 2, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio e maiores que o bloco interno de 256
        // quadros, cobrem o mesmo segundo de quadros.
        var chunked = input.ToArray();
        var reverb = new PlaybackReverb(44100, 2, settings);
        int[] frameSizes = [1, 0, 333, 480, 4096, 7, 256, 257];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(2 * frameSizes[i % frameSizes.Length], chunked.Length - start);
            reverb.Process(chunked.AsSpan(start, size));
            start += size;
        }
        Assert.Equal(whole, chunked);

        // Depois do Reset, pré-atraso, reflexões e cauda voltam ao silêncio, como num processador
        // recém-criado.
        reverb.Reset();
        var again = input.AsSpan(0, 2 * 5000).ToArray();
        reverb.Process(again);
        for (int index = 0; index < again.Length; index++) Assert.Equal(whole[index], again[index]);

        // O Process não aloca: os buffers internos vêm do construtor.
        var block = input.AsSpan(0, 2 * 4096).ToArray();
        reverb.Process(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        reverb.Process(block);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static int Frames(double ms, int rate) =>
        (int)Math.Round(ms * rate / 1000, MidpointRounding.AwayFromZero);

    // Reverb calculado por canal sobre o histórico inteiro, com índices absolutos e silêncio antes
    // do início: p[n] = x[n − P]; reflexões R[n] = Σ (nível_k/4,72)·p[n − d_k]; cauda C de
    // Schroeder sobre p (pentes w[n] = (1 − g)·p[n] + g·r[n], média dos quatro e dois passa-tudo
    // de ganho 0,7); y = (1 − mix)·x + mix·((1 − b)·R + b·C).
    private static double[] Reference(float[] input, int channels, int rate, double preDelayMs, double roomSize,
        double decay, double? damping, double balance, double mix)
    {
        var output = new double[input.Length];
        int frames = input.Length / channels;
        int preDelay = Frames(preDelayMs, rate);
        double a = damping is double cutoff ? 1 - Math.Exp(-2 * Math.PI * cutoff / rate) : 1;
        for (int channel = 0; channel < channels; channel++)
        {
            double[] tapMs = channel == 0 ? LeftTapMs : RightTapMs;
            double[] combMs = channel == 0 ? LeftCombMs : RightCombMs;
            double[] allpassMs = channel == 0 ? LeftAllpassMs : RightAllpassMs;
            var x = new double[frames];
            var p = new double[frames];
            for (int n = 0; n < frames; n++) x[n] = input[n * channels + channel];
            for (int n = preDelay; n < frames; n++) p[n] = x[n - preDelay];

            var reflections = new double[frames];
            for (int tap = 0; tap < tapMs.Length; tap++)
            {
                int d = Frames(tapMs[tap] * roomSize, rate);
                for (int n = d; n < frames; n++) reflections[n] += TapLevels[tap] / TapLevelSum * p[n - d];
            }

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
                    w[n] = (1 - g) * p[n] + g * feedbackSource;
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
            for (int n = 0; n < frames; n++)
                output[n * channels + channel] = (1 - mix) * x[n] + mix * ((1 - balance) * reflections[n] + balance * stage[n]);
        }
        return output;
    }
}
