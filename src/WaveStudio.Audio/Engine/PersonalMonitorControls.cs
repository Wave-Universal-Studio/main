using WaveStudio.Audio.Dsp;

namespace WaveStudio.Audio.Engine;

internal sealed record PersonalPlaybackEffects(GraphicEqualizerSettings? Graphic, PreviewEffectsSettings? Advanced, bool Bypass)
{
    internal static PersonalPlaybackEffects Off { get; } = new(null, null, true);
}

// Cada tentativa possui seu próprio DSP. O controle publica snapshots e o owner mantém o estado de áudio.
internal sealed class PersonalMonitorControls
{
    internal static readonly TimeSpan EvidenceWindow = TimeSpan.FromSeconds(2);
    private readonly object settingsLock = new();
    private readonly TimeProvider time;
    private PersonalPlaybackEffects current;
    private LivePlaybackEffects? effects;
    private const long Unverified = long.MinValue;
    private const long Revoked = long.MinValue + 1;
    private long lastVerified = Unverified;
    private int playing;

    internal PersonalMonitorControls(PersonalPlaybackEffects initial, TimeProvider? timeProvider = null)
    {
        current = initial;
        time = timeProvider ?? TimeProvider.System;
    }

    internal bool IsAuthorized
    {
        get
        {
            while (true)
            {
                long known = Volatile.Read(ref lastVerified);
                if (known is Unverified or Revoked) return false;
                if (IsFresh(known)) return true;
                if (Interlocked.CompareExchange(ref lastVerified, Revoked, known) == known) return false;
            }
        }
    }
    internal LivePlaybackEffects? Effects => Volatile.Read(ref effects);
    internal bool IsPlaying => Volatile.Read(ref playing) != 0 && IsAuthorized;
    internal void MarkPlaying() => Volatile.Write(ref playing, 1);
    internal long BeginObservation() => time.GetTimestamp();

    internal bool Confirm(long observationStart)
    {
        // A latência de uma consulta faz parte da idade da evidência. Uma geração expirada não é rearmada.
        long known = Volatile.Read(ref lastVerified);
        if (known == Revoked) return false;
        if (!IsFresh(observationStart) || known != Unverified && (observationStart < known || !IsFresh(known)))
        {
            Revoke();
            return false;
        }
        return Interlocked.CompareExchange(ref lastVerified, observationStart, known) == known;
    }

    private bool IsFresh(long stamp)
    {
        var age = time.GetElapsedTime(stamp);
        return age >= TimeSpan.Zero && age < EvidenceWindow;
    }

    internal void Revoke() => Interlocked.Exchange(ref lastVerified, Revoked);

    internal void Bind(WasapiPcm output)
    {
        lock (settingsLock)
        {
            if (effects is not null) throw new InvalidOperationException("A configuração Personal pertence a uma tentativa.");
            var processor = new LivePlaybackEffects(output.SampleRate, output.Channels);
            processor.Publish(current.Graphic, current.Advanced, current.Bypass);
            Volatile.Write(ref effects, processor);
        }
    }

    internal void SetEffects(PersonalPlaybackEffects settings)
    {
        lock (settingsLock)
        {
            if (settings == current) return;
            effects?.Publish(settings.Graphic, settings.Advanced, settings.Bypass);
            current = settings;
        }
    }
}
