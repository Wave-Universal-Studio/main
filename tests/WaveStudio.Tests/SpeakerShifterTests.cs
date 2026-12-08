using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

// Speaker Shifter virtual (F10-I3): posição, distância, volume, mute e rotação do ouvinte por
// canal, calculados e renderizados em estéreo com PCM sintético, sem dispositivo, rota ou arquivo.
public sealed class SpeakerShifterTests
{
    private const int Rate = 48000;

    [Fact]
    public void PlacementValidatesItsRanges()
    {
        var placement = new SpeakerPlacement(-180, 10, 0, muted: true);
        Assert.Equal(-180d, placement.AzimuthDegrees);
        Assert.Equal(10d, placement.DistanceMeters);
        Assert.Equal(0d, placement.Volume);
        Assert.True(placement.Muted);
        var plain = new SpeakerPlacement(180);
        Assert.Equal(1d, plain.DistanceMeters);
        Assert.Equal(1d, plain.Volume);
        Assert.False(plain.Muted);

        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(-180.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(180.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(0, .99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(0, 10.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(0, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(0, volume: -.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerPlacement(0, volume: 1.01));
    }

    [Fact]
    public void ChannelOrderFollowsTheWindowsInterleavedLayout()
    {
        Assert.Equal(new[]
        {
            SpeakerChannel.FrontLeft, SpeakerChannel.FrontRight, SpeakerChannel.Center,
            SpeakerChannel.LowFrequency, SpeakerChannel.SideLeft, SpeakerChannel.SideRight
        }, SpeakerShifterSettings.ChannelOrder(SurroundLayout.Surround51));
        Assert.Equal(new[]
        {
            SpeakerChannel.FrontLeft, SpeakerChannel.FrontRight, SpeakerChannel.Center,
            SpeakerChannel.LowFrequency, SpeakerChannel.BackLeft, SpeakerChannel.BackRight,
            SpeakerChannel.SideLeft, SpeakerChannel.SideRight
        }, SpeakerShifterSettings.ChannelOrder(SurroundLayout.Surround71));
        Assert.Throws<NotSupportedException>(() => SpeakerShifterSettings.ChannelOrder((SurroundLayout)2));
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51, new double[] { -30, 30, 0, 0, -110, 110 })]
    [InlineData(SurroundLayout.Surround71, new double[] { -30, 30, 0, 0, -150, 150, -90, 90 })]
    public void DefaultsFollowTheStandardLayoutsAndDiscardTheLfe(SurroundLayout layout, double[] azimuths)
    {
        var settings = SpeakerShifterSettings.Default(layout);

        Assert.Equal(layout, settings.Layout);
        Assert.Equal(0d, settings.ListenerRotationDegrees);
        Assert.True(settings.Normalize);
        Assert.Equal(azimuths, settings.Placements.Select(placement => placement.AzimuthDegrees));
        Assert.All(settings.Placements, placement => Assert.Equal(1d, placement.DistanceMeters));
        Assert.All(settings.Placements, placement => Assert.False(placement.Muted));
        Assert.Equal(0d, settings.Placements[3].Volume);
        Assert.All(settings.Placements.Where((_, index) => index != 3), placement => Assert.Equal(1d, placement.Volume));
    }

    [Fact]
    public void SettingsRejectInvalidLayoutsRotationsAndPlacementLists()
    {
        Assert.Throws<NotSupportedException>(() => new SpeakerShifterSettings((SurroundLayout)2));
        Assert.Throws<NotSupportedException>(() => SpeakerShifterSettings.DefaultPlacements((SurroundLayout)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerShifterSettings(SurroundLayout.Surround51, listenerRotationDegrees: 180.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpeakerShifterSettings(SurroundLayout.Surround51, listenerRotationDegrees: double.NaN));
        Assert.Throws<ArgumentException>(() => new SpeakerShifterSettings(SurroundLayout.Surround71,
            SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround51)));
        var withNull = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround51);
        withNull[2] = null!;
        Assert.Throws<ArgumentNullException>(() => new SpeakerShifterSettings(SurroundLayout.Surround51, withNull));

        // A lista recebida é copiada: alterar o array depois não muda a configuração.
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround51);
        var settings = new SpeakerShifterSettings(SurroundLayout.Surround51, placements, -180, normalize: false);
        placements[0] = new SpeakerPlacement(90);
        Assert.Equal(-30d, settings.Placements[0].AzimuthDegrees);
        Assert.Equal(-180d, settings.ListenerRotationDegrees);
        Assert.False(settings.Normalize);
    }

    [Fact]
    public void ConstructorAndBlocksRejectUnsupportedFormats()
    {
        var settings = SpeakerShifterSettings.Default(SurroundLayout.Surround51);
        Assert.Throws<ArgumentNullException>(() => new SpeakerShifter(Rate, null!));
        Assert.Throws<NotSupportedException>(() => new SpeakerShifter(96000, settings));
        Assert.Throws<NotSupportedException>(() => new SpeakerShifter(32000, settings));

        var shifter = new SpeakerShifter(Rate, settings);
        Assert.Equal(6, shifter.InputChannels);
        Assert.Equal(SurroundLayout.Surround51, shifter.Layout);
        Assert.Throws<ArgumentException>(() => shifter.Process(new float[7], new float[2]));
        Assert.Throws<ArgumentException>(() => shifter.Process(new float[12], new float[2]));
        Assert.Throws<ArgumentException>(() => shifter.Process(new float[12], new float[6]));
        shifter.Process(ReadOnlySpan<float>.Empty, Span<float>.Empty);
    }

    [Theory]
    [InlineData(0d, 0d)]
    [InlineData(180d, 180d)]
    [InlineData(-180d, 180d)]
    [InlineData(190d, -170d)]
    [InlineData(-190d, 170d)]
    [InlineData(360d, 0d)]
    [InlineData(-330d, 30d)]
    [InlineData(540d, 180d)]
    public void WrapDegreesKeepsAnglesInTheHalfOpenRange(double degrees, double expected) =>
        Assert.Equal(expected, SpeakerShifter.WrapDegrees(degrees), 1e-12);

    [Theory]
    [InlineData(0d, .70710678118654752, .70710678118654752)]
    [InlineData(-90d, 1d, 0d)]
    [InlineData(90d, 0d, 1d)]
    [InlineData(-30d, .92387953251128674, .38268343236508978)]
    [InlineData(30d, .38268343236508978, .92387953251128674)]
    [InlineData(180d, .70710678118654752, .70710678118654752)]
    public void PanIsConstantPowerFromFullLeftToFullRight(double azimuth, double expectedLeft, double expectedRight)
    {
        var (left, right) = SpeakerShifter.PanGains(azimuth);

        Assert.Equal(expectedLeft, left, 1e-12);
        Assert.Equal(expectedRight, right, 1e-12);
        Assert.Equal(1, left * left + right * right, 1e-12);
    }

    [Fact]
    public void PanCannotTellFrontFromBackWithoutHrtf()
    {
        // Limitação documentada: sem HRTF, o panorama estéreo espelha trás na frente.
        foreach (double azimuth in new[] { 10d, 30d, 45d, 80d })
        {
            Assert.Equal(SpeakerShifter.PanGains(azimuth).Left, SpeakerShifter.PanGains(180 - azimuth).Left, 1e-12);
            Assert.Equal(SpeakerShifter.PanGains(-azimuth).Right, SpeakerShifter.PanGains(azimuth - 180).Right, 1e-12);
        }
    }

    [Theory]
    [InlineData(1d, 48000, 0)]
    [InlineData(2d, 48000, 140)]
    [InlineData(10d, 48000, 1259)]
    [InlineData(2d, 44100, 129)]
    [InlineData(10d, 44100, 1157)]
    [InlineData(1.5d, 44100, 64)]
    public void DelayIsTheExtraPropagationTimeBeyondOneMeter(double distance, int rate, int expectedFrames)
    {
        // (distância − 1) / 343 · taxa, arredondado: 1/343·48000 = 139,94; 9/343·48000 = 1.259,48;
        // 1/343·44100 = 128,57; 9/343·44100 = 1.157,14; 0,5/343·44100 = 64,29.
        Assert.Equal(expectedFrames, SpeakerShifter.DelayFramesFor(distance, rate));
    }

    [Fact]
    public void CalculationCombinesRotationVolumeDistanceMuteAndNormalization()
    {
        // Referência escrita aqui, independente da classe: azimute efetivo, ganho volume/distância,
        // panorama de potência constante por sen(azimute) e normalização por max(1, ΣL, ΣR).
        SpeakerPlacement[] placements =
        [
            new(-30, 2, .8), new(30, 1, 1, muted: true), new(0, 4, .5), new(170, 3, 1),
            new(-150, 10, 1), new(150, 1, .25), new(-90, 1.5, .6), new(100, 1, 1)
        ];
        foreach (var (rotation, normalize) in new[] { (0d, true), (90d, true), (-135d, false), (180d, true) })
        {
            var shifter = new SpeakerShifter(44100, new SpeakerShifterSettings(SurroundLayout.Surround71, placements, rotation, normalize));

            double[] left = new double[8], right = new double[8];
            double[] azimuths = new double[8];
            for (int channel = 0; channel < 8; channel++)
            {
                var placement = placements[channel];
                double azimuth = placement.AzimuthDegrees - rotation;
                while (azimuth > 180) azimuth -= 360;
                while (azimuth <= -180) azimuth += 360;
                azimuths[channel] = azimuth;
                double gain = placement.Muted ? 0 : placement.Volume / placement.DistanceMeters;
                double position = channel == 3 ? 0 : Math.Sin(azimuth * Math.PI / 180);
                left[channel] = gain * Math.Cos((position + 1) * Math.PI / 4);
                right[channel] = gain * Math.Sin((position + 1) * Math.PI / 4);
            }
            double scale = normalize ? 1 / Math.Max(1, Math.Max(left.Sum(), right.Sum())) : 1;

            Assert.Equal(scale, shifter.NormalizationScale, 1e-12);
            for (int channel = 0; channel < 8; channel++)
            {
                var result = shifter.Channels[channel];
                Assert.Equal(SpeakerShifterSettings.ChannelOrder(SurroundLayout.Surround71)[channel], result.Channel);
                Assert.Equal(azimuths[channel], result.EffectiveAzimuthDegrees, 1e-12);
                Assert.Equal(SpeakerShifter.DelayFramesFor(placements[channel].DistanceMeters, 44100), result.DelayFrames);
                Assert.Equal(left[channel] * scale, result.LeftGain, 1e-12);
                Assert.Equal(right[channel] * scale, result.RightGain, 1e-12);
            }
            Assert.Equal(0d, shifter.Channels[1].DistanceGain);
            Assert.Equal(1d / 3, shifter.Channels[3].DistanceGain, 1e-12);
            // O LFE fica no centro do panorama, qualquer que seja o azimute.
            Assert.Equal(shifter.Channels[3].LeftGain, shifter.Channels[3].RightGain, 1e-12);
        }
    }

    [Fact]
    public void RotationMovesEverySourceTheOppositeWay()
    {
        var turnedRight = new SpeakerShifter(Rate, new SpeakerShifterSettings(SurroundLayout.Surround51, listenerRotationDegrees: 90));

        // FL (−30°) passa a −120°, FR (30°) a −60°, C a −90° (inteiro à esquerda), SR (110°) a 20°.
        Assert.Equal(-120d, turnedRight.Channels[0].EffectiveAzimuthDegrees, 1e-12);
        Assert.Equal(-60d, turnedRight.Channels[1].EffectiveAzimuthDegrees, 1e-12);
        Assert.Equal(-90d, turnedRight.Channels[2].EffectiveAzimuthDegrees, 1e-12);
        Assert.Equal(20d, turnedRight.Channels[5].EffectiveAzimuthDegrees, 1e-12);
        Assert.Equal(0, turnedRight.Channels[2].RightGain, 1e-12);
        Assert.True(turnedRight.Channels[2].LeftGain > 0);
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51, 44100)]
    [InlineData(SurroundLayout.Surround71, 48000)]
    public void EachChannelImpulseArrivesAfterItsDelayWithItsGains(SurroundLayout layout, int rate)
    {
        int channels = (int)layout;
        var placements = new SpeakerPlacement[channels];
        for (int channel = 0; channel < channels; channel++)
            placements[channel] = new SpeakerPlacement(-170 + channel * 45, 1 + channel * .75, 1 - channel * .1);
        var settings = new SpeakerShifterSettings(layout, placements, 15);
        const int frames = 2048;

        for (int channel = 0; channel < channels; channel++)
        {
            var shifter = new SpeakerShifter(rate, settings);
            float[] input = new float[frames * channels];
            input[5 * channels + channel] = .9f;
            float[] output = new float[frames * 2];

            shifter.Process(input, output);

            var result = shifter.Channels[channel];
            int arrival = 5 + result.DelayFrames;
            for (int frame = 0; frame < frames; frame++)
            {
                double expectedLeft = frame == arrival ? .9f * result.LeftGain : 0;
                double expectedRight = frame == arrival ? .9f * result.RightGain : 0;
                Assert.Equal(expectedLeft, output[frame * 2], 1e-7);
                Assert.Equal(expectedRight, output[frame * 2 + 1], 1e-7);
            }
            Assert.True(result.LeftGain + result.RightGain > 0);
        }
    }

    [Fact]
    public void MutedAndSilentChannelsContributeNothing()
    {
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround51);
        placements[0] = new SpeakerPlacement(-30, muted: true);
        placements[1] = new SpeakerPlacement(30, volume: 0);
        var shifter = new SpeakerShifter(Rate, new SpeakerShifterSettings(SurroundLayout.Surround51, placements));
        const int frames = 512;
        float[] input = new float[frames * 6];
        var random = new Random(3);
        // FL, FR e LFE (padrão: volume 0) com ruído; os demais em silêncio.
        for (int frame = 0; frame < frames; frame++)
            foreach (int channel in new[] { 0, 1, 3 })
                input[frame * 6 + channel] = (float)(random.NextDouble() * 2 - 1);
        float[] output = new float[frames * 2];

        shifter.Process(input, output);

        Assert.All(output, sample => Assert.Equal(0f, sample));
        Assert.Equal(0d, shifter.Channels[0].LeftGain);
        Assert.Equal(0d, shifter.Channels[1].RightGain);
    }

    [Fact]
    public void ProcessMatchesTheDoublePrecisionReferenceWithDelays()
    {
        const int frames = 3000;
        SpeakerPlacement[] placements =
        [
            new(-45, 1.2), new(60, 2.5, .7), new(0, 1, .9), new(0, 1, .4), new(-120, 3), new(135, 1.75, .6)
        ];
        var shifter = new SpeakerShifter(Rate, new SpeakerShifterSettings(SurroundLayout.Surround51, placements, -20));
        float[] input = RandomPcm(frames, 6, 7);
        float[] output = new float[frames * 2];

        shifter.Process(input, output);

        for (int frame = 0; frame < frames; frame++)
        {
            double left = 0, right = 0;
            for (int channel = 0; channel < 6; channel++)
            {
                var result = shifter.Channels[channel];
                int source = frame - result.DelayFrames;
                double sample = source >= 0 ? input[source * 6 + channel] : 0;
                left += sample * result.LeftGain;
                right += sample * result.RightGain;
            }
            Assert.Equal(left, output[frame * 2], 1e-6);
            Assert.Equal(right, output[frame * 2 + 1], 1e-6);
        }
    }

    [Theory]
    [InlineData(SurroundLayout.Surround51)]
    [InlineData(SurroundLayout.Surround71)]
    public void NormalizedPeakNeverExceedsTheLargestInputPeak(SurroundLayout layout)
    {
        int channels = (int)layout;
        const int frames = 4096;
        // Todos os canais no mesmo lado e em fase: o pior caso para a soma de um lado.
        var allLeft = Enumerable.Range(0, channels).Select(_ => new SpeakerPlacement(-90)).ToArray();
        foreach (var settings in new[]
        {
            SpeakerShifterSettings.Default(layout),
            new SpeakerShifterSettings(layout, allLeft),
            new SpeakerShifterSettings(layout, SpeakerShifterSettings.DefaultPlacements(layout), 75)
        })
        {
            float[] inPhase = Enumerable.Repeat(1f, frames * channels).ToArray();
            foreach (float[] input in new[] { inPhase, RandomPcm(frames, channels, 13) })
            {
                float peak = input.Max(sample => MathF.Abs(sample));
                float[] output = new float[frames * 2];
                new SpeakerShifter(Rate, settings).Process(input, output);
                Assert.All(output, sample => Assert.True(Math.Abs(sample) <= peak + 1e-6f));
            }
        }

        // Com todos à esquerda, a soma desse lado é 1 depois da normalização: fundo de escala vira 1;
        // a direita recebe só a metade do LFE (no centro, cos 45°), dividida pela mesma soma.
        var full = new SpeakerShifter(Rate, new SpeakerShifterSettings(layout, allLeft));
        float[] ones = Enumerable.Repeat(1f, 16 * channels).ToArray();
        float[] result = new float[32];
        full.Process(ones, result);
        Assert.Equal(1f, result[^2], 1e-6f);
        Assert.Equal(Math.Sqrt(.5) / (channels - 1 + Math.Sqrt(.5)), result[^1], 1e-6);
    }

    [Fact]
    public void WithoutNormalizationTheInPhaseSumIsNotLimited()
    {
        var allLeft = Enumerable.Range(0, 6).Select(_ => new SpeakerPlacement(-90)).ToArray();
        var shifter = new SpeakerShifter(Rate, new SpeakerShifterSettings(SurroundLayout.Surround51, allLeft, normalize: false));
        float[] output = new float[2];

        shifter.Process(Enumerable.Repeat(1f, 6).ToArray(), output);

        Assert.Equal(1d, shifter.NormalizationScale);
        // Cinco canais direcionais inteiros à esquerda e o LFE no centro (cos 45°).
        Assert.Equal(5 + Math.Sqrt(.5), output[0], 1e-5);
        Assert.Equal(Math.Sqrt(.5), output[1], 1e-6);
    }

    [Fact]
    public void QuietLayoutsAreNotBoostedByNormalization()
    {
        // Com as somas abaixo de 1, a normalização não aumenta o volume escolhido.
        var placements = Enumerable.Range(0, 6).Select(_ => new SpeakerPlacement(0, 10, .5)).ToArray();
        var shifter = new SpeakerShifter(Rate, new SpeakerShifterSettings(SurroundLayout.Surround51, placements));

        Assert.Equal(1d, shifter.NormalizationScale);
        Assert.Equal(.05 * Math.Sqrt(.5), shifter.Channels[0].LeftGain, 1e-12);
    }

    [Fact]
    public void InvalidSamplesBecomeSilenceAlsoInTheDelayLines()
    {
        const int frames = 1024;
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround71)
            .Select((placement, index) => new SpeakerPlacement(placement.AzimuthDegrees, 1 + index, 1)).ToArray();
        var settings = new SpeakerShifterSettings(SurroundLayout.Surround71, placements);
        float[] clean = RandomPcm(frames, 8, 17);
        float[] dirty = (float[])clean.Clone();
        float[] invalid = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, -2e12f];
        for (int i = 0; i < invalid.Length; i++)
        {
            int index = 41 + i * 503;
            dirty[index] = invalid[i];
            clean[index] = 0;
        }
        float[] cleanOutput = new float[frames * 2];
        float[] dirtyOutput = new float[frames * 2];

        new SpeakerShifter(Rate, settings).Process(clean, cleanOutput);
        new SpeakerShifter(Rate, settings).Process(dirty, dirtyOutput);

        Assert.Equal(cleanOutput, dirtyOutput);
        Assert.All(dirtyOutput, sample => Assert.True(float.IsFinite(sample)));
    }

    [Fact]
    public void BlocksAreContinuousSharedBuffersWorkAndResetRestartsTheDelayLines()
    {
        const int frames = 4096;
        var placements = SpeakerShifterSettings.DefaultPlacements(SurroundLayout.Surround71)
            .Select((placement, index) => new SpeakerPlacement(placement.AzimuthDegrees, 1 + index * 1.25, .9)).ToArray();
        var shifter = new SpeakerShifter(44100, new SpeakerShifterSettings(SurroundLayout.Surround71, placements, 30));
        float[] input = RandomPcm(frames, 8, 23);
        float[] reference = new float[frames * 2];
        shifter.Process(input, reference);

        foreach (int block in new[] { 1, 333, 480, frames })
        {
            shifter.Reset();
            float[] split = new float[frames * 2];
            for (int start = 0; start < frames; start += block)
            {
                int count = Math.Min(block, frames - start);
                shifter.Process(input.AsSpan(start * 8, count * 8), split.AsSpan(start * 2, count * 2));
            }
            Assert.Equal(reference, split);
        }

        // A saída pode ocupar o início do mesmo buffer da entrada.
        shifter.Reset();
        float[] shared = (float[])input.Clone();
        shifter.Process(shared, shared.AsSpan(0, frames * 2));
        Assert.Equal(reference, shared.Take(frames * 2));
    }

    private static float[] RandomPcm(int frames, int channels, int seed)
    {
        var random = new Random(seed);
        float[] pcm = new float[frames * channels];
        for (int n = 0; n < pcm.Length; n++) pcm[n] = (float)(random.NextDouble() * 2 - 1);
        return pcm;
    }
}
