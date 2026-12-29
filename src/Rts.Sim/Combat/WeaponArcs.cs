using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>
/// (M4) Turret arcs and hull-aimed weapons (FA TurretYaw ± TurretYawRange, Turreted = false / SlavedToBody):
/// <see cref="WeaponBlueprint.YawMin"/> / <see cref="WeaponBlueprint.YawMax"/> relative to the hull heading
/// (<see cref="WeaponInfo.HasArc"/> when narrower than all round).
/// - TargetingSystem acquires / keeps automatic targets only inside the arc (<see cref="InArc"/>), except for
///   <see cref="WeaponBlueprint.HullAimed"/> weapons, whose unit turns instead.
/// - WeaponSystem slews the turret inside the arc (<see cref="Slew"/>, never through the dead zone): a target outside
///   the arc is never within the firing tolerance.
/// - <see cref="SteerHull"/> (MovementSystem.StepSurface, a unit without a move goal = idle, attack-move engaged,
///   Attack order in range) is the facing request: the hull turns so the arc centre points at the target of the first
///   hull-aimed weapon that has one. It reads only the unit's own weapon slots and the target's committed position.
/// - (G6) A weapon that <b>rides</b> another's mount (<see cref="WeaponBlueprint.RidesWeapon"/>) has no yaw of its own: WeaponSystem
///   treats it after the others, gives it the mount's heading and lets the usual tolerance test against its own aim decide. While
///   the mount's weapon has no target, the first rider with one turns the mount (at the mount's rate, in its arc). The hull
///   follows the mount's target before the rider's.
/// </summary>
public static class WeaponArcs
{
    /// <summary>Is the ground direction <paramref name="from"/> → <paramref name="to"/> inside the weapon's arc
    /// around hull heading <paramref name="hull"/> (± the firing tolerance)?</summary>
    public static bool InArc(in WeaponInfo wi, float hull, Vector2 from, Vector2 to)
    {
        var d = to - from;
        if (DMath.LengthSquared(d) < 1e-6f) return true;
        float rel = DMath.AngleDiff(hull, DMath.HeadingOf(d));
        return rel >= wi.ArcMin - wi.Tolerance && rel <= wi.ArcMax + wi.Tolerance;
    }

    /// <summary>Turret yaw step toward <paramref name="desired"/> kept inside the arc (relative angles, no wrap through
    /// the dead zone).</summary>
    public static float Slew(in WeaponInfo wi, float turret, float desired, float hull, float maxStep)
    {
        float rel = Math.Clamp(DMath.AngleDiff(hull, turret), wi.ArcMin, wi.ArcMax);
        float want = Math.Clamp(DMath.AngleDiff(hull, desired), wi.ArcMin, wi.ArcMax);
        float d = want - rel;
        rel = MathF.Abs(d) <= maxStep ? want : rel + MathF.Sign(d) * maxStep;
        return DMath.WrapAngle(hull + rel);
    }

    /// <summary>(G6) The weapon whose mount carries weapon <paramref name="k"/>, -1 = none (or a number that is not one: itself, a
    /// weapon that rides too).</summary>
    public static int Mount(UnitBlueprint bp, int k)
    {
        int m = bp.Weapons[k].RidesWeapon;
        return m >= 0 && m != k && m < Math.Min(bp.Weapons.Length, UnitStore.MaxWeapons) && bp.Weapons[m].RidesWeapon < 0 ? m : -1;
    }

    /// <summary>(G6) Weapon slot of unit <paramref name="i"/> has a target of its own.</summary>
    public static bool Aiming(UnitStore u, int i, int k)
    {
        ref readonly var ws = ref u.Weapons[i * UnitStore.MaxWeapons + k];
        return u.IsActive(ws.Target) || ws.HasGroundTarget;
    }

    /// <summary>(G6) The rider that turns mount <paramref name="m"/> while the mount's own weapon has no target: the first one with a
    /// target; -1 = none, or the mount has a target.</summary>
    public static int Borrower(UnitStore u, int i, UnitBlueprint bp, int m)
    {
        if (Aiming(u, i, m)) return -1;
        for (int k = 0; k < Math.Min(bp.Weapons.Length, UnitStore.MaxWeapons); k++)
            if (Mount(bp, k) == m && Aiming(u, i, k)) return k;
        return -1;
    }

    /// <summary>(G6) The weapon's elevation is limited or takes time (WeaponBlueprint.PitchMin / PitchMax / TurretPitchRate). Read
    /// from the blueprint, not from <see cref="WeaponInfo"/>: the catalog is saved and hashed, a new field of it would move the
    /// reference values of games without any such weapon.</summary>
    public static bool HasPitch(WeaponBlueprint w) => w.PitchMin > -90f || w.PitchMax < 90f || w.TurretPitchRate > 0;

    /// <summary>(G6) Elevation step toward <paramref name="desired"/> (radians) kept inside the weapon's arc (<see cref="HasPitch"/>);
    /// a rate of 0 = at once.</summary>
    public static float Elevate(WeaponBlueprint w, float pitch, float desired, float dt)
    {
        float want = Math.Clamp(desired, Math.Max(-90f, w.PitchMin) * DMath.Deg2Rad, Math.Min(90f, w.PitchMax) * DMath.Deg2Rad);
        float d = want - pitch, step = w.TurretPitchRate * DMath.Deg2Rad * dt;
        return w.TurretPitchRate <= 0 || MathF.Abs(d) <= step ? want : pitch + MathF.Sign(d) * step;
    }

    /// <summary>Facing request of a unit with a hull-aimed weapon and no move goal (MovementSystem, parallel: own slot
    /// only). Leaves <paramref name="desiredHeading"/> alone when no hull-aimed weapon has a target.</summary>
    public static void SteerHull(SimWorld w, int i, UnitBlueprint bp, float heading, ref float desiredHeading)
    {
        var wbs = bp.Weapons;
        int n = Math.Min(wbs.Length, UnitStore.MaxWeapons);
        for (int k = 0; k < n; k++)
        {
            var wb = wbs[k];
            if (!wb.HullAimed) continue;
            var u = w.Units;
            int mount = Mount(bp, k);
            if (mount >= 0 && Aiming(u, i, mount)) continue; // (G6) the mount has its own target: the hull follows that one
            ref readonly var ws = ref u.Weapons[i * UnitStore.MaxWeapons + k];
            Vector2 at;
            if (u.IsActive(ws.Target)) at = u.Pos[ws.Target.Index];
            else if (ws.HasGroundTarget) at = ws.GroundTarget;
            else continue;
            var to = at - u.Pos[i];
            if (DMath.LengthSquared(to) < 1e-6f) return;
            // aim the arc centre (relative to the hull) at the target
            float want = DMath.WrapAngle(DMath.HeadingOf(to) - (wb.YawMin + wb.YawMax) * 0.5f * DMath.Deg2Rad);
            if (MathF.Abs(DMath.AngleDiff(heading, want)) > 0.05f) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.HullTurnToTarget);
            desiredHeading = want;
            return;
        }
    }
}
