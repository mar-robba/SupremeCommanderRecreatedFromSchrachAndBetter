namespace Rts.Client.Audio;

/// <summary>Mixing class of a sound: sets its loudness and duration window (<see cref="SoundChecks"/>).</summary>
public enum SoundClass { WeaponFire, WeaponHeavy, Impact, ExplosionSmall, ExplosionLarge, ExplosionHuge, Build, Ui, Alert, Fx, Ack }

/// <summary>Allowed window of one class: loudness as played (max momentary LUFS-like of buffer × <see cref="SoundInfo.Gain"/>)
/// and duration in seconds.</summary>
public readonly record struct SoundWindow(float MinLufs, float MaxLufs, float MinSeconds, float MaxSeconds);

/// <summary>
/// The objective rules every synthesized buffer must pass (pure; used by <c>SoundBankTests</c> and printed by
/// <c>--audio-dump</c>): peak ≤ -1 dBFS, finite, |DC| &lt; 0.01, tail (last 50 ms) ≤ -40 dB re peak, loudness and duration
/// inside the class window. The windows are the mix design: UI &lt; impacts &lt; weapons &lt; explosions by size.
/// </summary>
public static class SoundChecks
{
    public const float MaxPeakDb = -1f, MaxDc = 0.01f, MaxTailDb = -40f;

    public static SoundClass ClassOf(SoundId id) => id switch
    {
        SoundId.GunLight or SoundId.Cannon or SoundId.MissileLaunch or SoundId.FlakFire or SoundId.Laser
            or SoundId.BombWhistle or SoundId.OverchargeFire => SoundClass.WeaponFire,
        SoundId.CannonHeavy or SoundId.Artillery or SoundId.SuperHeavyFire or SoundId.TacticalLaunch
            or SoundId.NukeLaunch or SoundId.UefArtillery or SoundId.ProtonArtillery or SoundId.GaussHeavy or SoundId.HeavyLaser
            => SoundClass.WeaponHeavy,
        SoundId.GaussCannon or SoundId.Railgun or SoundId.UefMissile or SoundId.UefFlak or SoundId.UefTorpedo or SoundId.PulseLaser
            or SoundId.ElectronBolter or SoundId.EmpCannon or SoundId.ProtonCannon or SoundId.Nanodart or SoundId.ElectronFlak
            or SoundId.CybranTorpedo => SoundClass.WeaponFire,
        SoundId.ImpactMetal or SoundId.ImpactWater => SoundClass.Impact,
        SoundId.SplashLarge => SoundClass.ExplosionSmall,
        >= SoundId.AckIndustrialLand and <= SoundId.AckElectronicExperimental => SoundClass.Ack,
        SoundId.UiChat or SoundId.UiPlayerJoined or SoundId.UiPlayerLeft => SoundClass.Ui,
        SoundId.Impact or SoundId.ImpactLaser or SoundId.ShieldHit or SoundId.FlakBurst => SoundClass.Impact,
        SoundId.ExplosionSmall or SoundId.Intercept => SoundClass.ExplosionSmall,
        SoundId.ExplosionLarge or SoundId.OverchargeHit or SoundId.UnitDeath or SoundId.AirDeath or SoundId.BuildingCollapse or SoundId.AircraftCrash
            or SoundId.StructureCrumble or SoundId.ShipSink => SoundClass.ExplosionLarge,
        SoundId.ExplosionHuge or SoundId.NukeExplosion or SoundId.CommanderBlast => SoundClass.ExplosionHuge,
        SoundId.BuildStart or SoundId.BuildComplete or SoundId.ReclaimDone => SoundClass.Build,
        SoundId.UiClick or SoundId.UiConfirm or SoundId.UiError or SoundId.UnitReady => SoundClass.Ui,
        SoundId.WarnMass or SoundId.WarnEnergy or SoundId.UnderAttack or SoundId.CommanderAlert or SoundId.StrategicAlert
            or SoundId.ExperimentalAlert or SoundId.AlertPing or SoundId.AlertNotice or SoundId.AlertStructureLost => SoundClass.Alert,
        _ => SoundClass.Fx,
    };

    public static SoundWindow Window(SoundClass c) => c switch
    {
        SoundClass.WeaponFire => new(-28f, -12f, 0.05f, 1.6f),
        SoundClass.WeaponHeavy => new(-22f, -8f, 0.3f, 6f),
        SoundClass.Impact => new(-32f, -16f, 0.04f, 0.8f),
        SoundClass.ExplosionSmall => new(-26f, -12f, 0.2f, 2f),
        SoundClass.ExplosionLarge => new(-20f, -8f, 0.5f, 4.5f),
        SoundClass.ExplosionHuge => new(-16f, -4f, 1f, 12f),
        SoundClass.Build => new(-28f, -14f, 0.2f, 1.6f),
        SoundClass.Ui => new(-30f, -16f, 0.03f, 1f),
        SoundClass.Alert => new(-20f, -8f, 0.3f, 3f),
        SoundClass.Ack => new(-30f, -18f, 0.04f, 0.4f),
        _ => new(-24f, -6f, 0.05f, 8f),
    };

    /// <summary>Every rule the buffer breaks ("" = all pass), for a sound played at <paramref name="gain"/>.</summary>
    public static string Failures(AudioStats s, SoundClass c, float gain)
    {
        var w = Window(c);
        var f = new List<string>();
        if (!s.Finite) f.Add("NaN/Inf");
        if (s.PeakDb > MaxPeakDb) f.Add($"peak {s.PeakDb:F2} dB > {MaxPeakDb}");
        if (MathF.Abs(s.Dc) >= MaxDc) f.Add($"DC {s.Dc:F4}");
        if (s.TailDb > MaxTailDb) f.Add($"tail {s.TailDb:F1} dB > {MaxTailDb}");
        float played = s.MaxMomentary + AudioMetrics.Db(gain);
        if (played < w.MinLufs || played > w.MaxLufs) f.Add($"loudness {played:F1} outside [{w.MinLufs}, {w.MaxLufs}]");
        if (s.Duration < w.MinSeconds || s.Duration > w.MaxSeconds) f.Add($"duration {s.Duration:F2} s outside [{w.MinSeconds}, {w.MaxSeconds}]");
        return string.Join("; ", f);
    }
}
