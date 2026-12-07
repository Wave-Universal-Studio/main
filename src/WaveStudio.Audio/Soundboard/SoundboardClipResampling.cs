using WaveStudio.Audio.Engine;

namespace WaveStudio.Audio.Soundboard;

// Conversão de taxa do som inteiro de um pad (F8-I2b), para que um WAV de 44,1 kHz toque
// num motor de 48 kHz e vice-versa. Reaproveita o NominalResampler, que só aceita os pares
// medidos em docs/RESAMPLING_QUALITY.md (44,1↔48 e 96→48 kHz) e som mono ou estéreo;
// qualquer outro caso lança NotSupportedException, sem conversão aproximada. O original e o
// arquivo de onde ele veio não mudam: o resultado é sempre um novo SoundboardClip.
//
// O filtro é causal e atrasa a saída em Radius quadros de entrada. Como o som inteiro já
// está na memória, o atraso é descontado: descartam-se os quadros de saída do atraso,
// arredondados para o inteiro mais próximo, e entregam-se ceil(quadros × destino / origem)
// quadros, sem a cauda do filtro. Sobra um desvio de alinhamento de no máximo meio quadro
// de saída (AlignmentErrorFrames: 0,075 quadro em 44,1→48, 0,5 em 48→44,1, zero em 96→48).
// Picos acima de ±1 criados pelo filtro (fenômeno de Gibbs) são limitados pelo SoundboardClip.
public static class SoundboardClipResampling
{
    // Devolve o som na taxa pedida. Mesma taxa devolve a própria instância (o som é imutável).
    public static SoundboardClip ConvertRate(SoundboardClip clip, int targetRate)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (targetRate == clip.SampleRate) return clip;
        if (clip.Channels > 2)
            throw new NotSupportedException("A conversão de taxa do som aceita só mono ou estéreo.");

        int channels = clip.Channels;
        // O construtor rejeita com NotSupportedException os pares de taxa não validados.
        var resampler = new NominalResampler(clip.SampleRate, targetRate, channels);
        int skip = DelayFrames(clip.SampleRate, targetRate);
        int wanted = checked((int)(((long)clip.Frames * targetRate + clip.SampleRate - 1) / clip.SampleRate));
        var result = new float[checked(wanted * channels)];
        var block = new float[NominalResampler.MaximumOutputBlockFrames * channels];
        ReadOnlySpan<float> input = clip.Samples;
        long produced = 0;
        int written = 0;

        for (int offset = 0; offset < clip.Frames;)
        {
            int frames = Math.Min(NominalResampler.MaximumInputBlockFrames, clip.Frames - offset);
            var step = resampler.Process(input.Slice(offset * channels, frames * channels), block);
            written = Keep(block, step.ProducedFrames, channels, skip, result, ref produced, written);
            offset += step.ConsumedFrames;
        }

        // A cauda do filtro (silêncio depois do som) completa os quadros finais.
        resampler.BeginFlush();
        while (written < wanted)
        {
            var step = resampler.Flush(block);
            written = Keep(block, step.ProducedFrames, channels, skip, result, ref produced, written);
            if (step.Completed) break;
        }
        if (written != wanted)
            throw new InvalidOperationException("O conversor terminou antes de completar o som.");
        return SoundboardClip.FromOwned(result, targetRate, channels);
    }

    // Quadros de saída descartados no início: Radius × destino / origem, arredondado
    // para o inteiro mais próximo (meio quadro arredonda para cima).
    internal static int DelayFrames(int sourceRate, int targetRate) =>
        checked((int)((2L * NominalResampler.Radius * targetRate + sourceRate) / (2L * sourceRate)));

    // Desvio que sobra depois do desconto, em quadros de saída: o quadro j do som convertido
    // corresponde ao instante (j + desvio) / destino do original. |desvio| ≤ 0,5.
    internal static double AlignmentErrorFrames(int sourceRate, int targetRate) =>
        DelayFrames(sourceRate, targetRate) - NominalResampler.Radius * (double)targetRate / sourceRate;

    // Copia, do bloco recém-produzido, só os quadros de saída em [skip, skip + quadros pedidos).
    private static int Keep(ReadOnlySpan<float> block, int frames, int channels, int skip,
        float[] result, ref long produced, int written)
    {
        int wanted = result.Length / channels;
        long start = Math.Max(0, skip - produced);
        long end = Math.Min(frames, skip + (long)wanted - produced);
        if (end > start)
        {
            int destination = (int)(produced + start - skip);
            block.Slice((int)start * channels, (int)(end - start) * channels)
                .CopyTo(result.AsSpan(destination * channels));
            written = (int)(produced + end - skip);
        }
        produced += frames;
        return written;
    }
}
