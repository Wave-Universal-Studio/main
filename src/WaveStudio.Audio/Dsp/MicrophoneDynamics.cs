using NAudio.Effects;
using NAudio.Wave;

namespace WaveStudio.Audio.Dsp;

// Picos lineares de todo o bloco, redução do compressor no fim do bloco e quantidade
// de frames que ultrapassariam o teto de saída sem a ação imediata do limitador.
public readonly record struct MicrophoneDynamicsMeters(
    float InputPeak, float OutputPeak, float CompressorGainReductionDb, long LimitedFrames);

// Uma instância por fluxo. O mesmo owner deve chamar Process e Reset em série.
// Os ajustes são capturados na construção e o processamento atua sobre o PCM fornecido.
public sealed class MicrophoneDynamics
{
    private readonly int sampleRate;
    private readonly int channels;
    private readonly LimiterSettings limiterSettings;
    private readonly float boost;
    private readonly MicrophoneDynamicsGate? gate;
    private readonly CompressorEffect? compressor;
    private readonly MicrophoneDynamicsSaturation? saturation;
    private PeakLimiter? limiter;

    public MicrophoneDynamics(int sampleRate, int channels, MicrophoneDynamicsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PreviewDsp.RequireSampleRate(sampleRate);
        if (channels is not (1 or 2)) throw new NotSupportedException();

        this.sampleRate = sampleRate;
        this.channels = channels;
        limiterSettings = settings.Limiter;
        if (!settings.IsActive) return;

        limiter = new PeakLimiter(sampleRate, limiterSettings);
        boost = (float)PreviewDsp.ToAmplitude(settings.BoostDb);
        if (settings.Gate.IsActive) gate = new MicrophoneDynamicsGate(sampleRate, settings.Gate);
        if (settings.Saturation.IsActive) saturation = new MicrophoneDynamicsSaturation(sampleRate, channels, settings.Saturation);
        if (settings.Compressor.IsActive)
        {
            var control = settings.Compressor;
            compressor = new CompressorEffect
            {
                Detector = DetectorMode.Peak,
                ThresholdDb = (float)control.ThresholdDb,
                Ratio = (float)control.Ratio,
                AttackMs = (float)control.AttackMs,
                ReleaseMs = (float)control.ReleaseMs,
                KneeDb = (float)control.KneeDb,
                MakeUpGainDb = (float)control.MakeupDb,
            };
            compressor.Configure(WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channels));
        }
    }

    public MicrophoneDynamicsMeters Process(Span<float> interleaved)
    {
        if (interleaved.Length % channels != 0)
            throw new ArgumentException("O bloco deve conter frames completos.", nameof(interleaved));
        if (interleaved.IsEmpty) return default;

        float inputPeak = 0;
        for (int offset = 0; offset < interleaved.Length; offset++)
        {
            ref float sample = ref interleaved[offset];
            if (!PreviewDsp.IsValidSample(sample)) sample = 0;
            inputPeak = MathF.Max(inputPeak, MathF.Abs(sample));
        }

        if (limiter is null) return new(inputPeak, inputPeak, 0, 0);

        // O gate mede a entrada limpa. O compressor recebe o sinal já ajustado pelo boost.
        gate?.Process(interleaved, channels);
        if (boost != 1)
        {
            for (int offset = 0; offset < interleaved.Length; offset++) interleaved[offset] *= boost;
        }
        compressor?.Process(interleaved);
        saturation?.Process(interleaved);

        bool stereo = channels == 2;
        long limitedBefore = limiter.LimitedFrames;
        float outputPeak = 0;
        for (int offset = 0; offset < interleaved.Length; offset += channels)
        {
            float left = interleaved[offset];
            float right = stereo ? interleaved[offset + 1] : 0;
            limiter.ProcessFrame(ref left, ref right);
            interleaved[offset] = left;
            if (stereo) interleaved[offset + 1] = right;
            outputPeak = MathF.Max(outputPeak, MathF.Max(MathF.Abs(left), MathF.Abs(right)));
        }
        return new(inputPeak, outputPeak, compressor?.GainReductionDb ?? 0, limiter.LimitedFrames - limitedBefore);
    }

    // Reinicia numa descontinuidade, fora do processamento de um bloco.
    public void Reset()
    {
        gate?.Reset();
        compressor?.Reset();
        saturation?.Reset();
        if (limiter is not null) limiter = new PeakLimiter(sampleRate, limiterSettings);
    }
}
