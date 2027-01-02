using System.Buffers.Binary;
using NAudio.Wave;
using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio;

// Um único clipe curto de diagnóstico. Sem acesso a arquivos, configurações ou rede: ToWav só devolve bytes.
internal sealed class BoundedTestAudio : IDisposable
{
    internal const int MaximumSeconds = 10;
    internal const int MaximumBytes = 8 * 1024 * 1024;
    private readonly object sync = new();
    private readonly byte[] samples;
    private int length;
    private bool sealedBuffer;
    public WaveFormat Format { get; }
    public int Length => Volatile.Read(ref length);
    public int Capacity => samples.Length;
    public bool Full => Length == Capacity;
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Length / Format.AverageBytesPerSecond);

    public BoundedTestAudio(WaveFormat format)
    {
        Format = ValidateFormat(format);
        int capacity = Math.Min(MaximumBytes, checked(Format.AverageBytesPerSecond * MaximumSeconds));
        samples = new byte[capacity - capacity % Format.BlockAlign];
    }

    internal static WaveFormat ValidateFormat(WaveFormat format)
    {
        var standard = format.AsStandardWaveFormat();
        if (standard.Channels is < 1 or > 2 || standard.SampleRate is < 8000 or > 96000 ||
            !((standard.Encoding == WaveFormatEncoding.IeeeFloat && standard.BitsPerSample == 32) ||
              (standard.Encoding == WaveFormatEncoding.Pcm && standard.BitsPerSample == 16)) ||
            standard.BlockAlign != standard.Channels * standard.BitsPerSample / 8 ||
            standard.AverageBytesPerSecond != standard.SampleRate * standard.BlockAlign)
            throw new NotSupportedException(StudioStrings.Get("BoundedTestAudio.FormatoDoTesteIndisponivelRequer"));
        return standard;
    }

    public void Append(ReadOnlySpan<byte> data)
    {
        lock (sync)
        {
            if (sealedBuffer) return;
            int count = Math.Min(data.Length, samples.Length - length);
            count -= count % Format.BlockAlign;
            data[..count].CopyTo(samples.AsSpan(length));
            Volatile.Write(ref length, length + count);
        }
    }

    public void Seal() { lock (sync) sealedBuffer = true; }

    public ClipProvider CreatePlayback(float level, Func<bool> isCurrent, GraphicEqualizerSettings? equalizer = null,
        PreviewEffectsSettings? effects = null, MicrophoneVoiceChainSettings? voice = null,
        MicrophoneNoiseProfile? noiseProfile = null)
    {
        if (!float.IsFinite(level) || level is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(level));
        Seal();
        return new ClipProvider(this, level, isCurrent, equalizer, effects, voice, noiseProfile);
    }

    // Imagem WAV (PCM de 16 bits ou ponto flutuante de 32, como foi capturado) da gravação, só em memória.
    internal byte[] ToWav()
    {
        const int HeaderBytes = 44;
        Seal();
        lock (sync)
        {
            var wav = new byte[HeaderBytes + length];
            var header = wav.AsSpan(0, HeaderBytes);
            "RIFF"u8.CopyTo(header);
            BinaryPrimitives.WriteInt32LittleEndian(header[4..], HeaderBytes - 8 + length);
            "WAVEfmt "u8.CopyTo(header[8..]);
            BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
            BinaryPrimitives.WriteInt16LittleEndian(header[20..], (short)(Format.Encoding == WaveFormatEncoding.IeeeFloat ? 3 : 1));
            BinaryPrimitives.WriteInt16LittleEndian(header[22..], (short)Format.Channels);
            BinaryPrimitives.WriteInt32LittleEndian(header[24..], Format.SampleRate);
            BinaryPrimitives.WriteInt32LittleEndian(header[28..], Format.AverageBytesPerSecond);
            BinaryPrimitives.WriteInt16LittleEndian(header[32..], (short)Format.BlockAlign);
            BinaryPrimitives.WriteInt16LittleEndian(header[34..], (short)Format.BitsPerSample);
            "data"u8.CopyTo(header[36..]);
            BinaryPrimitives.WriteInt32LittleEndian(header[40..], length);
            samples.AsSpan(0, length).CopyTo(wav.AsSpan(HeaderBytes));
            return wav;
        }
    }

    // Copia o início do clipe (até MicrophoneNoiseProfile.MaximumSeconds) como perfil de ruído, só em memória.
    // O chamador garante que a gravação foi feita sem fala; devolve null se o trecho não basta.
    internal MicrophoneNoiseProfile? CreateNoiseProfile()
    {
        Seal();
        bool floatingPoint = Format.Encoding == WaveFormatEncoding.IeeeFloat;
        int sampleSize = floatingPoint ? sizeof(float) : sizeof(short);
        float[] interleaved;
        lock (sync)
        {
            int frames = Math.Min(length / Format.BlockAlign, MicrophoneNoiseProfile.MaximumSeconds * Format.SampleRate);
            interleaved = new float[frames * Format.Channels];
            for (int index = 0; index < interleaved.Length; index++)
            {
                var data = samples.AsSpan(index * sampleSize);
                interleaved[index] = floatingPoint ? BinaryPrimitives.ReadSingleLittleEndian(data)
                    : BinaryPrimitives.ReadInt16LittleEndian(data) / 32768f;
            }
        }
        return MicrophoneNoiseProfile.TryCreate(Format.SampleRate, Format.Channels, interleaved);
    }

    public void Dispose()
    {
        lock (sync)
        {
            sealedBuffer = true;
            Array.Clear(samples);
            Volatile.Write(ref length, 0);
        }
    }

    internal sealed class ClipProvider : IWaveProvider
    {
        internal const int VoiceBlockFrames = 1024;
        private readonly BoundedTestAudio clip;
        private readonly float level;
        private readonly Func<bool> isCurrent;
        private readonly GraphicEqualizer? equalizer;
        private readonly PreviewEffects? effects;
        private readonly MicrophoneVoiceChain? voice;
        private readonly float[]? voiceBlock;
        // Atraso dos efeitos (teto com lookahead, EFX-I19). Na primeira leitura, os quadros iniciais do clipe
        // entram na cadeia e o silêncio que sai é descartado neste bloco; no fim, a entrada é completada com
        // silêncio. A reprodução fica alinhada com o clipe, com a mesma duração, e o final é ouvido.
        private readonly byte[] warmUp = [];
        private bool warmedUp;
        private long limited;
        private int position;
        public long LimitedSamples => Volatile.Read(ref limited);
        public long LimiterFrames => (effects?.LimiterFrames ?? 0) + (effects?.LookaheadCeilingFrames ?? 0) +
            (voice?.LimitedFrames ?? 0);
        public long SanitizedSamples => (voice?.SanitizedSamples ?? 0) +
            (equalizer?.SanitizedSamples ?? effects?.SanitizedSamples ?? 0);
        public WaveFormat WaveFormat => clip.Format;
        public ClipProvider(BoundedTestAudio clip, float level, Func<bool> isCurrent, GraphicEqualizerSettings? settings,
            PreviewEffectsSettings? advanced, MicrophoneVoiceChainSettings? voiceChain = null,
            MicrophoneNoiseProfile? noiseProfile = null)
        {
            this.clip = clip; this.level = level; this.isCurrent = isCurrent;
            // A cadeia de voz vem antes do EQ e dos efeitos, como num canal de microfone. Em bypass não entra.
            // Com redução de ruído, o início sai atrasado pela janela espectral e o final dessa janela não é ouvido.
            if (voiceChain?.IsActive == true)
            {
                voice = new(clip.Format.SampleRate, clip.Format.Channels, voiceChain, noiseProfile);
                voiceBlock = new float[VoiceBlockFrames * clip.Format.Channels];
            }
            if (settings?.Enabled == true) equalizer = new(clip.Format.SampleRate, clip.Format.Channels, settings);
            if (advanced?.Enabled == true)
            {
                if (equalizer is not null) throw new ArgumentException(StudioStrings.Get("AdvancedPreview.OneEqualizer"), nameof(advanced));
                effects = new(clip.Format.SampleRate, clip.Format.Channels, advanced);
                warmUp = new byte[effects.LatencyFrames * clip.Format.BlockAlign];
            }
        }
        public int Read(Span<byte> buffer)
        {
            if (!isCurrent()) return 0;
            int size = Math.Min(buffer.Length, Math.Max(0, clip.Length - position));
            size -= size % WaveFormat.BlockAlign;
            var destination = buffer[..size];
            if (!warmedUp && size > 0)
            {
                warmedUp = true;
                if (warmUp.Length > 0)
                {
                    ReadClip(warmUp, 0);
                    ApplyEffects(warmUp, effects!);
                }
            }
            ReadClip(destination, position + warmUp.Length);
            if (effects is not null) ApplyEffects(destination, effects);
            else if (WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat)
            {
                for (int i = 0; i < size; i += 4)
                {
                    float sample = BinaryPrimitives.ReadSingleLittleEndian(destination[i..]);
                    if (equalizer is null) sample = float.IsFinite(sample) ? Math.Clamp(sample, -1f, 1f) * level : 0;
                    else sample = Protect(equalizer.Process(sample, i / 4 % WaveFormat.Channels) * level);
                    BinaryPrimitives.WriteSingleLittleEndian(destination[i..], sample);
                }
            }
            else
            {
                for (int i = 0; i < size; i += 2)
                {
                    short sample = BinaryPrimitives.ReadInt16LittleEndian(destination[i..]);
                    if (equalizer is null) BinaryPrimitives.WriteInt16LittleEndian(destination[i..], (short)(sample * level));
                    else
                    {
                        float value = Protect(equalizer.Process(sample / 32768f, i / 2 % WaveFormat.Channels) * level);
                        BinaryPrimitives.WriteInt16LittleEndian(destination[i..], (short)Math.Clamp((int)MathF.Round(value * 32768), -32768, 32767));
                    }
                }
            }
            position += size;
            // A invalidação durante uma leitura também suprime o pacote já copiado.
            if (!isCurrent()) { destination.Clear(); return 0; }
            return size;
        }

        // Copia o clipe a partir de source, já com a cadeia de voz, e completa com silêncio depois do fim.
        private void ReadClip(Span<byte> destination, int source)
        {
            int available = Math.Clamp(clip.Length - source, 0, destination.Length);
            if (available > 0)
            {
                clip.samples.AsSpan(source, available).CopyTo(destination);
                if (voice is not null) ApplyVoiceChain(destination[..available], voice, voiceBlock!);
            }
            destination[available..].Clear();
        }

        // Converte o pacote em blocos limitados e preparados na criação, sem alocação durante a leitura.
        // O nível digital continua sendo aplicado uma única vez, pelo caminho seguinte.
        private void ApplyVoiceChain(Span<byte> destination, MicrophoneVoiceChain processor, float[] block)
        {
            bool floatingPoint = WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat;
            int sampleSize = floatingPoint ? sizeof(float) : sizeof(short);
            int blockBytes = block.Length * sampleSize;
            for (int start = 0; start < destination.Length; start += blockBytes)
            {
                var bytes = destination.Slice(start, Math.Min(blockBytes, destination.Length - start));
                var samples = block.AsSpan(0, bytes.Length / sampleSize);
                for (int i = 0; i < samples.Length; i++) samples[i] = ReadSample(bytes[(i * sampleSize)..], floatingPoint);
                processor.Process(samples);
                for (int i = 0; i < samples.Length; i++) WriteSample(bytes[(i * sampleSize)..], samples[i], floatingPoint);
            }
        }

        private void ApplyEffects(Span<byte> destination, PreviewEffects processor)
        {
            bool stereo = WaveFormat.Channels == 2;
            bool floatingPoint = WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat;
            int sampleSize = floatingPoint ? sizeof(float) : sizeof(short);
            int frameSize = WaveFormat.BlockAlign;
            for (int offset = 0; offset < destination.Length; offset += frameSize)
            {
                var frame = destination.Slice(offset, frameSize);
                float left = ReadSample(frame, floatingPoint);
                float right = stereo ? ReadSample(frame[sampleSize..], floatingPoint) : 0;
                processor.Process(ref left, ref right, stereo, level);
                WriteSample(frame, left, floatingPoint);
                if (stereo) WriteSample(frame[sampleSize..], right, floatingPoint);
            }
        }

        private static float ReadSample(ReadOnlySpan<byte> data, bool floatingPoint) => floatingPoint
            ? BinaryPrimitives.ReadSingleLittleEndian(data) : BinaryPrimitives.ReadInt16LittleEndian(data) / 32768f;

        private void WriteSample(Span<byte> data, float sample, bool floatingPoint)
        {
            float value = Protect(sample);
            if (floatingPoint) BinaryPrimitives.WriteSingleLittleEndian(data, value);
            else BinaryPrimitives.WriteInt16LittleEndian(data,
                (short)Math.Clamp((int)MathF.Round(value * 32768), short.MinValue, short.MaxValue));
        }

        private float Protect(float value)
        {
            if (!float.IsFinite(value)) { Interlocked.Increment(ref limited); return 0; }
            if (value is < -1 or > 1) { Interlocked.Increment(ref limited); return Math.Clamp(value, -1, 1); }
            return value;
        }
    }
}
