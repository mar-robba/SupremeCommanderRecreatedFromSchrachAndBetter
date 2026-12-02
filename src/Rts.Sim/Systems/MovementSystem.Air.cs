using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Fixed-wing flight (<c>MotionLayer.Air</c>, not VTOL): fly to the goal, then orbit it (radius from speed and turn
/// rate); altitude eases towards the blueprint flight altitude; no terrain collision. VTOL transports hand over to
/// MovementSystem.Vtol.cs, satellites to MovementSystem.Orbital.cs. Runs inside the parallel movement phase: writes
/// only this unit's state.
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

    private static void StepAir(SimWorld w, int i, UnitBlueprint bp, float dt)
    {
        if (bp.IsVtol) { StepVtol(w, i, bp, dt); return; } // transports hover/land (MovementSystem.Vtol.cs)
        if (bp.Movement.Layer == MotionLayer.Orbital) { StepOrbital(w, i, bp, dt); return; } // satellites hover (MovementSystem.Orbital.cs)
        var u = w.Units;
        ref var mv = ref u.Move[i];
        var mb = bp.Movement;
        var pos = u.Pos[i];
        float heading = u.Heading[i];
        mv.Arrived = false;
        float orbitR = OrbitRadius(mb);
        Vector2 target = pos + DMath.Dir(heading);
        float desiredSpeed = mb.MaxSpeed * AirOrbitSpeedFactor;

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
                desiredSpeed = mb.MaxSpeed;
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

        float targetAlt = w.Terrain.GetSurfaceHeight(newPos) + mb.Altitude;
        float climb = MathF.Max(4f, mb.Altitude * 0.5f) * dt;
        u.Elevation[i] += Math.Clamp(targetAlt - u.Elevation[i], -climb, climb);
    }
}
