using WaveStudio.Audio.Dsp;
using Xunit;

namespace WaveStudio.Tests;

public sealed class ParametricEqualizerTests
{
    public static TheoryData<int, ParametricFilterType, double, double, double, double> FilterProbes
    {
        get
        {
            var data = new TheoryData<int, ParametricFilterType, double, double, double, double>();
            foreach (int rate in new[] { 44100, 48000 })
            {
                data.Add(rate, ParametricFilterType.Peak, 12, 1000, 11.99, 12.01);
                data.Add(rate, ParametricFilterType.Peak, 12, 6000, 0.75, 0.78);
                data.Add(rate, ParametricFilterType.LowShelf, 12, 1000, 5.99, 6.01);
                data.Add(rate, ParametricFilterType.LowShelf, 12, 100, 11.97, 12.01);
                data.Add(rate, ParametricFilterType.HighShelf, -12, 1000, -6.01, -5.99);
                data.Add(rate, ParametricFilterType.HighShelf, -12, 10000, -12.01, -11.97);
                data.Add(rate, ParametricFilterType.HighPass, 0, 1000, -3.02, -3.00);
                data.Add(rate, ParametricFilterType.HighPass, 0, 100, -40.04, -39.99);
                data.Add(rate, ParametricFilterType.LowPass, 0, 1000, -3.02, -3.00);
                data.Add(rate, ParametricFilterType.LowPass, 0, 10000, -44, -42);
                data.Add(rate, ParametricFilterType.Notch, 0, 1000, -240, -120);
                data.Add(rate, ParametricFilterType.Notch, 0, 6000, -0.28, -0.19);
                data.Add(rate, ParametricFilterType.BandPass, 0, 1000, -.01, .01);
                data.Add(rate, ParametricFilterType.BandPass, 0, 6000, -13.4, -13.0);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(FilterProbes))]
    public void CurveMatchesMeasuredFilterAtCenterAndAway(int rate, ParametricFilterType type,
        double gainDb, double frequency, double minimumDb, double maximumDb)
    {
        var settings = new ParametricEqualizerSettings(true, [new(type, 1000, gainDb)]);

        double response = settings.GetResponseDb(rate, frequency);
        double measured = MeasureGain(rate, frequency, settings);

        Assert.InRange(response, minimumDb, maximumDb);
        if (type == ParametricFilterType.Notch && frequency == 1000)
            Assert.True(measured < -120);
        else
            Assert.InRange(measured, response - .005, response + .005);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    public void TenHertzWithHighQAndCascadeRetainsAccurateGain(int rate)
    {
        var settings = new ParametricEqualizerSettings(true,
            [new(ParametricFilterType.Peak, 10, 15, 10), new(ParametricFilterType.LowShelf, 80, -6)], -3);

        double response = settings.GetResponseDb(rate, 10);
        // O pico de +15 dB com Q 10 tem constante de tempo de aproximadamente 755 ms.
        double measured = MeasureGain(rate, 10, settings, seconds: 16);

        Assert.InRange(response, 5.99, 6.01);
        Assert.InRange(measured, response - .003, response + .003);
    }

    [Fact]
    public void QChangesBandwidthAndShelfTransition()
    {
        static double Response(ParametricFilterType type, double q)
        {
            var settings = new ParametricEqualizerSettings(true, [new(type, 1000, 12, q)]);
            return settings.GetResponseDb(48000, 650);
        }

        Assert.True(Response(ParametricFilterType.Peak, 1) > Response(ParametricFilterType.Peak, 5) + 4);
        Assert.True(Response(ParametricFilterType.LowShelf, 1) > Response(ParametricFilterType.LowShelf, .2) + 4);
    }

    [Fact]
    public void BypassFlatAndPerFilterDisablePreserveSamples()
    {
        const int rate = 48000;
        var disabled = new ParametricEqualizerSettings(false, [new(ParametricFilterType.HighPass, 1000)], -30);
        var flat = new ParametricEqualizerSettings(true,
            [new(ParametricFilterType.Peak, 10), new(ParametricFilterType.LowShelf, 1000),
             new(ParametricFilterType.Notch, 1000, enabled: false)]);
        foreach (var settings in new[] { ParametricEqualizerSettings.Off, disabled, flat })
        {
            var equalizer = new ParametricEqualizer(rate, 2, settings);
            foreach (float sample in new[] { -.6f, -0f, float.Epsilon, .3f })
                Assert.Equal(BitConverter.SingleToInt32Bits(sample), BitConverter.SingleToInt32Bits(equalizer.Process(sample, 1)));
            Assert.Equal(0, settings.GetResponseDb(rate, 0));
            Assert.Equal(0, settings.GetResponseDb(rate, rate / 2d));
        }

        var preamp = new ParametricEqualizerSettings(true, [], -6);
        Assert.Equal(-6, preamp.GetResponseDb(rate, 1000));
        Assert.InRange(new ParametricEqualizer(rate, 1, preamp).Process(1, 0), .50118f, .50120f);
    }

    [Fact]
    public void FullCascadeIsFiniteAndKeepsChannelsAndPlaybackStateSeparate()
    {
        var settings = new ParametricEqualizerSettings(true,
            Enumerable.Repeat(new ParametricFilterSettings(ParametricFilterType.HighShelf, 20000, 15, 10), 16));
        var stereo = new ParametricEqualizer(44100, 2, settings);
        var mono = new ParametricEqualizer(44100, 1, settings);
        float firstOutput = stereo.Process(1, 0);

        Assert.Equal(firstOutput, mono.Process(1, 0));
        Assert.Equal(mono.Process(0, 0), stereo.Process(float.NaN, 0));
        for (int i = 0; i < 8192; i++)
        {
            float sample = (float)(.9 * Math.Sin(i * 2 * Math.PI * 19800 / 44100));
            float actual = stereo.Process(sample, 0);
            Assert.True(float.IsFinite(actual));
            Assert.Equal(mono.Process(sample, 0), actual);
            Assert.Equal(0, stereo.Process(0, 1));
        }
        Assert.Equal(1, stereo.SanitizedSamples);
        Assert.Equal(firstOutput, new ParametricEqualizer(44100, 2, settings).Process(1, 0));
    }

    [Fact]
    public void PublicSettingsValidateLimitsAndOwnTheirSnapshot()
    {
        var filter = new ParametricFilterSettings(ParametricFilterType.Peak, 10, 15, 10);
        ParametricFilterSettings[] mutable = [filter];
        var settings = new ParametricEqualizerSettings(true, mutable);
        mutable[0] = new(ParametricFilterType.LowPass, 20000);

        Assert.Equal(filter, Assert.Single(settings.Filters));
        Assert.Throws<NotSupportedException>(() => ((IList<ParametricFilterSettings>)settings.Filters)[0] = mutable[0]);
        Assert.Throws<ArgumentException>(() => new ParametricEqualizerSettings(true, Enumerable.Repeat(filter, 17)));
        Assert.Throws<ArgumentException>(() => new ParametricEqualizerSettings(true, [null!]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricEqualizerSettings(true, [], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricFilterSettings((ParametricFilterType)99, 1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricFilterSettings(ParametricFilterType.Peak, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricFilterSettings(ParametricFilterType.Peak, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricFilterSettings(ParametricFilterType.Peak, 20001));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricFilterSettings(ParametricFilterType.Peak, 1000, 15.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ParametricFilterSettings(ParametricFilterType.Peak, 1000, q: 0));
        Assert.Throws<NotSupportedException>(() => new ParametricEqualizer(48000, 6, settings));
        Assert.Throws<NotSupportedException>(() => settings.GetResponseDb(32000, 1000));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.GetResponseDb(48000, 24001));
    }

    private static double MeasureGain(int rate, double frequency, ParametricEqualizerSettings settings, int seconds = 1)
    {
        var equalizer = new ParametricEqualizer(rate, 1, settings);
        double inputEnergy = 0, outputEnergy = 0;
        for (int i = 0; i < seconds * rate; i++)
        {
            float sample = (float)(.05 * Math.Sin(2 * Math.PI * frequency * i / rate));
            double output = equalizer.Process(sample, 0);
            if (i < seconds * rate / 2) continue;
            inputEnergy += sample * (double)sample;
            outputEnergy += output * output;
        }
        return 10 * Math.Log10(outputEnergy / inputEnergy);
    }
}
