using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Chorus de voz (F9-I2) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoiceChorusTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.False(ChorusSettings.Off.Enabled);
        Assert.False(ChorusSettings.Off.IsActive);
        Assert.False(new ChorusSettings(true, mix: 0).IsActive);
        Assert.True(new ChorusSettings(true).IsActive);

        var defaults = new ChorusSettings(true);
        Assert.Equal(.8, defaults.RateHz);
        Assert.Equal(20d, defaults.DelayMs);
        Assert.Equal(2d, defaults.DepthMs);
        Assert.Equal(.5, defaults.Mix);

        var lowest = new ChorusSettings(true, .1, 10, 0, 0);
        Assert.Equal(.1, lowest.RateHz);
        Assert.Equal(10d, lowest.DelayMs);
        Assert.Equal(0d, lowest.DepthMs);
        var highest = new ChorusSettings(true, 5, 30, 5, 1);
        Assert.Equal(5d, highest.RateHz);
        Assert.Equal(30d, highest.DelayMs);
        Assert.Equal(5d, highest.DepthMs);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, .09));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, 5.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, delayMs: 9.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, delayMs: 30.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, delayMs: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, depthMs: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, depthMs: 5.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, depthMs: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChorusSettings(true, mix: double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new ChorusSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VoiceChorus(Rate, 1, null!));
        Assert.Throws<NotSupportedException>(() => new VoiceChorus(96000, 1, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceChorus(Rate, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceChorus(Rate, 3, settings));

        var stereo = new VoiceChorus(Rate, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { ChorusSettings.Off, new ChorusSettings(false, 3, 10, 5, 1), new ChorusSettings(true, 3, 10, 5, 0) })
        {
            var chorus = new VoiceChorus(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            chorus.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Fact]
    public void FixedDelayWithoutDepthRepeatsTheInputExactly()
    {
        // 20 ms a 48 kHz são 960 quadros inteiros: sem profundidade, a cópia é o próprio
        // sinal atrasado, sem interpolação, e lê silêncio antes de completar o atraso.
        var input = Ramp(2400, 1);
        var pcm = input.ToArray();
        new VoiceChorus(Rate, 1, new ChorusSettings(true, 2, 20, 0, 1)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++) Assert.Equal(n < 960 ? 0f : input[n - 960], pcm[n]);

        // 10 ms a 44,1 kHz são 441 quadros; com mix 0,5 em estéreo, cada canal soma metade
        // do original e metade da própria cópia atrasada.
        var stereoInput = Ramp(2 * 1500, 2);
        var stereo = stereoInput.ToArray();
        new VoiceChorus(44100, 2, new ChorusSettings(true, .5, 10, 0, .5)).Process(stereo);

        for (int index = 0; index < stereo.Length; index++)
        {
            float delayed = index < 2 * 441 ? 0f : stereoInput[index - 2 * 441];
            Assert.Equal(stereoInput[index] * .5f + delayed * .5f, stereo[index]);
        }
    }

    [Fact]
    public void ModulatedDelayFollowsTheLfoWithLinearInterpolation()
    {
        var settings = new ChorusSettings(true, 3, 15, 5, .7);
        var input = Sine(523.25, 44100, 44100 / 2, .8);
        var pcm = input.ToArray();

        new VoiceChorus(44100, 1, settings).Process(pcm);

        var expected = Reference(input, 1, 44100, settings);
        for (int n = 0; n < pcm.Length; n++) Assert.Equal(expected[n], pcm[n], 1e-6);
    }

    [Fact]
    public void StereoChannelsShareTheDelayModulation()
    {
        var settings = new ChorusSettings(true, 1.7, 25, 4, 1);
        const int frames = 4800;
        var input = new float[2 * frames];
        for (int frame = 0; frame < frames; frame++)
        {
            input[2 * frame] = (float)(.6 * Math.Sin(2 * Math.PI * 440 * frame / Rate));
            input[2 * frame + 1] = (float)(-.4 * Math.Sin(2 * Math.PI * 660 * frame / Rate));
        }
        var pcm = input.ToArray();

        new VoiceChorus(Rate, 2, settings).Process(pcm);

        // A referência usa o mesmo atraso para os dois canais e lê cada canal só do próprio histórico.
        var expected = Reference(input, 2, Rate, settings);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-6);
    }

    [Fact]
    public void ActiveChorusSanitizesInvalidSamplesAlsoInTheDelayLine()
    {
        // 10 ms a 48 kHz são 480 quadros; com mix 1 a saída é só a cópia atrasada.
        var chorus = new VoiceChorus(Rate, 1, new ChorusSettings(true, 1, 10, 0, 1));
        var pcm = Enumerable.Repeat(.5f, 1000).ToArray();
        pcm[10] = float.NaN;
        pcm[20] = float.NegativeInfinity;
        pcm[30] = 2e12f;

        chorus.Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = n < 480 || n is 490 or 500 or 510 ? 0f : .5f;
            Assert.Equal(expected, pcm[n]);
        }
    }

    [Fact]
    public void OutputNeverExceedsTheInputPeak()
    {
        var random = new Random(20261207);
        var input = new float[2 * 24000];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 2 - 1);
        float peak = input.Max(MathF.Abs);

        foreach (var settings in new[] { new ChorusSettings(true, 5, 10, 5, 1), new ChorusSettings(true, .1, 30, 5, .5), new ChorusSettings(true, 2.5, 17.3, 3.3, .3) })
        {
            var pcm = input.ToArray();
            new VoiceChorus(Rate, 2, settings).Process(pcm);
            foreach (float sample in pcm) Assert.True(MathF.Abs(sample) <= peak + 1e-6f, $"{sample} > {peak}");
        }
    }

    [Fact]
    public void ModulationContinuesAcrossBlocksAndResetRestartsIt()
    {
        var settings = new ChorusSettings(true, 4.2, 12.5, 4.5, .6);
        var input = Sine(311.13, 44100, 44100 / 2, .7);

        var whole = input.ToArray();
        new VoiceChorus(44100, 1, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo meio segundo de quadros.
        var chunked = input.ToArray();
        var chorus = new VoiceChorus(44100, 1, settings);
        int[] sizes = [1, 0, 127, 480, 1024, 7, 4410];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(sizes[i % sizes.Length], chunked.Length - start);
            chorus.Process(chunked.AsSpan(start, size));
            start += size;
        }
        for (int n = 0; n < whole.Length; n++) Assert.Equal(whole[n], chunked[n]);

        // Depois do Reset, a linha de atraso volta ao silêncio e o LFO à fase zero.
        chorus.Reset();
        var again = input.AsSpan(0, 3000).ToArray();
        chorus.Process(again);
        for (int n = 0; n < again.Length; n++) Assert.Equal(whole[n], again[n]);
    }

    [Fact]
    public void LongSessionsKeepTheDelayAccurate()
    {
        // Dez minutos de quadros a 48 kHz em blocos de 480: silêncio até o último décimo de
        // segundo, depois um seno. O atraso do último bloco segue o LFO calculado direto pelo
        // número do quadro, então fase e posição de escrita não se perdem com o tempo.
        const long totalFrames = 48000L * 600;
        const long toneStart = totalFrames - 4800;
        var settings = new ChorusSettings(true, .5, 20, 5, 1);
        var chorus = new VoiceChorus(Rate, 1, settings);
        var block = new float[480];
        long frame = 0;
        while (frame < toneStart)
        {
            chorus.Process(block);
            frame += block.Length;
        }
        while (frame < totalFrames)
        {
            for (int n = 0; n < block.Length; n++) block[n] = Tone(frame + n, toneStart);
            chorus.Process(block);
            frame += block.Length;
        }

        for (int n = 0; n < block.Length; n++) block[n] = Tone(frame + n, toneStart);
        chorus.Process(block);
        for (int n = 0; n < block.Length; n++)
        {
            long absolute = frame + n;
            // 0,5 Hz a 48 kHz: o LFO repete a cada 96.000 quadros.
            double delay = 960 + 240 * Math.Sin(2 * Math.PI * .5 * (absolute % 96000) / Rate);
            double position = absolute - delay;
            long older = (long)Math.Floor(position);
            double fraction = position - older;
            double expected = Tone(older, toneStart) * (1 - fraction) + Tone(older + 1, toneStart) * fraction;
            Assert.Equal(expected, block[n], 1e-5);
        }
    }

    // Seno de 440 Hz a partir de toneStart, calculado pelo quadro no segundo para manter a precisão.
    private static float Tone(long frame, long toneStart) =>
        frame < toneStart ? 0f : (float)(.8 * Math.Sin(2 * Math.PI * 440 * (frame % Rate) / Rate));

    // Chorus calculado direto pelo número do quadro em double, com silêncio antes do início.
    private static double[] Reference(float[] input, int channels, int rate, ChorusSettings settings)
    {
        double center = settings.DelayMs * rate / 1000;
        double depth = settings.DepthMs * rate / 1000;
        int frames = input.Length / channels;
        var output = new double[input.Length];
        for (int frame = 0; frame < frames; frame++)
        {
            double delay = center + depth * Math.Sin(2 * Math.PI * settings.RateHz * frame / rate);
            double position = frame - delay;
            int older = (int)Math.Floor(position);
            double fraction = position - older;
            for (int channel = 0; channel < channels; channel++)
            {
                double previous = older < 0 ? 0 : input[older * channels + channel];
                double next = older + 1 < 0 ? 0 : input[(older + 1) * channels + channel];
                double delayed = previous * (1 - fraction) + next * fraction;
                int index = frame * channels + channel;
                output[index] = input[index] * (1 - settings.Mix) + delayed * settings.Mix;
            }
        }
        return output;
    }

    // Rampa com valores distintos por amostra, para que qualquer quadro trocado apareça.
    private static float[] Ramp(int length, int channels)
    {
        var samples = new float[length];
        for (int index = 0; index < length; index++)
            samples[index] = (index % channels == 0 ? 1 : -1) * (index + 1) / (float)(length + 1);
        return samples;
    }

    private static float[] Sine(double frequency, int rate, int frames, double amplitude)
    {
        var samples = new float[frames];
        for (int n = 0; n < frames; n++) samples[n] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * n / rate));
        return samples;
    }
}
