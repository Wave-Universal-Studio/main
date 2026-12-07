using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Modulador em anel (F9-I1) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoiceRingModulatorTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.False(RingModulatorSettings.Off.Enabled);
        Assert.False(RingModulatorSettings.Off.IsActive);
        Assert.False(new RingModulatorSettings(true, mix: 0).IsActive);
        Assert.True(new RingModulatorSettings(true).IsActive);

        var settings = new RingModulatorSettings(true, 20, .5);
        Assert.Equal(20d, settings.FrequencyHz);
        Assert.Equal(.5, settings.Mix);
        Assert.Equal(2000d, new RingModulatorSettings(true, 2000).FrequencyHz);

        Assert.Throws<ArgumentOutOfRangeException>(() => new RingModulatorSettings(true, 19.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RingModulatorSettings(true, 2000.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RingModulatorSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RingModulatorSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RingModulatorSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RingModulatorSettings(true, mix: double.PositiveInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new RingModulatorSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VoiceRingModulator(Rate, 1, null!));
        Assert.Throws<NotSupportedException>(() => new VoiceRingModulator(96000, 1, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceRingModulator(Rate, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceRingModulator(Rate, 3, settings));

        var stereo = new VoiceRingModulator(Rate, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { RingModulatorSettings.Off, new RingModulatorSettings(false, 500, 1), new RingModulatorSettings(true, 500, 0) })
        {
            var modulator = new VoiceRingModulator(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            modulator.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Fact]
    public void ActiveModulatorSanitizesInvalidSamplesWithoutDisturbingTheOthers()
    {
        var modulator = new VoiceRingModulator(Rate, 1, new RingModulatorSettings(true, 1000));
        float[] pcm = [.5f, float.NaN, .5f, float.NegativeInfinity, .5f];

        modulator.Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = n % 2 == 0 ? .5f * Carrier(1000, Rate, n) : 0;
            Assert.Equal(expected, pcm[n], 1e-6f);
        }
    }

    [Fact]
    public void FullMixMultipliesTheInputByTheCarrier()
    {
        var modulator = new VoiceRingModulator(Rate, 1, new RingModulatorSettings(true, 1000));
        var pcm = Enumerable.Repeat(.5f, 480).ToArray();

        modulator.Process(pcm);

        // 1 kHz a 48 kHz: 48 quadros por ciclo; o primeiro quadro sai em fase zero.
        Assert.Equal(0f, pcm[0], 1e-7f);
        Assert.Equal(.5f, pcm[12], 1e-6f);
        Assert.Equal(-.5f, pcm[36], 1e-6f);
        for (int n = 0; n < pcm.Length; n++) Assert.Equal(.5f * Carrier(1000, Rate, n), pcm[n], 1e-6f);
    }

    [Fact]
    public void PartialMixBlendsTheOriginalAndTheModulatedSignal()
    {
        var modulator = new VoiceRingModulator(44100, 1, new RingModulatorSettings(true, 150, .25));
        var input = Sine(330, 44100, 2048, .8);
        var pcm = input.ToArray();

        modulator.Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = input[n] * .75f + input[n] * Carrier(150, 44100, n) * .25f;
            Assert.Equal(expected, pcm[n], 1e-6f);
            Assert.True(MathF.Abs(pcm[n]) <= MathF.Abs(input[n]) + 1e-6f);
        }
    }

    [Fact]
    public void ModulationMovesTheToneToTheSumAndDifferenceFrequencies()
    {
        // 0,1 s a 48 kHz: 100, 200, 300 e 400 Hz completam ciclos inteiros na janela.
        const int frames = 4800;
        var modulator = new VoiceRingModulator(Rate, 1, new RingModulatorSettings(true, 100));
        var pcm = Sine(300, Rate, frames, .8);

        modulator.Process(pcm);

        // sen(a)·sen(b) = [cos(a − b) − cos(a + b)] / 2: metade da amplitude em 200 e 400 Hz.
        Assert.Equal(.4, Amplitude(pcm, 200, Rate), 1e-4);
        Assert.Equal(.4, Amplitude(pcm, 400, Rate), 1e-4);
        Assert.True(Amplitude(pcm, 300, Rate) < 1e-4);
        Assert.True(Amplitude(pcm, 100, Rate) < 1e-4);
    }

    [Fact]
    public void StereoChannelsShareTheCarrierPhase()
    {
        var modulator = new VoiceRingModulator(Rate, 2, new RingModulatorSettings(true, 440));
        var pcm = new float[2 * 256];
        for (int frame = 0; frame < 256; frame++)
        {
            pcm[2 * frame] = .6f;
            pcm[2 * frame + 1] = -.3f;
        }

        modulator.Process(pcm);

        for (int frame = 0; frame < 256; frame++)
        {
            float carrier = Carrier(440, Rate, frame);
            Assert.Equal(.6f * carrier, pcm[2 * frame], 1e-6f);
            Assert.Equal(-.3f * carrier, pcm[2 * frame + 1], 1e-6f);
        }
    }

    [Fact]
    public void PhaseContinuesAcrossBlocksAndResetRestartsIt()
    {
        var settings = new RingModulatorSettings(true, 73.5, .8);
        var input = Sine(523.25, 44100, 44100 / 2, .7);

        var whole = input.ToArray();
        new VoiceRingModulator(44100, 1, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo meio segundo de quadros.
        var chunked = input.ToArray();
        var modulator = new VoiceRingModulator(44100, 1, settings);
        int[] sizes = [1, 0, 127, 480, 1024, 7, 4410];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(sizes[i % sizes.Length], chunked.Length - start);
            modulator.Process(chunked.AsSpan(start, size));
            start += size;
        }
        for (int n = 0; n < whole.Length; n++) Assert.Equal(whole[n], chunked[n], 1e-6f);

        // Depois do Reset, o mesmo bloco inicial sai igual ao de um processador novo.
        modulator.Reset();
        var again = input.AsSpan(0, 1000).ToArray();
        modulator.Process(again);
        for (int n = 0; n < again.Length; n++) Assert.Equal(whole[n], again[n]);
    }

    [Fact]
    public void LongSessionsKeepTheCarrierAccurate()
    {
        // Dez minutos de quadros a 48 kHz em blocos de 480: a fase acumulada e reduzida a
        // [0, 2π) continua próxima da portadora calculada direto pelo número do quadro.
        const long totalFrames = 48000L * 600;
        var modulator = new VoiceRingModulator(Rate, 1, new RingModulatorSettings(true, 997));
        var block = new float[480];
        long frame = 0;
        while (frame < totalFrames)
        {
            Array.Fill(block, 1f);
            modulator.Process(block);
            frame += block.Length;
        }

        Array.Fill(block, 1f);
        modulator.Process(block);
        for (int n = 0; n < block.Length; n++)
        {
            double expected = Math.Sin(2 * Math.PI * 997 * ((frame + n) % Rate) / Rate);
            Assert.Equal(expected, block[n], 1e-5);
        }
    }

    private static float Carrier(double frequency, int rate, long frame) =>
        (float)Math.Sin(2 * Math.PI * frequency * frame / rate);

    private static float[] Sine(double frequency, int rate, int frames, double amplitude)
    {
        var samples = new float[frames];
        for (int n = 0; n < frames; n++) samples[n] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * n / rate));
        return samples;
    }

    // Amplitude de um componente senoidal pela correlação com seno e cosseno na janela inteira.
    private static double Amplitude(float[] samples, double frequency, int rate)
    {
        double real = 0, imaginary = 0;
        for (int n = 0; n < samples.Length; n++)
        {
            double angle = 2 * Math.PI * frequency * n / rate;
            real += samples[n] * Math.Cos(angle);
            imaginary += samples[n] * Math.Sin(angle);
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / samples.Length;
    }
}
