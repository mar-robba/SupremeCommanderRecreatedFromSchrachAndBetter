using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Testing;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (E8) Aircraft flight (docs/architecture/pathing.md "Aircraft flight"), by <see cref="UnitBlueprint.FlightRole"/>:
/// <list type="bullet">
/// <item>Attacking (<see cref="AirTarget"/>): bombers fly runs (approach on a line through the target, drop when the
///   impact prediction fits (WeaponSystem.UpdateBomb), fly on past, turn on their circle, come back); fighters (and a
///   bomber on an air target) fly passes: intercept with lead, overshoot, turn at the minimum radius
///   (<see cref="MinTurnRadius"/>). No orbit over the target.</item>
/// <item>Not attacking: fly to the goal (in an air group at the group's pace), then orbit it (radius from speed and turn
///   rate), as before E8.</item>
/// <item>Gunships hover (MovementSystem.Vtol.cs <c>StepGunship</c>), VTOL transports (<c>StepVtol</c>), satellites
///   (MovementSystem.Orbital.cs).</item>
/// <item>Altitude eases towards the blueprint flight altitude plus <see cref="AltitudeOffset"/> (fighters above bombers
///   above gunships, a small spread inside a group); no terrain collision.</item>
/// </list>
/// Runs inside the parallel movement phase: writes only this unit's state; reads the target's committed position and
/// its velocity from the separation snapshot (<c>PathService.Sep</c>), never the target's live MoveState.
/// </summary>
public static partial class MovementSystem
{
    /// <summary>Idle orbit radius of an air unit (comfortably above its minimum turning radius).</summary>
    public static float OrbitRadius(MovementBlueprint mb)
    {
        float omega = MathF.Max(0.1f, mb.TurnRate * DMath.Deg2Rad);
        return MathF.Max(3f, 1.25f * (mb.MaxSpeed * AirOrbitSpeedFactor) / omega);
    }

    private const float AirOrbitSpeedFactor = 0.8f;

    /// <summary>(E8) <see cref="MoveState.AirPhase"/> values.</summary>
    public const byte AirApproach = 0, AirOvershoot = 1, AirTurnBack = 2, AirCircling = 3;

    /// <summary>(E8) A pass ends (turn back) this many minimum turn radii past a fighter's target.</summary>
    public const float FighterBreakRadii = 2f;
    /// <summary>(E8) Turn-back ends (a new run starts) once the target is within this cosine of the nose (~14°).</summary>
    public const float RunAlignCos = 0.97f;
    /// <summary>(E8) Lead: aim where the target will be after the flight time to it, at most this many seconds.</summary>
    public const float MaxLeadTime = 3f;
    /// <summary>(E8) The movement goal counts as "the attacked target" within this distance of it.</summary>
    private const float AttackGoalSlack = 4f;
    /// <summary>(E8) Grouped fixed-wing aircraft never fly slower than this fraction of their own top speed.</summary>
    private const float AirGroupMinSpeed = 0.5f;

    /// <summary>(E8) Minimum turn radius of an aircraft at full speed: MaxSpeed / turn rate (rad/s), at least 1 (BAR
    /// <c>unit_airunitsturnradius</c>, Recoil StrafeAirMoveType: radius = speed-proportional).</summary>
    public static float MinTurnRadius(MovementBlueprint mb) =>
        MathF.Max(1f, mb.MaxSpeed / MathF.Max(0.1f, mb.TurnRate * DMath.Deg2Rad));

    /// <summary>(E8) How far past its target a bomber flies before it turns back: 2.5 turn radii plus the distance a
    /// bomb travels forward while it falls from the flight altitude (so the next run is straight when it drops).</summary>
    public static float BomberRunLength(MovementBlueprint mb) =>
        2.5f * MinTurnRadius(mb) + mb.MaxSpeed * MathF.Sqrt(2f * MathF.Max(0f, mb.Altitude) / Combat.Ballistics.Gravity);

    /// <summary>(E8) Height added to the blueprint altitude: altitude layers by role (fighters +1.5 above bombers; gunships
    /// fly low by data) and a spread of -0.5 / 0 / +0.5 by unit index so a group is not one dot.</summary>
    public static float AltitudeOffset(AirRole role, int i) =>
        (role == AirRole.Fighter ? 1.5f : 0f) + (i % 3 - 1) * 0.5f;

    private static void StepAir(SimWorld w, int i, UnitBlueprint bp, float dt)
    {
        if (bp.IsVtol) { StepVtol(w, i, bp, dt); return; } // transports hover/land (MovementSystem.Vtol.cs)
        if (bp.Movement.Layer == MotionLayer.Orbital) { StepOrbital(w, i, bp, dt); return; } // satellites hover (MovementSystem.Orbital.cs)
        var u = w.Units;
        ref var mv = ref u.Move[i];
        var role = bp.FlightRole;
        bool attacking = AirTarget(w, i, bp, role, mv, out var aim, out var aimVel, out bool airTarget);
        if (role == AirRole.Gunship) { StepGunship(w, i, bp, dt, attacking, aim); return; } // hover (MovementSystem.Vtol.cs)
        var mb = bp.Movement;
        var pos = u.Pos[i];
        float heading = u.Heading[i];
        mv.Arrived = false;
        float orbitR = OrbitRadius(mb);
        Vector2 target = pos + DMath.Dir(heading);
        float desiredSpeed = mb.MaxSpeed * AirOrbitSpeedFactor;

        if (attacking)
        {
            if (mv.HasGoal) mv.OrbitCenter = mv.Goal;
            target = AttackRun(w, bp, role, ref mv, pos, heading, aim, aimVel, airTarget);
            desiredSpeed = mb.MaxSpeed;
        }
        else
        {
            mv.AirPhase = AirApproach;
            if (mv.HasGoal)
            {
                mv.OrbitCenter = mv.Goal;
                float arrive = MathF.Max(mv.ArriveRadius, 0.35f * orbitR);
                if (DMath.DistanceSquared(pos, mv.Goal) <= arrive * arrive)
                {
                    Arrive(ref mv);
                }
                else
                {
                    target = mv.Goal;
                    desiredSpeed = AirGroupSpeed(w, mv, pos, mb, mb.MaxSpeed, AirGroupMinSpeed * mb.MaxSpeed);
                }
            }
            if (!mv.HasGoal)
            {
                // Orbit: steer at a point on the circle a bit ahead of our angular position.
                var rel = pos - mv.OrbitCenter;
                float d = DMath.Length(rel);
                if (d > orbitR * 3f) target = mv.OrbitCenter;
                else
                {
                    float ang = d > 1e-3f ? DMath.HeadingOf(rel) : heading;
                    target = mv.OrbitCenter + DMath.Dir(ang + mv.OrbitDir * 0.8f) * orbitR;
                }
            }
        }

        var to = target - pos;
        float desiredHeading = DMath.LengthSquared(to) > 1e-6f ? DMath.HeadingOf(to) : heading;
        heading = DMath.RotateTowards(heading, desiredHeading, mb.TurnRate * DMath.Deg2Rad * dt);

        desiredSpeed *= Transport.TransportSystem.AirSpeedFactor(w, i, bp); // out of fuel = slow
        float speed = mv.Speed;
        float dv = mb.Acceleration * dt;
        speed = speed < desiredSpeed ? MathF.Min(desiredSpeed, speed + dv) : MathF.Max(desiredSpeed, speed - dv);
        mv.Speed = speed;

        var vel = DMath.Dir(heading) * speed + Separation(w, i, bp, pos, true) * MathF.Max(1f, mb.MaxSpeed * 0.25f);
        var newPos = w.Terrain.Clamp(pos + vel * dt);
        mv.Velocity = (newPos - pos) / dt;
        mv.StuckTime = 0;
        u.ScratchPos[i] = newPos;
        u.Heading[i] = heading;
        u.Flags[i] |= UnitFlags.Moving;
        EaseAltitude(w, i, mb, newPos, AltitudeOffset(role, i), dt);
    }

    /// <summary>Altitude eases towards surface + blueprint altitude + offset (climb rate max(4, altitude / 2) per second).</summary>
    private static void EaseAltitude(SimWorld w, int i, MovementBlueprint mb, Vector2 newPos, float offset, float dt)
    {
        float targetAlt = w.Terrain.GetSurfaceHeight(newPos) + mb.Altitude + offset;
        float climb = MathF.Max(4f, mb.Altitude * 0.5f) * dt;
        w.Units.Elevation[i] += Math.Clamp(targetAlt - w.Units.Elevation[i], -climb, climb);
    }

    /// <summary>(E8) Speed of a grouped aircraft flying to its goal (air groups, <see cref="AssignGroup"/>): remaining / T
    /// (T = the time the slowest member needs, <see cref="ComputeGroupPace"/>, sequential) so the group arrives together,
    /// between <paramref name="floor"/> (and half the slowest member's speed) and <paramref name="max"/>. Not grouped = max.</summary>
    private static float AirGroupSpeed(SimWorld w, in MoveState mv, Vector2 pos, MovementBlueprint mb, float max, float floor)
    {
        if (mv.GroupId == 0 || !w.Paths.Groups.TryGetValue(mv.GroupId, out var gp) || gp.Time <= 0.05f) return max;
        float sync = MathF.Max(0, DMath.Distance(pos, mv.Goal) - mv.ArriveRadius) / gp.Time;
        return MathF.Min(MathF.Max(sync, MathF.Max(floor, 0.5f * gp.MinSpeed)), max);
    }

    /// <summary>
    /// (E8) The point this aircraft attacks: the front Attack order's target (a unit, or its last known position in
    /// the fog, or a ground point), else an engaged weapon target while the movement goal is that target (attack-move
    /// / patrol chase, idle chase; bombers prefer their bomb's target, gunships a ground weapon's). A move order past
    /// an enemy keeps flying to its destination (false). Reads only this unit's weapons and orders, the target's
    /// committed position and its velocity from the separation snapshot.
    /// </summary>
    private static bool AirTarget(SimWorld w, int i, UnitBlueprint bp, AirRole role, in MoveState mv,
        out Vector2 aim, out Vector2 vel, out bool air)
    {
        aim = default;
        vel = default;
        air = false;
        int n = Math.Min(bp.Weapons.Length, UnitStore.MaxWeapons);
        if (n == 0) return false;
        var u = w.Units;
        var q = u.Orders[i];
        if (!q.IsEmpty && q.Current.Type == OrderType.Attack)
        {
            // The order's target, not the weapon's: targeting drops a target out of weapon range, and a run flies
            // far past it. Lost in the fog = the last known position the order keeps (OrderSystem).
            var o = q.Current;
            if (o.Target.IsNone) { aim = o.Pos; return true; }
            if (!u.IsActive(o.Target)) return false;
            int ti = o.Target.Index;
            if (!Combat.CombatState.CanSee(w, u.Army[i], ti)) { aim = o.Pos; return true; }
            aim = u.Pos[ti];
            vel = w.Paths.Sep[ti].Vel;
            air = w.BpOf(ti).Movement.Layer == MotionLayer.Air;
            return true;
        }
        var ws = u.WeaponsOf(i);
        int pick = -1;
        for (int pass = role is AirRole.Bomber or AirRole.Gunship ? 0 : 1; pass < 2 && pick < 0; pass++)
            for (int wi = 0; wi < n; wi++)
            {
                var wbp = bp.Weapons[wi];
                if (pass == 0 && (role == AirRole.Bomber ? !(wbp.Ballistic && wbp.MuzzleVelocity <= 0)
                        : (wbp.TargetMask & (LayerMask.Land | LayerMask.Water)) == 0)) continue;
                if (u.IsActive(ws[wi].Target) || ws[wi].HasGroundTarget) { pick = wi; break; }
            }
        if (pick < 0) return false;
        var t = ws[pick].Target;
        if (u.IsActive(t))
        {
            aim = u.Pos[t.Index];
            vel = w.Paths.Sep[t.Index].Vel;
            air = w.BpOf(t.Index).Movement.Layer == MotionLayer.Air;
        }
        else aim = ws[pick].GroundTarget;
        return mv.HasGoal && DMath.DistanceSquared(mv.Goal, aim) <= AttackGoalSlack * AttackGoalSlack;
    }

    /// <summary>
    /// (E8) One step of a bomber run or a fighter pass; returns the point to steer at. Approach: steer at the target
    /// led by its velocity (flight time, at most <see cref="MaxLeadTime"/>); once the target is behind (or too close to
    /// turn onto: inside the turn radius and more than ~45° off the nose, Recoil's "near goal" rule) fly straight on
    /// (overshoot) until <see cref="BomberRunLength"/> (bomber on a ground target) or <see cref="FighterBreakRadii"/>
    /// turn radii away, then turn back at the turn rate until the target is on the nose again: the next run.
    /// </summary>
    private static Vector2 AttackRun(SimWorld w, UnitBlueprint bp, AirRole role, ref MoveState mv, Vector2 pos,
        float heading, Vector2 aim, Vector2 aimVel, bool airTarget)
    {
        var mb = bp.Movement;
        float r = MinTurnRadius(mb);
        bool run = role == AirRole.Bomber && !airTarget;
        float dOut = run ? BomberRunLength(mb) : FighterBreakRadii * r;
        float lead = MathF.Min(DMath.Distance(pos, aim) / MathF.Max(1f, mb.MaxSpeed), MaxLeadTime);
        var p = aim + aimVel * lead;
        var to = p - pos;
        float d = DMath.Length(to);
        var fwd = DMath.Dir(heading);
        float cos = d > 1e-3f ? DMath.Dot(fwd, to) / d : 1f;
        switch (mv.AirPhase)
        {
            case AirOvershoot:
                if (d >= dOut)
                {
                    mv.AirPhase = AirTurnBack;
                    if (run) SimCoverage.Hit(w, CoverageEvent.BomberRunTurn);
                }
                break;
            case AirTurnBack:
                if (cos > RunAlignCos) mv.AirPhase = AirApproach;
                else if (d < r && cos < 0f) mv.AirPhase = AirOvershoot; // the target came inside the turn: fly out again
                break;
            default:
                mv.AirPhase = AirApproach;
                if (cos < 0f && d < dOut || d < r && cos < 0.7f)
                {
                    mv.AirPhase = AirOvershoot;
                    if (!run) SimCoverage.Hit(w, CoverageEvent.FighterPass);
                }
                break;
        }
        return mv.AirPhase == AirOvershoot ? pos + fwd * 10f : p;
    }
}
