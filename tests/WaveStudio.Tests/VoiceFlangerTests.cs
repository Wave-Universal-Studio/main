using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Flanger de voz (F9-I3) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoiceFlangerTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.False(FlangerSettings.Off.Enabled);
        Assert.False(FlangerSettings.Off.IsActive);
        Assert.False(new FlangerSettings(true, mix: 0).IsActive);
        Assert.True(new FlangerSettings(true).IsActive);

        var defaults = new FlangerSettings(true);
        Assert.Equal(.25, defaults.RateHz);
        Assert.Equal(4d, defaults.DelayMs);
        Assert.Equal(2d, defaults.DepthMs);
        Assert.Equal(.5, defaults.Feedback);
        Assert.Equal(.5, defaults.Mix);

        var lowest = new FlangerSettings(true, .05, 3, 0, -.9, 0);
        Assert.Equal(.05, lowest.RateHz);
        Assert.Equal(3d, lowest.DelayMs);
        Assert.Equal(0d, lowest.DepthMs);
        Assert.Equal(-.9, lowest.Feedback);
        Assert.Equal(0d, lowest.Mix);
        var highest = new FlangerSettings(true, 5, 8, 2, .9, 1);
        Assert.Equal(5d, highest.RateHz);
        Assert.Equal(8d, highest.DelayMs);
        Assert.Equal(2d, highest.DepthMs);
        Assert.Equal(.9, highest.Feedback);
        Assert.Equal(1d, highest.Mix);

        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, .049));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, 5.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, delayMs: 2.99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, delayMs: 8.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, delayMs: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, depthMs: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, depthMs: 2.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, depthMs: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, feedback: -.91));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, feedback: .91));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, feedback: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlangerSettings(true, mix: double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new FlangerSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VoiceFlanger(Rate, 1, null!));
        Assert.Throws<NotSupportedException>(() => new VoiceFlanger(96000, 1, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceFlanger(Rate, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VoiceFlanger(Rate, 3, settings));

        var stereo = new VoiceFlanger(Rate, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { FlangerSettings.Off, new FlangerSettings(false, 3, 3, 2, .9, 1), new FlangerSettings(true, 3, 3, 2, -.9, 0) })
        {
            var flanger = new VoiceFlanger(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            flanger.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Fact]
    public void FixedDelayWithoutDepthOrFeedbackRepeatsTheInputExactly()
    {
        // 4 ms a 48 kHz são 192 quadros inteiros: sem profundidade nem realimentação, a cópia
        // é o próprio sinal atrasado, sem interpolação, e lê silêncio antes de completar o atraso.
        var input = Ramp(1200, 1);
        var pcm = input.ToArray();
        new VoiceFlanger(Rate, 1, new FlangerSettings(true, 2, 4, 0, 0, 1)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++) Assert.Equal(n < 192 ? 0f : input[n - 192], pcm[n]);

        // 5 ms a 48 kHz são 240 quadros; com mix 0,5 em estéreo, cada canal soma metade
        // do original e metade da própria cópia atrasada.
        var stereoInput = Ramp(2 * 900, 2);
        var stereo = stereoInput.ToArray();
        new VoiceFlanger(Rate, 2, new FlangerSettings(true, .5, 5, 0, 0, .5)).Process(stereo);

        for (int index = 0; index < stereo.Length; index++)
        {
            float delayed = index < 2 * 240 ? 0f : stereoInput[index - 2 * 240];
            Assert.Equal(stereoInput[index] * .5f + delayed * .5f, stereo[index]);
        }
    }

    [Theory]
    [InlineData(.5)]
    [InlineData(-.5)]
    public void FeedbackRepeatsAnImpulseWithNormalizedDecay(double feedback)
    {
        // Atraso fixo de 192 quadros e mix 1: o impulso entra na linha atenuado por
        // 1 − |realimentação| e volta a cada 192 quadros multiplicado pela realimentação.
        var pcm = new float[1100];
        pcm[0] = 1;
        new VoiceFlanger(Rate, 1, new FlangerSettings(true, 1, 4, 0, feedback, 1)).Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = n > 0 && n % 192 == 0 ? (float)(.5 * Math.Pow(feedback, n / 192 - 1)) : 0f;
            Assert.Equal(expected, pcm[n]);
        }
    }

    [Fact]
    public void NormalizedFeedbackKeepsUnityGainAtCombPeaks()
    {
        // Sinal contínuo com atraso fixo: com realimentação positiva o contínuo cai num pico do
        // pente e sai com o mesmo nível; com negativa cai num vale, atenuado por
        // (1 − |r|) / (1 + |r|). Depois de 200 voltas, o resíduo do transitório é menor que 0,9^200.
        foreach (var (feedback, gain) in new[] { (.9, 1d), (-.9, .1 / 1.9) })
        {
            var pcm = Enumerable.Repeat(.5f, 144 * 200 + 480).ToArray();
            new VoiceFlanger(Rate, 1, new FlangerSettings(true, 1, 3, 0, feedback, 1)).Process(pcm);

            for (int n = pcm.Length - 480; n < pcm.Length; n++) Assert.Equal(.5 * gain, pcm[n], 1e-5);
        }
    }

    [Fact]
    public void ModulatedDelayWithFeedbackFollowsTheReference()
    {
        var settings = new FlangerSettings(true, 3, 3.7, 2, .7, .6);
        var input = Sine(523.25, 44100, 44100 / 2, .8);
        var pcm = input.ToArray();

        new VoiceFlanger(44100, 1, settings).Process(pcm);

        var expected = Reference(input, 1, 44100, settings);
        for (int n = 0; n < pcm.Length; n++) Assert.Equal(expected[n], pcm[n], 1e-5);
    }

    [Fact]
    public void StereoChannelsShareTheDelayModulation()
    {
        var settings = new FlangerSettings(true, 1.7, 6, 1.5, -.8, 1);
        const int frames = 4800;
        var input = new float[2 * frames];
        for (int frame = 0; frame < frames; frame++)
        {
            input[2 * frame] = (float)(.6 * Math.Sin(2 * Math.PI * 440 * frame / Rate));
            input[2 * frame + 1] = (float)(-.4 * Math.Sin(2 * Math.PI * 660 * frame / Rate));
        }
        var pcm = input.ToArray();

        new VoiceFlanger(Rate, 2, settings).Process(pcm);

        // A referência usa o mesmo atraso para os dois canais e lê e realimenta cada canal
        // só com o próprio histórico.
        var expected = Reference(input, 2, Rate, settings);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-5);
    }

    [Fact]
    public void ActiveFlangerSanitizesInvalidSamplesAlsoInTheDelayLine()
    {
        // 3 ms a 48 kHz são 144 quadros; sem realimentação e com mix 1 a saída é só a cópia.
        var flanger = new VoiceFlanger(Rate, 1, new FlangerSettings(true, 1, 3, 0, 0, 1));
        var pcm = Enumerable.Repeat(.5f, 600).ToArray();
        pcm[10] = float.NaN;
        pcm[20] = float.NegativeInfinity;
        pcm[30] = 2e12f;

        flanger.Process(pcm);

        for (int n = 0; n < pcm.Length; n++)
        {
            float expected = n < 144 || n is 154 or 164 or 174 ? 0f : .5f;
            Assert.Equal(expected, pcm[n]);
        }

        // Com realimentação forte e atraso modulado, as amostras inválidas também não chegam
        // à linha: toda a saída continua finita e dentro do pico válido.
        var modulated = new VoiceFlanger(Rate, 1, new FlangerSettings(true, 5, 3, 2, -.9, .5));
        var noisy = Enumerable.Repeat(.5f, 4800).ToArray();
        for (int n = 7; n < noisy.Length; n += 97) noisy[n] = n % 2 == 0 ? float.NaN : float.PositiveInfinity;

        modulated.Process(noisy);

        foreach (float sample in noisy) Assert.True(float.IsFinite(sample) && MathF.Abs(sample) <= .5f + 1e-6f, $"{sample}");
    }

    [Fact]
    public void OutputNeverExceedsTheInputPeak()
    {
        var random = new Random(20261208);
        var input = new float[2 * 24000];
        for (int index = 0; index < input.Length; index++) input[index] = (float)(random.NextDouble() * 2 - 1);
        float peak = input.Max(MathF.Abs);

        foreach (var settings in new[] { new FlangerSettings(true, 5, 3, 2, .9, 1), new FlangerSettings(true, .05, 8, 2, -.9, .5), new FlangerSettings(true, 2.5, 4.3, 1.3, .55, .3) })
        {
            var pcm = input.ToArray();
            new VoiceFlanger(Rate, 2, settings).Process(pcm);
            foreach (float sample in pcm) Assert.True(MathF.Abs(sample) <= peak + 1e-6f, $"{sample} > {peak}");
        }

        // Um seno na frequência de um pico do pente (atraso fixo de 192 quadros: 250 Hz) com
        // realimentação 0,9 é o pior caso de ressonância e ainda assim não passa do pico.
        var tone = Sine(250, Rate, Rate, .8);
        new VoiceFlanger(Rate, 1, new FlangerSettings(true, 1, 4, 0, .9, 1)).Process(tone);
        foreach (float sample in tone) Assert.True(MathF.Abs(sample) <= .8f + 1e-6f, $"{sample} > 0.8");
    }

    [Fact]
    public void ModulationContinuesAcrossBlocksAndResetRestartsIt()
    {
        var settings = new FlangerSettings(true, 4.2, 3.5, 1.8, .6, .6);
        var input = Sine(311.13, 44100, 44100 / 2, .7);

        var whole = input.ToArray();
        new VoiceFlanger(44100, 1, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo meio segundo de quadros.
        var chunked = input.ToArray();
        var flanger = new VoiceFlanger(44100, 1, settings);
        int[] sizes = [1, 0, 127, 480, 1024, 7, 4410];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(sizes[i % sizes.Length], chunked.Length - start);
            flanger.Process(chunked.AsSpan(start, size));
            start += size;
        }
        for (int n = 0; n < whole.Length; n++) Assert.Equal(whole[n], chunked[n]);

        // Depois do Reset, a linha de atraso (com a realimentação) volta ao silêncio e o LFO
        // à fase zero.
        flanger.Reset();
        var again = input.AsSpan(0, 3000).ToArray();
        flanger.Process(again);
        for (int n = 0; n < again.Length; n++) Assert.Equal(whole[n], again[n]);
    }

    [Fact]
    public void LongSessionsKeepTheDelayAccurate()
    {
        // Dez minutos de quadros a 48 kHz em blocos de 480: silêncio até o último décimo de
        // segundo, depois um seno. Silêncio com realimentação continua silêncio, então a
        // referência parte do início do tom com a linha vazia e o LFO no quadro absoluto.
        const long totalFrames = 48000L * 600;
        const long toneStart = totalFrames - 4800;
        var settings = new FlangerSettings(true, .5, 5, 2, .6, 1);
        var flanger = new VoiceFlanger(Rate, 1, settings);
        var block = new float[480];
        long frame = 0;
        while (frame < toneStart)
        {
            flanger.Process(block);
            frame += block.Length;
        }

        var input = new float[(int)(totalFrames - toneStart) + block.Length];
        for (int n = 0; n < input.Length; n++) input[n] = (float)(.8 * Math.Sin(2 * Math.PI * 440 * n / Rate));
        var output = input.ToArray();
        for (int offset = 0; offset < output.Length; offset += block.Length)
            flanger.Process(output.AsSpan(offset, block.Length));

        var expected = Reference(input, 1, Rate, settings, toneStart);
        for (int n = 0; n < output.Length; n++) Assert.Equal(expected[n], output[n], 1e-5);
    }

    // Flanger calculado em double, com o LFO pelo número absoluto do quadro e silêncio antes
    // do início: a linha guarda x·(1 − |r|) + r·cópia e a saída mistura x e a cópia.
    private static double[] Reference(float[] input, int channels, int rate, FlangerSettings settings, long firstFrame = 0)
    {
        double center = settings.DelayMs * rate / 1000;
        double depth = settings.DepthMs * rate / 1000;
        double feedback = settings.Feedback;
        double inputGain = 1 - Math.Abs(feedback);
        int frames = input.Length / channels;
        var line = new double[input.Length];
        var output = new double[input.Length];
        for (int frame = 0; frame < frames; frame++)
        {
            double delay = center + depth * Math.Sin(2 * Math.PI * settings.RateHz * (firstFrame + frame) / rate);
            double position = frame - delay;
            int older = (int)Math.Floor(position);
            double fraction = position - older;
            for (int channel = 0; channel < channels; channel++)
            {
                double previous = older < 0 ? 0 : line[older * channels + channel];
                double next = older + 1 < 0 ? 0 : line[(older + 1) * channels + channel];
                double delayed = previous * (1 - fraction) + next * fraction;
                int index = frame * channels + channel;
                line[index] = input[index] * inputGain + delayed * feedback;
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
