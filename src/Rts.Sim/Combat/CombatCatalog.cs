using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>How a weapon delivers damage (derived from the weapon blueprint).</summary>
public enum WeaponKind : byte
{
    /// <summary>Straight-flying projectile (MuzzleVelocity &gt; 0, not ballistic).</summary>
    Direct,
    /// <summary>Straight projectile that steers toward its target (ProjectileVisual "missile").</summary>
    Homing,
    /// <summary>Artillery shell on a gravity arc (Ballistic, MuzzleVelocity &gt; 0).</summary>
    Ballistic,
    /// <summary>Bomb released with the shooter's velocity (Ballistic, MuzzleVelocity 0): bombers.</summary>
    Bomb,
    /// <summary>Instant hit (MuzzleVelocity 0, not ballistic): beams/lasers.</summary>
    Beam,
    /// <summary>Silo missile / missile-defense interceptor: never fires automatically (Rts.Sim/Strategic drives it).</summary>
    Manual,
    /// <summary>Torpedo (ProjectileVisual "torpedo"): runs under the water surface toward a Water/Sub target, dies
    /// on shore; dropped torpedoes fall into the water first (Naval/Torpedoes.cs).</summary>
    Torpedo,
    /// <summary>Torpedo defense (ProjectileVisual "antitorpedo", no target layers): never targets units; intercepts
    /// enemy torpedoes within Range at RateOfFire (Naval/Torpedoes.cs).</summary>
    AntiTorpedo,
}

/// <summary>Precomputed per-weapon combat data (immutable, thread-safe).</summary>
public readonly struct WeaponInfo
{
    public readonly WeaponKind Kind;
    /// <summary>Ballistic weapons of indirect-fire units lob shells on the high arc.</summary>
    public readonly bool HighArc;
    /// <summary>Area weapon fired straight (flak): bursts near air targets / at the end of its timed fuse.</summary>
    public readonly bool ProximityFuse;
    /// <summary>Horizontal acquisition range. Equals Range, except bombs (Range + release distance).</summary>
    public readonly float AcquireRange;
    /// <summary>Seconds between shots (1 / RateOfFire).</summary>
    public readonly float Period;
    /// <summary>Turret yaw rate in radians per second.</summary>
    public readonly float TurnRate;
    /// <summary>Max yaw error (radians) to fire.</summary>
    public readonly float Tolerance;

    public WeaponInfo(WeaponKind kind, bool highArc, bool proximityFuse, float acquireRange, float period, float turnRate, float tolerance)
    {
        Kind = kind; HighArc = highArc; ProximityFuse = proximityFuse; AcquireRange = acquireRange;
        Period = period; TurnRate = turnRate; Tolerance = tolerance;
    }

    /// <summary>(M4) Compiled TargetPriorities (Combat/TargetPriorities): per entry the categories a target must have /
    /// must not have. null = no list (every target rank 0).</summary>
    public ulong[]? PrioRequire { get; init; }
    public ulong[]? PrioExclude { get; init; }
    /// <summary>(M5) <see cref="WeaponBlueprint.AvoidOverkill"/> (Combat/Overkill).</summary>
    public bool AvoidOverkill { get; init; }
    /// <summary>(M4) Turret arc narrower than all round (Combat/WeaponArcs); ArcMin / ArcMax in radians relative to the hull.</summary>
    public bool HasArc { get; init; }
    public float ArcMin { get; init; }
    public float ArcMax { get; init; }
    /// <summary>(M4) No turret: the hull turns toward the target (WeaponBlueprint.HullAimed).</summary>
    public bool HullAimed { get; init; }
    /// <summary>(G6) The elevation is limited or takes time (WeaponBlueprint.PitchMin / PitchMax / TurretPitchRate); radians, rate 0 = at once.</summary>
    public bool HasPitch { get; init; }
    public float PitchMin { get; init; }
    public float PitchMax { get; init; }
    public float PitchRate { get; init; }
    /// <summary>(M4) Missile steering per tick (cos / sin of TurnRate × Dt; ProjectileSystem.Step).</summary>
    public float HomingCos { get; init; }
    public float HomingSin { get; init; }
    /// <summary>(M4) WeaponBlueprint.FuelTime &gt; 0: the missile runs out of fuel (ProjectileSystem.FuelFallTime).</summary>
    public bool FuelLimited { get; init; }
    /// <summary>(U1) Shots per trigger pull (WeaponBlueprint.Salvo.Count, or the pulses of a Beam); 1 = one shot.</summary>
    public int SalvoCount { get; init; }
    /// <summary>(U1) Seconds between the shots of a salvo (Salvo.Delay or Beam.TickInterval).</summary>
    public float SalvoDelay { get; init; }
    /// <summary>(U1) Seconds from a salvo's first shot to the next salvo: Period + RackReload.</summary>
    public float Reload { get; init; }
    /// <summary>(U1) WeaponBlueprint.RequiresDeploy on a unit with a Deploy block: fires only while deployed.</summary>
    public bool RequiresDeploy { get; init; }
}

/// <summary>Precomputed per-blueprint combat data (immutable, thread-safe).</summary>
public sealed class UnitCombatInfo
{
    public WeaponInfo[] Weapons = [];
    /// <summary>Union of the layers this unit's weapons can hit ("can it shoot back at me?").</summary>
    public LayerMask ThreatMask;
    public bool Armed;
    public bool IsStructure;
    /// <summary>(M4) The blueprint's categories (UnitCategory bits), matched by other weapons' TargetPriorities.</summary>
    public ulong Categories;
    /// <summary>Wall section (Combat/Walls): box hits, never auto-targeted.</summary>
    public bool IsWall;
    /// <summary>Indirect-fire units (artillery) prefer armed structures over mobile units.</summary>
    public bool PrefersStructures;
    /// <summary>(M5) Some weapon avoids overkill (Combat/Overkill.Reserve skips the other units).</summary>
    public bool AnyAvoidOverkill;
    /// <summary>Radius added to weapon ranges when this unit is the target.</summary>
    public float TargetRadius;
    /// <summary>Radius of a sphere round the unit (the flak fuse's "inside the blast" test).</summary>
    public float HitRadius;
    /// <summary>Height above the unit's Elevation of its aim point (the centre of its main hitbox).</summary>
    public float HitHeight;
    /// <summary>(owner session 2026-12-16) Collision boxes in model space (Combat/Hitbox): what projectiles,
    /// torpedoes and beams hit.</summary>
    public HitBox[] Boxes = [];
    /// <summary>Largest ground-plane distance from the unit's position to a corner of its boxes.</summary>
    public float BoxReach;
    /// <summary>Height above the unit's Elevation where its projectiles spawn.</summary>
    public float MuzzleHeight;
}

/// <summary>Combat data derived once from the BlueprintDb (indexed by blueprint index).</summary>
public sealed class CombatCatalog
{
    public readonly UnitCombatInfo[] Units;
    /// <summary>Largest TargetRadius/HitRadius of any blueprint (query margins).</summary>
    public readonly float MaxRadius;
    /// <summary>(owner session 2026-12-16) Largest <see cref="UnitCombatInfo.BoxReach"/> of any blueprint (the query
    /// margin of box hits).</summary>
    public readonly float MaxBoxReach;
    /// <summary>(M5) Some blueprint has an AvoidOverkill weapon (else Combat/Overkill does nothing).</summary>
    public readonly bool AnyAvoidOverkill;

    public CombatCatalog(BlueprintDb db)
    {
        Units = new UnitCombatInfo[db.Count];
        float maxR = 0.5f, maxReach = 0.5f;
        bool anyAvoid = false;
        for (int b = 0; b < db.Count; b++)
        {
            var bp = db[b];
            int nw = Math.Min(bp.Weapons.Length, UnitStore.MaxWeapons);
            var info = new UnitCombatInfo
            {
                Weapons = new WeaponInfo[nw],
                Armed = nw > 0,
                IsStructure = bp.IsStructure,
                Categories = (ulong)bp.CategoryFlags,
                IsWall = Walls.IsWall(bp),
                PrefersStructures = bp.HasAny(UnitCategory.IndirectFire | UnitCategory.Artillery),
                TargetRadius = bp.Radius,
                HitRadius = bp.Radius + 0.15f,
                MuzzleHeight = bp.Visual.Size.Y * 0.6f,
                Boxes = Hitbox.Compile(bp), // (owner session 2026-12-16)
            };
            info.HitHeight = info.Boxes[Hitbox.MainBox(info.Boxes)].Centre.Y;
            info.BoxReach = Hitbox.Reach(info.Boxes);
            for (int k = 0; k < nw; k++)
            {
                var wb = bp.Weapons[k];
                var kind = Naval.Torpedoes.KindOf(wb) is WeaponKind nk ? nk
                    : wb.MuzzleVelocity <= 0
                    ? (wb.Ballistic ? WeaponKind.Bomb : WeaponKind.Beam)
                    : wb.Ballistic ? WeaponKind.Ballistic
                    : string.Equals(wb.ProjectileVisual, "missile", StringComparison.OrdinalIgnoreCase) ? WeaponKind.Homing
                    : WeaponKind.Direct;
                if (Strategic.StrategicSystem.IsManualWeapon(bp, k)) kind = WeaponKind.Manual;
                float acquire = wb.Range;
                if (kind == WeaponKind.Bomb)
                {
                    // A bomb falls for sqrt(2h/g) seconds and keeps the plane's velocity: the plane must be
                    // able to "see" targets that far ahead to release on time.
                    float alt = MathF.Max(1f, bp.Movement.Altitude);
                    acquire += bp.Movement.MaxSpeed * MathF.Sqrt(2f * alt / Ballistics.Gravity);
                }
                var prio = TargetPriorities.Compile(bp.Id, wb.TargetPriorities); // (M4)
                float homing = wb.TurnRate > 0 ? wb.TurnRate * DMath.Deg2Rad : Systems.ProjectileSystem.HomingTurnRate; // (M4) rad/s
                if (kind != WeaponKind.Manual || wb.Damage > 0) info.ThreatMask |= wb.TargetMask; // interceptors threaten no unit
                info.Weapons[k] = new WeaponInfo(
                    kind,
                    highArc: info.PrefersStructures,
                    proximityFuse: wb.DamageRadius > 0 && kind is WeaponKind.Direct or WeaponKind.Homing,
                    acquireRange: acquire,
                    period: wb.RateOfFire > 0 ? 1f / wb.RateOfFire : 1e6f,
                    turnRate: MathF.Max(1f, wb.TurretTurnRate) * DMath.Deg2Rad,
                    tolerance: MathF.Max(0.1f, wb.FiringTolerance) * DMath.Deg2Rad)
                {
                    SalvoCount = wb.Beam is { } bm ? Math.Max(1, (int)MathF.Round(bm.Duration / bm.TickInterval)) : Math.Max(1, wb.Salvo?.Count ?? 1), // (U1)
                    SalvoDelay = wb.Beam?.TickInterval ?? wb.Salvo?.Delay ?? 0f,
                    Reload = (wb.RateOfFire > 0 ? 1f / wb.RateOfFire : 1e6f) + wb.RackReload,
                    RequiresDeploy = wb.RequiresDeploy && bp.Deploy != null,
                    PrioRequire = prio?.Require,
                    PrioExclude = prio?.Exclude,
                    HasArc = wb.YawMax - wb.YawMin < 360f,
                    ArcMin = Math.Max(-180f, wb.YawMin) * DMath.Deg2Rad,
                    ArcMax = Math.Min(180f, wb.YawMax) * DMath.Deg2Rad,
                    HullAimed = wb.HullAimed,
                    HasPitch = wb.PitchMin > -90f || wb.PitchMax < 90f || wb.TurretPitchRate > 0, // (G6)
                    PitchMin = Math.Max(-90f, wb.PitchMin) * DMath.Deg2Rad,
                    PitchMax = Math.Min(90f, wb.PitchMax) * DMath.Deg2Rad,
                    PitchRate = wb.TurretPitchRate * DMath.Deg2Rad,
                    HomingCos = DMath.Cos(homing * SimWorld.Dt),
                    HomingSin = DMath.Sin(homing * SimWorld.Dt),
                    FuelLimited = wb.FuelTime > 0 && kind == WeaponKind.Homing,
                    AvoidOverkill = wb.AvoidOverkill && kind != WeaponKind.Manual, // (M5)
                };
                if (info.Weapons[k].AvoidOverkill) { info.AnyAvoidOverkill = true; anyAvoid = true; }
            }
            maxR = MathF.Max(maxR, info.HitRadius);
            maxReach = MathF.Max(maxReach, info.BoxReach);
            Units[b] = info;
        }
        MaxRadius = maxR;
        MaxBoxReach = maxReach;
        AnyAvoidOverkill = anyAvoid;
    }
}
