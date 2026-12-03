namespace Rts.Client.Audio;

/// <summary>(I10) The buses of the <see cref="Mixer"/>: each has its own volume and ducking; the master limiter follows.</summary>
public enum MixBus : byte { Sfx, Ui, Music, Ambience, Voice }

/// <summary>(I10) Voice priority of a one-shot: when every voice is busy a new sound steals the oldest voice of the lowest
/// class not above its own, so a crowd of impacts never silences a nuke.</summary>
public enum MixPriority : byte { Motion, Impact, Weapon, Commander, Experimental, Strategic, Ui, Voice }

/// <summary>(I10) Which bus and priority class every <see cref="SoundId"/> has (pure).</summary>
public static class MixClasses
{
    public static MixBus BusOf(SoundId id) => SoundBank.Info(id).Ui ? MixBus.Ui : MixBus.Sfx;

    public static MixPriority PriorityOf(SoundId id) => id switch
    {
        SoundId.NukeLaunch or SoundId.NukeExplosion or SoundId.StrategicAlert or SoundId.Intercept
            or SoundId.TacticalLaunch => MixPriority.Strategic,
        SoundId.ExperimentalAlert or SoundId.SuperHeavyFire or SoundId.ExplosionHuge or SoundId.ShieldDown
            or SoundId.ShieldUp => MixPriority.Experimental,
        SoundId.OverchargeFire or SoundId.OverchargeHit or SoundId.CommanderBlast or SoundId.TeleportCharge
            or SoundId.TeleportOut or SoundId.TeleportIn or SoundId.WarpIn => MixPriority.Commander,
        _ => SoundBank.Info(id).Ui ? MixPriority.Ui : SoundChecks.ClassOf(id) switch
        {
            SoundClass.WeaponFire or SoundClass.WeaponHeavy => MixPriority.Weapon,
            SoundClass.Ui or SoundClass.Alert or SoundClass.Ack => MixPriority.Ui,
            SoundClass.Build or SoundClass.Fx => MixPriority.Motion,
            _ => MixPriority.Impact,
        },
    };

    /// <summary>Low-pass cutoff (Hz) of a sound at "farness" <paramref name="far"/> 0..1: 18 kHz near → 1.5 kHz at range,
    /// geometric in between.</summary>
    public static float Cutoff(float far) => Mixer.NearCutoff * MathF.Pow(Mixer.FarCutoff / Mixer.NearCutoff, Math.Clamp(far, 0f, 1f));

    /// <summary>Reverb send of a sound at farness <paramref name="far"/>: a dry near sound, a wet distant one.</summary>
    public static float Send(float far) => 0.06f + 0.5f * Math.Clamp(far, 0f, 1f);

    /// <summary>Farness of a positional sound: ground distance over its audible radius (0..1), raised by the zoom-out
    /// (0..1): a sound at the camera focus seen from the strategic zoom is half-way muffled.</summary>
    public static float Far(float distOverRadius, float zoomOut)
    {
        float d = Math.Clamp(distOverRadius, 0f, 1f), z = Math.Clamp(zoomOut, 0f, 1f);
        return 1f - (1f - d) * (1f - 0.5f * z);
    }
}
