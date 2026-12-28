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
