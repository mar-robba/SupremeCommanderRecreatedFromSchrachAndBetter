using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G1; the code was C4's, in UnitRenderer.Cad.cs) The game as a source of <see cref="MotionSignals"/>: one
/// unit between two snapshots. Positions, headings, yaws and pitches are interpolated as the unit is drawn; a target, a
/// shot and the health are the newer snapshot's. Reads snapshots and blueprints only. Pure.</summary>
public static class GameSignals
{
    /// <param name="prev">The older snapshot (null = none yet); <paramref name="k"/> = the unit's view in <paramref name="cur"/>.</param>
    /// <param name="tick">The render tick, between the two.</param>
    /// <param name="unit">The matrix the unit is drawn with.</param>
    /// <param name="lastShot">The latest shot of (unit slot, generation, weapon, <c>WeaponView.ShotTick</c>); null = none is known.</param>
    public static MotionSignals Of(SimSnapshot? prev, SimSnapshot cur, int k, float tick, BlueprintDb db, in Matrix4x4 unit,
        Func<int, int, int, int, CadShot>? lastShot)
    {
        ref var v = ref cur.Units[k];
        var bp = db[v.Bp];
        var s = MotionSignals.Still(unit);
        s.Health = v.HealthFrac;
        s.Alive = v.HealthFrac > 0;
        bool known = prev != null && prev.TryGetUnit(v.Index, v.Gen, out _);
        int was = known ? prev!.SlotToView[v.Index] : -1;
        if (known && prev!.Tick < cur.Tick)
        {
            ref var p = ref prev.Units[was];
            float seconds = (cur.Tick - prev.Tick) * UnitRig.TickSeconds;
            s.Speed = new Vector2(v.Pos.X - p.Pos.X, v.Pos.Z - p.Pos.Z).Length() / seconds;
            s.Turn = DMath.AngleDiff(p.Heading, v.Heading) / seconds;
        }
        s.SpeedShare = Math.Clamp(s.Speed / MathF.Max(1f, bp.Movement.MaxSpeed), 0f, 1f);
        var aims = s.SetAims(bp.Weapons.Length);
        float alpha = known ? tick - prev!.Tick : 1;
        for (int w = 0; w < aims.Length; w++)
        {
            ref readonly var c = ref cur.WeaponOf(k, w);
            float yaw = c.Yaw, pitch = c.Pitch;
            if (known)
            {
                ref readonly var p = ref prev!.WeaponOf(was, w);
                yaw = p.Yaw + DMath.AngleDiff(p.Yaw, c.Yaw) * alpha;
                pitch = p.Pitch + (c.Pitch - p.Pitch) * alpha;
            }
            aims[w] = new AimChannel(yaw, pitch, c.Engaged, lastShot?.Invoke(v.Index, v.Gen, w, c.ShotTick) ?? default);
        }
        return s;
    }
}
