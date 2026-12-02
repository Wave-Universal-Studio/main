using System.Runtime.CompilerServices;

namespace WaveStudio.Audio.Dsp;

internal static class PreviewDsp
{
    public static bool SupportsRate(int sampleRate) => sampleRate is 44100 or 48000;

    public static void RequireSampleRate(int sampleRate)
    {
        if (!SupportsRate(sampleRate)) throw new NotSupportedException();
    }

    public static void ValidateRange(double value, double minimum, double maximum,
        [CallerArgumentExpression(nameof(value))] string? parameter = null)
    {
        if (!double.IsFinite(value) || value < minimum || value > maximum)
            throw new ArgumentOutOfRangeException(parameter);
    }

    public static double ToAmplitude(double decibels) => Math.Pow(10, decibels / 20);

    public static bool IsValidSample(float sample) => float.IsFinite(sample) && MathF.Abs(sample) <= 1e12f;
}
