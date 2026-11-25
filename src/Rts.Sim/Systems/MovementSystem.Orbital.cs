using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Orbital flight (satellites, <see cref="MotionLayer.Orbital"/>): no pathing (every cell passable), no separation,
/// an absolute altitude. The satellite hovers: it flies straight at its hold point with a braking profile (v² = 2·a·d)
/// and stops over it, never circling. The hold point is the goal while it has one, else
/// <see cref="MoveState.OrbitCenter"/> (the last goal, or the home an idle chase returns to). It stops where it is
/// once an engaged weapon target is well inside range (<see cref="OrbitalHoldRangeFraction"/> of the weapon's range,
/// ground plane). It turns toward its weapon target, else toward where it flies, else keeps its heading.
/// PARALLEL (MovementSystem.Run): writes only unit i.
/// </summary>
public static partial class MovementSystem
{
    /// <summary>An engaged target nearer than this fraction of the weapon's range makes a satellite stop.</summary>
    public const float OrbitalHoldRangeFraction = 0.5f;

    private static void StepOrbital(SimWorld w, int i, UnitBlueprint bp, float dt)
    {
        var u = w.Units;
        ref var mv = ref u.Move[i];
        var mb = bp.Movement;
        var pos = u.Pos[i];
        float heading = u.Heading[i];
        mv.Arrived = false;

        bool engaged = OrbitalAim(w, i, bp, pos, out var aim, out bool inside);
        if (mv.HasGoal)
        {
            if (inside && DMath.DistanceSquared(mv.Goal, aim) <= 1f)
            {
                Arrive(ref mv); // a chase / attack goal is the target itself: in range is there
                mv.OrbitCenter = pos;
            }
            else
            {
                mv.OrbitCenter = mv.Goal;
                float arrive = MathF.Max(mv.ArriveRadius, 0.5f);
                if (DMath.DistanceSquared(pos, mv.Goal) <= arrive * arrive) Arrive(ref mv); // then it settles over the goal
            }
        }
        else if (inside) mv.OrbitCenter = pos;

        var to = mv.OrbitCenter - pos;
        float d = DMath.Length(to);
        var desired = Vector2.Zero;
        if (d > 0.01f)
        {
            float v = MathF.Min(mb.MaxSpeed, MathF.Min(DMath.Sqrt(2f * mb.Acceleration * d), d / dt));
            desired = to * (v / d);
        }
        var vel = mv.Velocity;
        var dv = desired - vel;
        float maxDv = mb.Acceleration * dt, dvLen = DMath.Length(dv);
        if (dvLen > maxDv) dv *= maxDv / dvLen;
        vel += dv;

        var face = engaged ? aim - pos : vel;
        if (DMath.LengthSquared(face) > (engaged ? 1e-6f : 0.25f))
            heading = DMath.RotateTowards(heading, DMath.HeadingOf(face), mb.TurnRate * DMath.Deg2Rad * dt);

        var newPos = w.Terrain.Clamp(pos + vel * dt);
        mv.Velocity = (newPos - pos) / dt;
        mv.Speed = DMath.Length(mv.Velocity);
        mv.StuckTime = 0;
        u.ScratchPos[i] = newPos;
        u.Heading[i] = heading;
        if (mv.Speed > 0.05f) u.Flags[i] |= UnitFlags.Moving; else u.Flags[i] &= ~UnitFlags.Moving;

        float targetAlt = MathF.Max(mb.Altitude, w.Terrain.GetSurfaceHeight(newPos) + OrbitalMinClearance);
        float climb = OrbitalClimbRate * dt;
        u.Elevation[i] += Math.Clamp(targetAlt - u.Elevation[i], -climb, climb);
    }

    /// <summary>The first engaged weapon target of unit i (a unit or a ground point) and whether it is well inside
    /// that weapon's range on the ground plane. Reads only unit i and the targets' positions (thread-safe).</summary>
    private static bool OrbitalAim(SimWorld w, int i, UnitBlueprint bp, Vector2 pos, out Vector2 aim, out bool inside)
    {
        var u = w.Units;
        var ws = u.WeaponsOf(i);
        for (int wi = 0; wi < bp.Weapons.Length && wi < UnitStore.MaxWeapons; wi++)
        {
            bool unit = u.IsActive(ws[wi].Target);
            if (!unit && !ws[wi].HasGroundTarget) continue;
            aim = unit ? u.Pos[ws[wi].Target.Index] : ws[wi].GroundTarget;
            float hold = bp.Weapons[wi].Range * OrbitalHoldRangeFraction;
            inside = DMath.DistanceSquared(pos, aim) <= hold * hold;
            return true;
        }
        aim = pos;
        inside = false;
        return false;
    }
}
