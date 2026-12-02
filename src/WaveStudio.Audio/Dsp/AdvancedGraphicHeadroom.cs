namespace WaveStudio.Audio.Dsp;

// Limite espectral conservador da cascata de boosts do EQ gráfico avançado.
internal static class AdvancedGraphicHeadroom
{
    // Q nominal de um terço de oitava, compartilhado com os filtros de reprodução.
    internal static readonly float Q = (float)(1 / (Math.Pow(2, 1d / 6) - Math.Pow(2, -1d / 6)));
    private const int Subdivisions = 4;
    private const double RoundingMarginDb = .05;
    private static readonly double[,] Weights44100 = PrecomputeWeights(44100);
    private static readonly double[,] Weights48000 = PrecomputeWeights(48000);

    internal static double Calculate(IReadOnlyList<double> gains)
    {
        double totalBoostDb = 0;
        int boosts = 0;
        foreach (double gain in gains)
        {
            if (gain <= 0) continue;
            totalBoostDb += gain;
            boosts++;
        }

        if (boosts <= 1) return totalBoostDb;
        double limit = Math.Max(PowerGainBound(gains, Weights44100), PowerGainBound(gains, Weights48000));
        return Math.Min(totalBoostDb, 10 * Math.Log10(limit) + RoundingMarginDb);
    }

    private static double PowerGainBound(IReadOnlyList<double> gains, double[,] weights)
    {
        Span<double> intervalPower = stackalloc double[weights.GetLength(1)];
        intervalPower.Fill(1);
        for (int band = 0; band < gains.Count; band++)
        {
            if (gains[band] <= 0) continue;
            double amplitude = Math.Pow(10, (float)gains[band] / 40);
            double amplitudeSquared = amplitude * amplitude;
            for (int interval = 0; interval < intervalPower.Length; interval++)
            {
                double weight = weights[band, interval];
                double complement = 1 - weight;
                intervalPower[interval] *= (weight + complement * amplitudeSquared) /
                    (weight + complement / amplitudeSquared);
            }
        }

        double bound = 1;
        foreach (double power in intervalPower) bound = Math.Max(bound, power);
        return bound;
    }

    private static double[,] PrecomputeWeights(int sampleRate)
    {
        var centers = GraphicEqualizerSettings.AdvancedFrequencies;
        double[] edges = [0, .. centers, sampleRate / 2d];
        var weights = new double[centers.Count, (edges.Length - 1) * Subdivisions];
        for (int band = 0; band < centers.Count; band++)
        {
            double omega0 = Math.Tau * centers[band] / sampleRate;
            double alpha = Math.Sin(omega0) / (2 * Q);
            double cosCenter = Math.Cos(omega0);
            double previous = 1;
            int interval = 0;
            // Os centros são divisões obrigatórias. Cada boost decresce ao se afastar
            // do seu centro, então o maior ganho nos extremos limita toda a subdivisão.
            for (int edge = 1; edge < edges.Length; edge++)
            {
                double width = edges[edge] - edges[edge - 1];
                for (int step = 1; step <= Subdivisions; step++)
                {
                    double frequency = edges[edge - 1] + width * step / Subdivisions;
                    double omega = Math.Tau * frequency / sampleRate;
                    double distance = Math.Cos(omega) - cosCenter;
                    double bandwidth = alpha * Math.Sin(omega);
                    // Resposta em potência do biquad peak, a partir dos coeficientes da NAudio.
                    // O ganho máximo do intervalo está no extremo mais perto da resposta de pico.
                    double weight = distance * distance / (distance * distance + bandwidth * bandwidth);
                    weights[band, interval++] = Math.Min(previous, weight);
                    previous = weight;
                }
            }
        }
        return weights;
    }
}
