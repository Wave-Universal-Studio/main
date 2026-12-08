using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Presets de voz (F9-I7) com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class VoicePresetChainTests
{
    private const int Rate = 48000;

    private static readonly VoiceEffectPreset[] ActivePresets =
        [VoiceEffectPreset.Robot, VoiceEffectPreset.Radio, VoiceEffectPreset.Telephone, VoiceEffectPreset.Megaphone];

    [Fact]
    public void RecipesAreOffByDefaultAndCombineTheExpectedStages()
    {
        Assert.Equal(VoiceEffectPreset.Off, default(VoiceEffectPreset));

        var off = VoicePresetRecipe.For(VoiceEffectPreset.Off);
        Assert.Equal(VoiceEffectPreset.Off, off.Preset);
        Assert.False(off.BandFilter.IsActive);
        Assert.False(off.Saturation.Enabled);
        Assert.False(off.RingModulator.IsActive);
        Assert.False(off.IsActive);

        var robot = VoicePresetRecipe.For(VoiceEffectPreset.Robot);
        Assert.Equal(VoiceEffectPreset.Robot, robot.Preset);
        Assert.False(robot.BandFilter.IsActive);
        Assert.False(robot.Saturation.Enabled);
        Assert.True(robot.RingModulator.IsActive);
        Assert.Equal(50d, robot.RingModulator.FrequencyHz);
        Assert.Equal(1d, robot.RingModulator.Mix);
        Assert.True(robot.IsActive);

        AssertBandAndSaturation(VoiceEffectPreset.Radio, 400, 4000, 9, 0, .5);
        AssertBandAndSaturation(VoiceEffectPreset.Telephone, 300, 3400, 6, 0, .3);
        AssertBandAndSaturation(VoiceEffectPreset.Megaphone, 700, 2800, 18, -3, 1);

        Assert.Same(VoicePresetRecipe.For(VoiceEffectPreset.Radio), VoicePresetRecipe.For(VoiceEffectPreset.Radio));
        Assert.Throws<ArgumentOutOfRangeException>(() => VoicePresetRecipe.For((VoiceEffectPreset)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => VoicePresetRecipe.For((VoiceEffectPreset)(-1)));
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new VoicePresetChain(Rate, 1, (VoiceEffectPreset)99));
        Assert.Throws<NotSupportedException>(() => new VoicePresetChain(96000, 1, VoiceEffectPreset.Robot));
        Assert.Throws<NotSupportedException>(() => new VoicePresetChain(Rate, 0, VoiceEffectPreset.Robot));
        Assert.Throws<NotSupportedException>(() => new VoicePresetChain(Rate, 3, VoiceEffectPreset.Off));

        var stereo = new VoicePresetChain(Rate, 2, VoiceEffectPreset.Telephone);
        Assert.Equal(VoiceEffectPreset.Telephone, stereo.Preset);
        Assert.Throws<ArgumentException>(() => stereo.Process(new float[3]));
        stereo.Process(Span<float>.Empty);
        Assert.Equal(0L, stereo.CeilingLimitedSamples);
    }

    [Theory]
    [InlineData(44100, 1)]
    [InlineData(48000, 2)]
    public void OffPassesValidSamplesUnchangedWithoutCeilingAndSanitizesInvalidInput(int rate, int channels)
    {
        var chain = new VoicePresetChain(rate, channels, VoiceEffectPreset.Off);
        float[] pcm = [-0f, 1.25f, -3f, float.NaN, float.PositiveInfinity, float.MaxValue];

        chain.Process(pcm);

        Assert.Equal(new[] { -0f, 1.25f, -3f, 0, 0, 0 }, pcm);
        Assert.Equal(BitConverter.SingleToInt32Bits(-0f), BitConverter.SingleToInt32Bits(pcm[0]));
        Assert.Equal(0L, chain.CeilingLimitedSamples);
    }

    [Theory]
    [InlineData(VoiceEffectPreset.Robot, 44100, 1)]
    [InlineData(VoiceEffectPreset.Robot, 48000, 2)]
    [InlineData(VoiceEffectPreset.Radio, 44100, 2)]
    [InlineData(VoiceEffectPreset.Radio, 48000, 1)]
    [InlineData(VoiceEffectPreset.Telephone, 44100, 1)]
    [InlineData(VoiceEffectPreset.Telephone, 48000, 2)]
    [InlineData(VoiceEffectPreset.Megaphone, 44100, 2)]
    [InlineData(VoiceEffectPreset.Megaphone, 48000, 1)]
    public void ActivePresetsMatchTheirStagesInOrderFollowedByTheCeilingAcrossBlocks(VoiceEffectPreset preset, int rate, int channels)
    {
        float[] input = Signal(rate, channels, rate / 2);
        float[] pcm = input.ToArray();

        // Blocos de tamanhos variados, incluindo um único quadro, para cobrir a continuidade dos estados.
        var chain = new VoicePresetChain(rate, channels, preset);
        int[] blockFrames = [1, 480, 333, 1024];
        for (int offset = 0, block = 0; offset < pcm.Length; block++)
        {
            int length = Math.Min(blockFrames[block % blockFrames.Length] * channels, pcm.Length - offset);
            chain.Process(pcm.AsSpan(offset, length));
            offset += length;
        }

        (float[] expected, long limited) = Reference(input, rate, channels, preset);
        Assert.Equal(expected, pcm);
        Assert.Equal(limited, chain.CeilingLimitedSamples);
        Assert.All(pcm, sample => Assert.InRange(sample, -VoicePresetChain.Ceiling, VoicePresetChain.Ceiling));
    }

    [Fact]
    public void LoudInputNeverPassesTheCeilingAndLimitedSamplesAreCounted()
    {
        // Onda quadrada de ±4 em 1 kHz: dentro da faixa de todos os presets e bem acima de 0 dBFS.
        float[] square = new float[Rate / 4];
        for (int n = 0; n < square.Length; n++) square[n] = n % 48 < 24 ? 4f : -4f;

        foreach (VoiceEffectPreset preset in ActivePresets)
        {
            var chain = new VoicePresetChain(Rate, 1, preset);
            float[] pcm = square.ToArray();

            chain.Process(pcm);

            Assert.All(pcm, sample => Assert.InRange(sample, -VoicePresetChain.Ceiling, VoicePresetChain.Ceiling));
            // No robô, a portadora só multiplica por |seno| ≤ 1, então 4·seno passa de 1 na maior
            // parte do ciclo; no telefone, a saturação leve (30%) deixa passar a parte linear do
            // filtro, cuja fundamental tem cerca de 5 de amplitude.
            if (preset is VoiceEffectPreset.Robot or VoiceEffectPreset.Telephone)
                Assert.True(chain.CeilingLimitedSamples > 0, preset.ToString());
        }
    }

    [Theory]
    [InlineData(VoiceEffectPreset.Radio, 44100)]
    [InlineData(VoiceEffectPreset.Radio, 48000)]
    [InlineData(VoiceEffectPreset.Telephone, 44100)]
    [InlineData(VoiceEffectPreset.Telephone, 48000)]
    [InlineData(VoiceEffectPreset.Megaphone, 44100)]
    [InlineData(VoiceEffectPreset.Megaphone, 48000)]
    public void BandPresetsKeepTheVoiceBandAndCutLowRumble(VoiceEffectPreset preset, int rate)
    {
        // Em nível baixo a saturação fica quase linear: o tom de 1,2 kHz (dentro das três faixas)
        // passa e o de 100 Hz cai pelo passa-altas de quarta ordem (simulação: razão de cerca de
        // 0,012 no telefone, 0,004 no rádio e 0,0004 no megafone).
        double rumble = SteadyRms(preset, rate, 100);
        double voice = SteadyRms(preset, rate, 1200);

        Assert.True(voice > .02, $"voz {voice}");
        Assert.True(rumble < voice * .03, $"graves {rumble}, voz {voice}");
    }

    [Fact]
    public void RobotMovesAToneToTheRingModulatorSidebands()
    {
        // 1 s a 48 kHz: 950, 1.000 e 1.050 Hz caem em raias exatas da DFT. Com mix 1, a saída é
        // 0,5·sen(1 kHz)·sen(50 Hz), ou seja, 0,25 em 950 Hz e 0,25 em 1.050 Hz, sem o tom original.
        float[] pcm = Sine(1000, Rate, Rate, .5);

        new VoicePresetChain(Rate, 1, VoiceEffectPreset.Robot).Process(pcm);

        Assert.Equal(.25, Magnitude(pcm, Rate, 950), 3e-3);
        Assert.Equal(.25, Magnitude(pcm, Rate, 1050), 3e-3);
        Assert.True(Magnitude(pcm, Rate, 1000) < 1e-3);
    }

    [Fact]
    public void ActivePresetsSanitizeInvalidSamplesBeforeTheStages()
    {
        foreach (VoiceEffectPreset preset in ActivePresets)
        {
            float[] clean = Signal(Rate, 2, 4800);
            float[] dirty = clean.ToArray();
            int[] invalid = [10, 1001, 2000, 7777];
            dirty[invalid[0]] = float.NaN;
            dirty[invalid[1]] = float.PositiveInfinity;
            dirty[invalid[2]] = 2e12f;
            dirty[invalid[3]] = float.NegativeInfinity;
            foreach (int index in invalid) clean[index] = 0;

            var dirtyChain = new VoicePresetChain(Rate, 2, preset);
            var cleanChain = new VoicePresetChain(Rate, 2, preset);
            dirtyChain.Process(dirty);
            cleanChain.Process(clean);

            Assert.Equal(clean, dirty);
            Assert.Equal(cleanChain.CeilingLimitedSamples, dirtyChain.CeilingLimitedSamples);
        }
    }

    [Fact]
    public void ResetRestartsEveryStageAndTheCeilingCount()
    {
        float[] loud = new float[2 * 4800];
        for (int n = 0; n < loud.Length; n++) loud[n] = n / 2 % 40 < 20 ? 3f : -3f;

        foreach (VoiceEffectPreset preset in ActivePresets)
        {
            float[] input = Signal(Rate, 2, 4800);
            var used = new VoicePresetChain(Rate, 2, preset);
            used.Process(loud.ToArray());
            used.Reset();
            Assert.Equal(0L, used.CeilingLimitedSamples);

            var fresh = new VoicePresetChain(Rate, 2, preset);
            float[] afterReset = input.ToArray();
            float[] expected = input.ToArray();
            used.Process(afterReset);
            fresh.Process(expected);

            Assert.Equal(expected, afterReset);
            Assert.Equal(fresh.CeilingLimitedSamples, used.CeilingLimitedSamples);
        }
    }

    private static void AssertBandAndSaturation(VoiceEffectPreset preset, double lowCutHz, double highCutHz,
        double driveDb, double outputDb, double intensity)
    {
        var recipe = VoicePresetRecipe.For(preset);
        Assert.Equal(preset, recipe.Preset);
        Assert.True(recipe.BandFilter.IsActive);
        Assert.Equal(lowCutHz, recipe.BandFilter.LowCutHz);
        Assert.Equal(highCutHz, recipe.BandFilter.HighCutHz);
        Assert.Equal(1d, recipe.BandFilter.Mix);
        Assert.True(recipe.Saturation.Enabled);
        Assert.True(recipe.Saturation.IsActive);
        Assert.Equal(driveDb, recipe.Saturation.DriveDb);
        Assert.Equal(0d, recipe.Saturation.InputDb);
        Assert.Equal(outputDb, recipe.Saturation.OutputDb);
        Assert.Equal(intensity, recipe.Saturation.Intensity);
        Assert.Equal(1d, recipe.Saturation.Mix);
        Assert.False(recipe.RingModulator.IsActive);
        Assert.True(recipe.IsActive);
    }

    // Referência: saneamento, cada estágio da receita como processador isolado e o teto de ±1.
    private static (float[] Output, long Limited) Reference(float[] input, int rate, int channels, VoiceEffectPreset preset)
    {
        var recipe = VoicePresetRecipe.For(preset);
        float[] pcm = input.ToArray();
        for (int n = 0; n < pcm.Length; n++)
            if (!PreviewDsp.IsValidSample(pcm[n])) pcm[n] = 0;
        if (recipe.BandFilter.IsActive) new VoiceBandFilter(rate, channels, recipe.BandFilter).Process(pcm);
        if (recipe.Saturation.IsActive) new MicrophoneDynamicsSaturation(rate, channels, recipe.Saturation).Process(pcm);
        if (recipe.RingModulator.IsActive) new VoiceRingModulator(rate, channels, recipe.RingModulator).Process(pcm);

        long limited = 0;
        for (int n = 0; n < pcm.Length; n++)
        {
            if (pcm[n] > 1) { pcm[n] = 1; limited++; }
            else if (pcm[n] < -1) { pcm[n] = -1; limited++; }
        }
        return (pcm, limited);
    }

    // Mistura determinística de dois tons e ruído com picos perto de 1,9, para acionar o teto.
    private static float[] Signal(int rate, int channels, int frames)
    {
        var random = new Random(20261208);
        float[] pcm = new float[frames * channels];
        for (int frame = 0; frame < frames; frame++)
        {
            for (int channel = 0; channel < channels; channel++)
            {
                double tone = channel == 0
                    ? .9 * Math.Sin(2 * Math.PI * 220 * frame / rate) + .7 * Math.Sin(2 * Math.PI * 1700 * frame / rate)
                    : -.6 * Math.Sin(2 * Math.PI * 330 * frame / rate) + .8 * Math.Sin(2 * Math.PI * 2500 * frame / rate);
                pcm[frame * channels + channel] = (float)(tone + .3 * (2 * random.NextDouble() - 1));
            }
        }
        return pcm;
    }

    private static double SteadyRms(VoiceEffectPreset preset, int rate, double frequency)
    {
        float[] pcm = Sine(frequency, rate, rate / 2, .05);
        new VoicePresetChain(rate, 1, preset).Process(pcm);

        // Descarta o primeiro quarto de segundo, em que os filtros ainda acomodam.
        double sum = 0;
        int start = rate / 4;
        for (int n = start; n < pcm.Length; n++) sum += (double)pcm[n] * pcm[n];
        return Math.Sqrt(sum / (pcm.Length - start));
    }

    private static double Magnitude(float[] pcm, int rate, double frequency)
    {
        double real = 0, imaginary = 0;
        for (int n = 0; n < pcm.Length; n++)
        {
            double angle = 2 * Math.PI * frequency * n / rate;
            real += pcm[n] * Math.Cos(angle);
            imaginary -= pcm[n] * Math.Sin(angle);
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / pcm.Length;
    }

    private static float[] Sine(double frequency, int rate, int frames, double amplitude)
    {
        float[] pcm = new float[frames];
        for (int n = 0; n < frames; n++) pcm[n] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * n / rate));
        return pcm;
    }
}
