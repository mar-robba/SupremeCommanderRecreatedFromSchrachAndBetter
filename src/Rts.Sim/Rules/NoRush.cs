using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.World;

namespace Rts.Sim.Rules;

/// <summary>
/// (M8) No-rush timer (FAF lobby "No Rush"; SC1 had none): for <see cref="GameOptions.NoRushMinutes"/> minutes every
/// army's mobile units are held inside a circle of <see cref="GameOptions.NoRushRadius"/> around its start
/// (<see cref="Army.StartPos"/>: a unit that moved out is put back on the edge), and no weapon may aim at a unit or a
/// ground point inside another (non-allied) army's circle (the target is dropped). Carried units ride with their
/// carrier. Runs after TargetingSystem, before WeaponSystem; sequential. Off (0 minutes) = one compare.
/// FAF moves units back to the zone edge too; its weapon rule is not verified (our addition from the spec).
/// </summary>
public static class NoRush
{
    /// <summary>Ticks left of the no-rush period (0 = over or off).</summary>
    public static int TicksLeft(GameOptions o, int tick)
    {
        if (o.NoRushMinutes <= 0) return 0;
        int end = o.NoRushMinutes * 60 * SimWorld.TicksPerSecond;
        return tick < end ? end - tick : 0;
    }

    public static bool Active(SimWorld w) => TicksLeft(w.Options, w.Tick) > 0;

    public static void Run(SimWorld w)
    {
        if (w.Options.NoRushMinutes <= 0 || !Active(w)) return;
        var u = w.Units;
        float r = w.Options.NoRushRadius;
        float r2 = r * r;
        var armies = w.Armies;
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if ((u.Flags[i] & UnitFlags.Dead) != 0) continue;
            int a = u.Army[i];
            // 1. Hold mobile units inside their zone.
            if (!w.BpOf(i).IsStructure && w.Cargo.Carrier[i] < 0)
            {
                var c = armies[a].StartPos;
                var p = u.Pos[i];
                if (DMath.DistanceSquared(p, c) > r2)
                {
                    float d = DMath.Distance(p, c);
                    u.Pos[i] = c + (p - c) * (r / d);
                    Testing.SimCoverage.Hit(w, Testing.CoverageEvent.NoRushHeld);
                }
            }
            // 2. No weapon target inside another army's zone.
            foreach (ref var ws in u.WeaponsOf(i))
            {
                if (u.IsActive(ws.Target) && InForeignZone(w, a, u.Pos[ws.Target.Index], r2))
                {
                    ws.Target = UnitHandle.None;
                    Testing.SimCoverage.Hit(w, Testing.CoverageEvent.NoRushTargetDropped);
                }
                if (ws.HasGroundTarget && InForeignZone(w, a, ws.GroundTarget, r2))
                {
                    ws.HasGroundTarget = false;
                    Testing.SimCoverage.Hit(w, Testing.CoverageEvent.NoRushTargetDropped);
                }
            }
        }
    }

    /// <summary>Is <paramref name="p"/> inside the zone of an army that is neither <paramref name="army"/> nor its ally?</summary>
    public static bool InForeignZone(SimWorld w, int army, Vector2 p, float r2)
    {
        var armies = w.Armies;
        for (int a = 0; a < armies.Length; a++)
        {
            if (a == army || w.IsAlly(army, a) || armies[a].Defeated) continue;
            if (DMath.DistanceSquared(p, armies[a].StartPos) <= r2) return true;
        }
        return false;
    }
}
