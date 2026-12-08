using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Pitch em semitons para efeitos de voz (F9-I6) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoicePitchShifterTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.False(PitchShiftSettings.Off.Enabled);
        Assert.False(PitchShiftSettings.Off.IsActive);
        Assert.False(new PitchShiftSettings(true, mix: 0).IsActive);
        Assert.False(new PitchShiftSettings(true, semitones: 0).IsActive);
        Assert.True(new PitchShiftSettings(true).IsActive);
        Assert.True(new PitchShiftSettings(true, semitones: -.01).IsActive);

        var defaults = new PitchShiftSettings(true);
        Assert.Equal(5d, defaults.Semitones);
        Assert.Equal(50d, defaults.WindowMs);
        Assert.Equal(1d, defaults.Mix);

        var lowest = new PitchShiftSettings(true, -12, 20, 0);
        Assert.Equal(-12d, lowest.Semitones);
        Assert.Equal(20d, lowest.WindowMs);
        Assert.Equal(0d, lowest.Mix);
        var highest = new PitchShiftSettings(true, 12, 100, 1);
        Assert.Equal(12d, highest.Semitones);
        Assert.Equal(100d, highest.WindowMs);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, -12.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, 12.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, windowMs: 19.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, windowMs: 100.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, windowMs: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PitchShiftSettings(true, mix: double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new PitchShiftSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VoicePitchShifter(Rate, 1, null!));
        Assert.Throws<NotSupportedException>(() => new VoicePitchShifter(96000, 1, settings));
        Assert.Throws<NotSupportedException>(() => new VoicePitchShifter(Rate, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VoicePitchShifter(Rate, 3, settings));

        var stereo = new VoicePitchShifter(Rate, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        var inactive = new[]
        {
            PitchShiftSettings.Off,
            new PitchShiftSettings(false, 12, 20, 1),
            new PitchShiftSettings(true, -12, 20, 0),
            new PitchShiftSettings(true, 0, 100, 1),
        };
        foreach (var settings in inactive)
        {
            var shifter = new VoicePitchShifter(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            shifter.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    [InlineData(12d, 48000)]
    [InlineData(-12d, 44100)]
    [InlineData(7d, 44100)]
    [InlineData(-5d, 48000)]
    [InlineData(.5, 48000)]
    public void SteadySineComesOutAtTheShiftedFrequency(double semitones, int rate)
    {
        // Uma janela de 50 ms contém exatamente 22 ciclos de 440 Hz, então o salto do atraso
        // não muda a fase e as duas leituras ficam em fase: depois de encher a primeira
        // janela, a saída é o mesmo seno na frequência 440·2^(semitons/12), com a amplitude
        // original. A tolerância cobre só o erro da interpolação linear (cerca de 4e-4).
        int window = rate / 20;
        var pcm = Sine(440, rate, rate / 2, .8);

        new VoicePitchShifter(rate, 1, new PitchShiftSettings(true, semitones, 50, 1)).Process(pcm);

        double shifted = 440 * Math.Pow(2, semitones / 12);
        for (int n = window; n < pcm.Length; n++)
            Assert.Equal(.8 * Math.Sin(2 * Math.PI * shifted * n / rate), pcm[n], 1e-3);
    }

    [Fact]
    public void BothReadsFollowTheReferenceWithLinearInterpolation()
    {
        var settings = new PitchShiftSettings(true, 7, 37.3, .7);
        var input = Sine(523.25, 44100, 44100 / 2, .8);
        var pcm = input.ToArray();

        new VoicePitchShifter(44100, 1, settings).Process(pcm);

        var expected = Reference(input, 1, 44100, settings);
        for (int n = 0; n < pcm.Length; n++) Assert.Equal(expected[n], pcm[n], 1e-6);
    }

    [Fact]
    public void StereoChannelsShareTheShiftPhase()
    {
        var settings = new PitchShiftSettings(true, -5, 23.7, 1);
        const int frames = 4800;
        var input = new float[2 * frames];
        for (int frame = 0; frame < frames; frame++)
        {
            input[2 * frame] = (float)(.6 * Math.Sin(2 * Math.PI * 440 * frame / Rate));
            input[2 * frame + 1] = (float)(-.4 * Math.Sin(2 * Math.PI * 660 * frame / Rate));
        }
        var pcm = input.ToArray();

        new VoicePitchShifter(Rate, 2, settings).Process(pcm);

        // A referência usa os mesmos atrasos e pesos nos dois canais e lê cada canal só do próprio histórico.
        var expected = Reference(input, 2, Rate, settings);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Fact]
    public void ActivePitchShifterSanitizesInvalidSamplesAlsoInTheDelayLine()
    {
        // Amostras inválidas devem entrar na linha de atraso como silêncio: o resultado é
        // idêntico ao de uma entrada que já trouxesse zero nessas posições, e tudo é finito.
        var settings = new PitchShiftSettings(true, -3, 20, .8);
        var withInvalid = Sine(330, Rate, 4800, .5);
        var withZeros = withInvalid.ToArray();
        foreach (int index in new[] { 10, 500, 501, 960, 2000 })
        {
            withInvalid[index] = index % 2 == 0 ? float.NaN : float.NegativeInfinity;
            withZeros[index] = 0;
        }
        withInvalid[3000] = 2e12f;
        withZeros[3000] = 0;

        new VoicePitchShifter(Rate, 1, settings).Process(withInvalid);
        new VoicePitchShifter(Rate, 1, settings).Process(withZeros);

        for (int n = 0; n < withInvalid.Length; n++)
        {
            Assert.True(float.IsFinite(withInvalid[n]));
            Assert.Equal(withZeros[n], withInvalid[n]);
        }
    }

    [Fact]
    public void OutputNeverExceedsTheInputPeak()
    {
        var random = new Random(20261208);
        var input = new float[2 * 24000];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 2 - 1);
        float peak = input.Max(MathF.Abs);

        var cases = new[]
        {
            new PitchShiftSettings(true, 12, 20, 1),
            new PitchShiftSettings(true, -12, 100, .5),
            new PitchShiftSettings(true, 4.3, 33.3, .8),
            new PitchShiftSettings(true, -.1, 20, 1),
        };
        foreach (var settings in cases)
        {
            var pcm = input.ToArray();
            new VoicePitchShifter(Rate, 2, settings).Process(pcm);
            foreach (float sample in pcm) Assert.True(MathF.Abs(sample) <= peak + 1e-6f, $"{sample} > {peak}");
        }
    }

    [Fact]
    public void ShiftContinuesAcrossBlocksAndResetRestartsIt()
    {
        var settings = new PitchShiftSettings(true, 3.5, 41.7, .6);
        var input = Sine(311.13, 44100, 44100 / 2, .7);

        var whole = input.ToArray();
        new VoicePitchShifter(44100, 1, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo meio segundo de quadros.
        var chunked = input.ToArray();
        var shifter = new VoicePitchShifter(44100, 1, settings);
        int[] sizes = [1, 0, 127, 480, 1024, 7, 4410];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(sizes[i % sizes.Length], chunked.Length - start);
            shifter.Process(chunked.AsSpan(start, size));
            start += size;
        }
        for (int n = 0; n < whole.Length; n++) Assert.Equal(whole[n], chunked[n]);

        // Depois do Reset, a linha de atraso volta ao silêncio e a fase a zero.
        shifter.Reset();
        var again = input.AsSpan(0, 3000).ToArray();
        shifter.Process(again);
        for (int n = 0; n < again.Length; n++) Assert.Equal(whole[n], again[n]);
    }

    [Fact]
    public void LongSessionsKeepTheShiftAccurate()
    {
        // Dez minutos de quadros a 48 kHz em blocos de 480: silêncio até o último décimo de
        // segundo, depois um seno. Os atrasos e pesos do último bloco seguem a fase calculada
        // direto pelo número do quadro, então fase e posição de escrita não se perdem com o tempo.
        const long totalFrames = 48000L * 600;
        const long toneStart = totalFrames - 4800;
        var settings = new PitchShiftSettings(true, -7, 50, 1);
        var shifter = new VoicePitchShifter(Rate, 1, settings);
        var block = new float[480];
        long frame = 0;
        while (frame < toneStart)
        {
            shifter.Process(block);
            frame += block.Length;
        }
        while (frame < totalFrames)
        {
            for (int n = 0; n < block.Length; n++) block[n] = Tone(frame + n, toneStart);
            shifter.Process(block);
            frame += block.Length;
        }

        for (int n = 0; n < block.Length; n++) block[n] = Tone(frame + n, toneStart);
        shifter.Process(block);
        double window = settings.WindowMs * Rate / 1000;
        double increment = (1 - Math.Pow(2, settings.Semitones / 12)) / window;
        for (int n = 0; n < block.Length; n++)
        {
            long absolute = frame + n;
            double phase = Fraction(absolute * increment);
            double other = phase + .5 >= 1 ? phase - .5 : phase + .5;
            double gain = Math.Sin(Math.PI * phase) * Math.Sin(Math.PI * phase);
            double expected = gain * ToneAt(absolute - phase * window, toneStart)
                + (1 - gain) * ToneAt(absolute - other * window, toneStart);
            Assert.Equal(expected, block[n], 1e-5);
        }
    }

    // Seno de 440 Hz a partir de toneStart, calculado pelo quadro no segundo para manter a precisão.
    private static float Tone(long frame, long toneStart) =>
        frame < toneStart ? 0f : (float)(.8 * Math.Sin(2 * Math.PI * 440 * (frame % Rate) / Rate));

    // Interpolação linear do tom numa posição fracionária.
    private static double ToneAt(double position, long toneStart)
    {
        long older = (long)Math.Floor(position);
        double fraction = position - older;
        return Tone(older, toneStart) * (1 - fraction) + (fraction == 0 ? 0 : Tone(older + 1, toneStart) * fraction);
    }

    private static double Fraction(double value)
    {
        double fraction = value - Math.Floor(value);
        return fraction >= 1 ? 0 : fraction;
    }

    // Pitch calculado direto pelo número do quadro em double, com silêncio antes do início.
    private static double[] Reference(float[] input, int channels, int rate, PitchShiftSettings settings)
    {
        double window = settings.WindowMs * rate / 1000;
        double increment = (1 - Math.Pow(2, settings.Semitones / 12)) / window;
        int frames = input.Length / channels;
        var output = new double[input.Length];
        for (int frame = 0; frame < frames; frame++)
        {
            double phase = Fraction(frame * increment);
            double other = phase + .5 >= 1 ? phase - .5 : phase + .5;
            double gain = Math.Sin(Math.PI * phase) * Math.Sin(Math.PI * phase);
            for (int channel = 0; channel < channels; channel++)
            {
                double shifted = gain * Read(input, channels, channel, frame - phase * window)
                    + (1 - gain) * Read(input, channels, channel, frame - other * window);
                int index = frame * channels + channel;
                output[index] = input[index] * (1 - settings.Mix) + shifted * settings.Mix;
            }
        }
        return output;
    }

    // Leitura interpolada de um canal; posições antes do início leem silêncio.
    private static double Read(float[] input, int channels, int channel, double position)
    {
        int older = (int)Math.Floor(position);
        double fraction = position - older;
        double previous = older < 0 ? 0 : input[older * channels + channel];
        double next = fraction == 0 || older + 1 < 0 ? 0 : input[(older + 1) * channels + channel];
        return previous * (1 - fraction) + next * fraction;
    }

    private static float[] Sine(double frequency, int rate, int frames, double amplitude)
    {
        var samples = new float[frames];
        for (int n = 0; n < frames; n++) samples[n] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * n / rate));
        return samples;
    }
}
