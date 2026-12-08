using System.Numerics;
using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Phaser de voz (F9-I4) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoicePhaserTests
{
    private const int Rate = 48000;

    [Fact]
    public void SettingsAreOffByDefaultAndValidateTheirRanges()
    {
        Assert.False(PhaserSettings.Off.Enabled);
        Assert.False(PhaserSettings.Off.IsActive);
        Assert.False(new PhaserSettings(true, mix: 0).IsActive);
        Assert.True(new PhaserSettings(true).IsActive);

        var defaults = new PhaserSettings(true);
        Assert.Equal(.5, defaults.RateHz);
        Assert.Equal(800d, defaults.CenterHz);
        Assert.Equal(1d, defaults.DepthOctaves);
        Assert.Equal(4, defaults.Stages);
        Assert.Equal(.5, defaults.Mix);

        var lowest = new PhaserSettings(true, .05, 200, 0, 2, 0);
        Assert.Equal(.05, lowest.RateHz);
        Assert.Equal(200d, lowest.CenterHz);
        Assert.Equal(0d, lowest.DepthOctaves);
        Assert.Equal(2, lowest.Stages);
        Assert.Equal(0d, lowest.Mix);
        var highest = new PhaserSettings(true, 5, 2000, 2, 8, 1);
        Assert.Equal(5d, highest.RateHz);
        Assert.Equal(2000d, highest.CenterHz);
        Assert.Equal(2d, highest.DepthOctaves);
        Assert.Equal(8, highest.Stages);
        Assert.Equal(1d, highest.Mix);
        Assert.Equal(6, new PhaserSettings(true, stages: 6).Stages);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, .049));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, 5.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, centerHz: 199.9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, centerHz: 2000.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, centerHz: double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, depthOctaves: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, depthOctaves: 2.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, depthOctaves: double.NaN));
        foreach (int stages in new[] { -2, 0, 1, 3, 5, 7, 9, 10 })
            Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, stages: stages));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, mix: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, mix: 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhaserSettings(true, mix: double.NegativeInfinity));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = new PhaserSettings(true);
        Assert.Throws<ArgumentNullException>(() => new VoicePhaser(Rate, 1, null!));
        Assert.Throws<NotSupportedException>(() => new VoicePhaser(96000, 1, settings));
        Assert.Throws<NotSupportedException>(() => new VoicePhaser(Rate, 0, settings));
        Assert.Throws<NotSupportedException>(() => new VoicePhaser(Rate, 3, settings));

        var stereo = new VoicePhaser(Rate, 2, settings);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void InactiveSettingsPassValidSamplesUnchangedAndSanitizeInvalidInput(int rate, int channels)
    {
        foreach (var settings in new[] { PhaserSettings.Off, new PhaserSettings(false, 3, 2000, 2, 8, 1), new PhaserSettings(true, 3, 200, 2, 2, 0) })
        {
            var phaser = new VoicePhaser(rate, channels, settings);
            float[] pcm = [-0f, 1.25f, -.3f, float.NaN, float.PositiveInfinity, float.MaxValue];

            phaser.Process(pcm);

            Assert.Equal(new[] { -0f, 1.25f, -.3f, 0, 0, 0 }, pcm);
            Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        }
    }

    [Theory]
    // Dois estágios na própria frequência central somam 180°: com mix 0,5 o tom se cancela
    // (ganho esperado zero).
    [InlineData(48000, 800d, 2, .5, 800d)]
    [InlineData(44100, 300d, 4, .5, 1000d)]
    [InlineData(48000, 1500d, 8, 1d, 440d)]
    [InlineData(44100, 2000d, 6, .3, 2500d)]
    public void FixedFiltersFollowTheSteadyStateResponse(int rate, double centerHz, int stages, double mix, double toneHz)
    {
        // Sem profundidade, os filtros são fixos: depois do transitório, um seno sai com o
        // ganho e a fase de (1 − mix) + mix·H(e^jω)^estágios, em que H é o passa-tudo de
        // primeira ordem (a + e^−jω) / (1 + a·e^−jω). Com mix 1 o ganho é sempre 1.
        const int frames = 8000;
        const double amplitude = .8;
        var pcm = Sine(toneHz, rate, frames, amplitude);
        new VoicePhaser(rate, 1, new PhaserSettings(true, 1, centerHz, 0, stages, mix)).Process(pcm);

        double tangent = Math.Tan(Math.PI * centerHz / rate);
        double a = (tangent - 1) / (tangent + 1);
        double omega = 2 * Math.PI * toneHz / rate;
        var delay = Complex.Exp(new Complex(0, -omega));
        var response = (1 - mix) + mix * Complex.Pow((a + delay) / (1 + a * delay), stages);

        for (int n = frames - 1000; n < frames; n++)
        {
            double expected = amplitude * response.Magnitude * Math.Sin(omega * n + response.Phase);
            Assert.Equal(expected, pcm[n], 1e-5);
        }
    }

    [Fact]
    public void ModulatedFiltersFollowTheReference()
    {
        var settings = new PhaserSettings(true, 3, 600, 1.7, 6, .6);
        var input = Sine(523.25, 44100, 44100 / 2, .8);
        var pcm = input.ToArray();

        new VoicePhaser(44100, 1, settings).Process(pcm);

        var expected = Reference(input, 1, 44100, settings);
        for (int n = 0; n < pcm.Length; n++) Assert.Equal(expected[n], pcm[n], 1e-5);
    }

    [Fact]
    public void StereoChannelsShareTheModulation()
    {
        var settings = new PhaserSettings(true, 1.7, 1200, 2, 8, 1);
        const int frames = 4800;
        var input = new float[2 * frames];
        for (int frame = 0; frame < frames; frame++)
        {
            input[2 * frame] = (float)(.6 * Math.Sin(2 * Math.PI * 440 * frame / Rate));
            input[2 * frame + 1] = (float)(-.4 * Math.Sin(2 * Math.PI * 660 * frame / Rate));
        }
        var pcm = input.ToArray();

        new VoicePhaser(Rate, 2, settings).Process(pcm);

        // A referência usa o mesmo coeficiente para os dois canais e filtra cada canal só com
        // os próprios estados.
        var expected = Reference(input, 2, Rate, settings);
        for (int index = 0; index < pcm.Length; index++) Assert.Equal(expected[index], pcm[index], 1e-5);
    }

    [Fact]
    public void ActivePhaserSanitizesInvalidSamplesBeforeTheFilters()
    {
        // Um phaser que recebe amostras inválidas deve sair idêntico a outro que recebe
        // silêncio nessas posições: nada inválido chega aos estados dos filtros.
        var settings = new PhaserSettings(true, 5, 200, 2, 8, .5);
        var clean = Sine(700, Rate, 4800, .5);
        var noisy = clean.ToArray();
        for (int n = 7; n < noisy.Length; n += 97)
        {
            noisy[n] = (n % 3) switch { 0 => float.NaN, 1 => float.PositiveInfinity, _ => -2e12f };
            clean[n] = 0;
        }

        new VoicePhaser(Rate, 1, settings).Process(clean);
        new VoicePhaser(Rate, 1, settings).Process(noisy);

        Assert.Equal(clean, noisy);
        Assert.All(noisy, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void OutputEnergyNeverExceedsTheInputEnergyAndDecaysAfterTheInputStops()
    {
        // A treliça normalizada não cria energia mesmo com o coeficiente mudando a cada quadro,
        // e o mix é convexo: desde o início, a energia acumulada da saída fica abaixo da
        // energia acumulada da entrada (a margem cobre o arredondamento da saída em float).
        // O pico não é limitado, e o teste não o exige. Depois da entrada, um segundo de
        // silêncio basta para os estados decaírem.
        var random = new Random(20261208);
        const int frames = 12000;
        const int silentFrames = 48000;
        var noise = new float[2 * frames];
        for (int index = 0; index < noise.Length; index++) noise[index] = (float)(random.NextDouble() * 2 - 1);

        foreach (int rate in new[] { 44100, 48000 })
        foreach (var settings in new[] { new PhaserSettings(true, 5, 200, 2, 8, 1), new PhaserSettings(true, .05, 2000, 2, 2, .5), new PhaserSettings(true, 2.5, 500, 1.3, 6, .3) })
        {
            var pcm = new float[noise.Length + 2 * silentFrames];
            noise.CopyTo(pcm, 0);
            new VoicePhaser(rate, 2, settings).Process(pcm);

            double inputEnergy = 0;
            double outputEnergy = 0;
            for (int index = 0; index < pcm.Length; index++)
            {
                double input = index < noise.Length ? noise[index] : 0;
                inputEnergy += input * input;
                outputEnergy += (double)pcm[index] * pcm[index];
                if (outputEnergy > inputEnergy * (1 + 1e-6) + 1e-12)
                    Assert.Fail($"{rate} Hz, amostra {index}: {outputEnergy} > {inputEnergy}");
            }
            for (int index = pcm.Length - 2 * 4800; index < pcm.Length; index++)
                Assert.True(MathF.Abs(pcm[index]) < 1e-6f, $"{rate} Hz, amostra {index}: {pcm[index]}");
        }
    }

    [Fact]
    public void ModulationContinuesAcrossBlocksAndResetRestartsIt()
    {
        var settings = new PhaserSettings(true, 4.2, 900, 1.8, 4, .6);
        var input = Sine(311.13, 44100, 44100 / 2, .7);

        var whole = input.ToArray();
        new VoicePhaser(44100, 1, settings).Process(whole);

        // Blocos de tamanhos variados, incluindo vazio, cobrem o mesmo meio segundo de quadros.
        var chunked = input.ToArray();
        var phaser = new VoicePhaser(44100, 1, settings);
        int[] sizes = [1, 0, 127, 480, 1024, 7, 4410];
        int start = 0;
        for (int i = 0; start < chunked.Length; i++)
        {
            int size = Math.Min(sizes[i % sizes.Length], chunked.Length - start);
            phaser.Process(chunked.AsSpan(start, size));
            start += size;
        }
        for (int n = 0; n < whole.Length; n++) Assert.Equal(whole[n], chunked[n]);

        // Depois do Reset, os estados dos filtros voltam a zero e o LFO à fase zero.
        phaser.Reset();
        var again = input.AsSpan(0, 3000).ToArray();
        phaser.Process(again);
        for (int n = 0; n < again.Length; n++) Assert.Equal(whole[n], again[n]);
    }

    [Fact]
    public void LongSessionsKeepTheModulationAccurate()
    {
        // Dez minutos de quadros a 48 kHz em blocos de 480: silêncio até o último décimo de
        // segundo, depois um seno. Silêncio mantém os estados em zero, então a referência
        // parte do início do tom com os filtros zerados e o LFO no quadro absoluto.
        const long totalFrames = 48000L * 600;
        const long toneStart = totalFrames - 4800;
        var settings = new PhaserSettings(true, .5, 800, 2, 2, .5);
        var phaser = new VoicePhaser(Rate, 1, settings);
        var block = new float[480];
        long frame = 0;
        while (frame < toneStart)
        {
            phaser.Process(block);
            frame += block.Length;
        }

        var input = new float[(int)(totalFrames - toneStart) + block.Length];
        for (int n = 0; n < input.Length; n++) input[n] = (float)(.8 * Math.Sin(2 * Math.PI * 440 * n / Rate));
        var output = input.ToArray();
        for (int offset = 0; offset < output.Length; offset += block.Length)
            phaser.Process(output.AsSpan(offset, block.Length));

        var expected = Reference(input, 1, Rate, settings, toneStart);
        for (int n = 0; n < output.Length; n++) Assert.Equal(expected[n], output[n], 1e-5);
    }

    // Phaser calculado em double, com o LFO pelo número absoluto do quadro e estados zerados
    // no início: cada estágio é a treliça normalizada y = a·x + c·u, u' = c·x − a·u.
    private static double[] Reference(float[] input, int channels, int rate, PhaserSettings settings, long firstFrame = 0)
    {
        int frames = input.Length / channels;
        var states = new double[channels, settings.Stages];
        var output = new double[input.Length];
        for (int frame = 0; frame < frames; frame++)
        {
            double lfo = Math.Sin(2 * Math.PI * settings.RateHz * (firstFrame + frame) / rate);
            double breakHz = settings.CenterHz * Math.Pow(2, settings.DepthOctaves * lfo);
            double tangent = Math.Tan(Math.PI * breakHz / rate);
            double a = (tangent - 1) / (tangent + 1);
            double c = Math.Sqrt(1 - a * a);
            for (int channel = 0; channel < channels; channel++)
            {
                int index = frame * channels + channel;
                double signal = input[index];
                for (int stage = 0; stage < settings.Stages; stage++)
                {
                    double previous = states[channel, stage];
                    states[channel, stage] = c * signal - a * previous;
                    signal = a * signal + c * previous;
                }
                output[index] = input[index] * (1 - settings.Mix) + signal * settings.Mix;
            }
        }
        return output;
    }

    private static float[] Sine(double frequency, int rate, int frames, double amplitude)
    {
        var samples = new float[frames];
        for (int n = 0; n < frames; n++) samples[n] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * n / rate));
        return samples;
    }
}
