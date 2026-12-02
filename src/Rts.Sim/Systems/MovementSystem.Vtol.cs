using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Transport;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// VTOL flight for air transports (<see cref="UnitBlueprint.IsVtol"/>): fly straight at the goal with a braking
/// profile (helicopter-like, no orbit), hover in place without a goal, and descend to the carrier's HoverHeight
/// while <see cref="CargoState.AirMode"/> is <see cref="AirModes.Land"/> (set by TransportSystem to load/unload).
/// (E8) Gunships (<see cref="AirRole.Gunship"/>) hover with the same braking profile (<see cref="StepGunship"/>).
/// Runs inside the parallel movement phase: writes only this unit's state.
/// </summary>
public static partial class MovementSystem
{
    private static void StepVtol(SimWorld w, int i, UnitBlueprint bp, float dt)
    {
        var u = w.Units;
        ref var mv = ref u.Move[i];
        var mb = bp.Movement;
        var pos = u.Pos[i];
        float heading = u.Heading[i];
        mv.Arrived = false;
        float maxSpeed = mb.MaxSpeed * TransportSystem.AirSpeedFactor(w, i, bp);
        var dir = DMath.Dir(heading);
        float desired = 0;
        if (mv.HasGoal)
        {
            var to = mv.Goal - pos;
            float d = DMath.Length(to);
            float arrive = MathF.Max(mv.ArriveRadius, 0.5f);
            if (d <= arrive) Arrive(ref mv);
            else
            {
                dir = to / d;
                // Brake so that we stop at the goal (v² = 2·a·d), and fly nose first: slow while turning.
                desired = MathF.Min(maxSpeed, HoverBrakeSpeed(d, arrive, mb.Acceleration));
                heading = DMath.RotateTowards(heading, DMath.HeadingOf(to), mb.TurnRate * DMath.Deg2Rad * dt);
                float align = DMath.Dot(DMath.Dir(heading), dir);
                desired *= Math.Clamp(0.3f + 0.7f * align, 0.3f, 1f);
            }
        }
        else if (DMath.LengthSquared(mv.Velocity) > 1e-4f) dir = DMath.Normalize(mv.Velocity);

        float speed = mv.Speed;
        float dv = mb.Acceleration * dt;
        speed = speed < desired ? MathF.Min(desired, speed + dv) : MathF.Max(desired, speed - dv * 1.5f);
        mv.Speed = speed;

        bool land = w.Cargo.AirMode[i] == AirModes.Land;
        var vel = dir * speed + Separation(w, i, bp, pos, mv.HasGoal) * MathF.Max(1f, mb.MaxSpeed * 0.25f) * (land ? 0.3f : 1f);
        var newPos = w.Terrain.Clamp(pos + vel * dt);
        mv.Velocity = (newPos - pos) / dt;
        mv.StuckTime = 0;
        mv.OrbitCenter = newPos;
        u.ScratchPos[i] = newPos;
        u.Heading[i] = heading;
        if (speed > 0.05f) u.Flags[i] |= UnitFlags.Moving;
        else u.Flags[i] &= ~UnitFlags.Moving;

        float targetAlt = w.Terrain.GetSurfaceHeight(newPos) + (land && bp.Cargo != null ? bp.Cargo.HoverHeight : mb.Altitude);
        float climb = MathF.Max(4f, mb.Altitude * 0.5f) * dt;
        u.Elevation[i] += Math.Clamp(targetAlt - u.Elevation[i], -climb, climb);
    }

    /// <summary>VTOL braking profile: the speed from which the aircraft stops at distance d (v² = 2·a·(d − arrive / 2)),
    /// plus 0.5 so it never creeps.</summary>
    private static float HoverBrakeSpeed(float d, float arrive, float accel) =>
        MathF.Sqrt(2f * accel * MathF.Max(0f, d - arrive * 0.5f)) + 0.5f;

    /// <summary>(E8) A gunship circles its target at this fraction of its shortest ground weapon range.</summary>
    public const float GunshipStandoffFraction = 0.6f;
    /// <summary>(E8) Circling speed of a gunship on its ring: this fraction of MaxSpeed (at least 1.5).</summary>
    public const float GunshipCircleSpeedFraction = 0.35f;
    /// <summary>(E8) On the ring = within this fraction of the standoff radius from it.</summary>
    public const float GunshipRingTolerance = 0.25f;
    /// <summary>(E8) The hold point leads the gunship's angular position on the ring by this angle (radians).</summary>
    private const float GunshipLeadAngle = 0.5f;

    /// <summary>(E8) Standoff radius of a gunship: <see cref="GunshipStandoffFraction"/> × the shortest range of its
    /// weapons that hit land or water, at least 3.</summary>
    public static float GunshipStandoff(UnitBlueprint bp)
    {
        float r = float.MaxValue;
        foreach (var wbp in bp.Weapons)
            if ((wbp.TargetMask & (LayerMask.Land | LayerMask.Water)) != 0) r = MathF.Min(r, wbp.Range);
        return r == float.MaxValue ? 3f : MathF.Max(3f, GunshipStandoffFraction * r);
    }

    /// <summary>
    /// (E8) Gunship flight: the VTOL hover profile (straight at a hold point, braking to stop there, see
    /// <see cref="HoverBrakeSpeed"/>) with three hold points. Attacking: a point on the standoff ring around the target
    /// (<see cref="GunshipStandoff"/>), <see cref="GunshipLeadAngle"/> ahead in its circling direction (OrbitDir;
    /// Recoil HoverAirMoveType "FLY_ATTACKING" picks such points at random), nose on the target, slow on the ring
    /// (<see cref="GunshipCircleSpeedFraction"/>). A move goal: the goal (nose first; arrives within its arrive radius,
    /// at the air group's pace). Idle: <c>OrbitCenter</c> (the last goal, or the home an idle chase returns to):
    /// it hovers there.
    /// </summary>
    private static void StepGunship(SimWorld w, int i, UnitBlueprint bp, float dt, bool attacking, Vector2 aim)
    {
        var u = w.Units;
        ref var mv = ref u.Move[i];
        var mb = bp.Movement;
        var pos = u.Pos[i];
        float heading = u.Heading[i];
        mv.Arrived = false;
        float maxSpeed = mb.MaxSpeed * TransportSystem.AirSpeedFactor(w, i, bp);
        float cap = maxSpeed, arrive = 0.5f, faceHeading = heading;
        bool face = false;
        Vector2 hold;
        if (attacking)
        {
            if (mv.HasGoal) mv.OrbitCenter = mv.Goal;
            float rs = GunshipStandoff(bp);
            var rel = pos - aim;
            float d = DMath.Length(rel);
            float ang = d > 1e-3f ? DMath.HeadingOf(rel) : heading;
            hold = aim + DMath.Dir(ang + mv.OrbitDir * GunshipLeadAngle) * rs;
            bool onRing = MathF.Abs(d - rs) <= GunshipRingTolerance * rs;
            if (onRing && mv.AirPhase != AirCircling)
            {
                mv.AirPhase = AirCircling;
                Testing.SimCoverage.Hit(w, Testing.CoverageEvent.GunshipCircle);
            }
            else if (d > 2f * rs) mv.AirPhase = AirApproach;
            if (mv.AirPhase == AirCircling) cap = MathF.Min(cap, MathF.Max(1.5f, GunshipCircleSpeedFraction * mb.MaxSpeed));
            if (d > 0.5f) { face = true; faceHeading = DMath.HeadingOf(-rel); }
        }
        else
        {
            mv.AirPhase = AirApproach;
            hold = mv.OrbitCenter;
            if (mv.HasGoal)
            {
                mv.OrbitCenter = mv.Goal;
                hold = mv.Goal;
                arrive = MathF.Max(mv.ArriveRadius, 1f);
                if (DMath.DistanceSquared(pos, mv.Goal) <= arrive * arrive) Arrive(ref mv);
                else cap = AirGroupSpeed(w, mv, pos, mb, maxSpeed, 0f);
            }
        }

        var to = hold - pos;
        float dh = DMath.Length(to);
        var dir = DMath.Dir(heading);
        float desired = 0;
        if (dh > 1f)
        {
            dir = to / dh;
            desired = MathF.Min(cap, HoverBrakeSpeed(dh, arrive, mb.Acceleration));
        }
        else if (DMath.LengthSquared(mv.Velocity) > 1e-4f) dir = DMath.Normalize(mv.Velocity);
        if (!face && desired > 0) faceHeading = DMath.HeadingOf(dir);
        heading = DMath.RotateTowards(heading, faceHeading, mb.TurnRate * DMath.Deg2Rad * dt);
        if (!face && desired > 0)
            desired *= Math.Clamp(0.3f + 0.7f * DMath.Dot(DMath.Dir(heading), dir), 0.3f, 1f); // nose first: slow while turning

        float speed = mv.Speed;
        float dv = mb.Acceleration * dt;
        speed = speed < desired ? MathF.Min(desired, speed + dv) : MathF.Max(desired, speed - dv * 1.5f);
        mv.Speed = speed;

        var vel = dir * speed + Separation(w, i, bp, pos, mv.HasGoal || attacking) * MathF.Max(1f, mb.MaxSpeed * 0.25f);
        var newPos = w.Terrain.Clamp(pos + vel * dt);
        mv.Velocity = (newPos - pos) / dt;
        mv.StuckTime = 0;
        u.ScratchPos[i] = newPos;
        u.Heading[i] = heading;
        if (speed > 0.05f) u.Flags[i] |= UnitFlags.Moving;
        else u.Flags[i] &= ~UnitFlags.Moving;
        EaseAltitude(w, i, mb, newPos, AltitudeOffset(AirRole.Gunship, i), dt);
    }
}
