using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using Rts.Sim.Core;

namespace Rts.Sim.Testing;

/// <summary>Hull overlap and the fog check of <see cref="SimInvariants"/>.</summary>
public sealed partial class SimInvariants
{
    /// <summary>Ships with ships and structures with structures: a pair closer than <see cref="OverlapShare"/> of the
    /// sum of their radii (bucketed in 16-unit cells; the count does not depend on the bucket order).</summary>
    private static void CheckOverlap(SimWorld w, Acc acc)
    {
        var u = w.Units;
        var buckets = new Dictionary<long, List<int>>();
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i) || (u.Flags[i] & UnitFlags.Carried) != 0 || !float.IsFinite(u.Pos[i].X) || !float.IsFinite(u.Pos[i].Y)) continue;
            var bp = w.BpOf(i);
            bool ship = bp.IsMobile && bp.Movement.Layer is MotionLayer.Water;
            if (!ship && !bp.IsStructure) continue;
            long key = ((long)(int)MathF.Floor(u.Pos[i].X / 16) << 32) ^ (uint)(int)MathF.Floor(u.Pos[i].Y / 16);
            if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<int>();
            list.Add(i);
        }
        foreach (var list in buckets.Values)
            for (int x = 0; x < list.Count; x++)
                for (int y = x + 1; y < list.Count; y++)
                {
                    int i = list[x], j = list[y];
                    var bi = w.BpOf(i);
                    var bj = w.BpOf(j);
                    if (bi.IsStructure != bj.IsStructure) continue;
                    float lim = (bi.Radius + bj.Radius) * OverlapShare;
                    if (DMath.DistanceSquared(u.Pos[i], u.Pos[j]) < lim * lim)
                    {
                        bool edge = !bi.IsStructure && (NearEdge(w, u.Pos[i], bi.Radius) || NearEdge(w, u.Pos[j], bj.Radius));
                        acc.Fail(bi.IsStructure ? "overlap.structures" : edge ? "overlap.ships.edge" : "overlap.ships", $"{U(w, i)} and {U(w, j)}", expected: edge);
                    }
                }
    }

    /// <summary>Ships pressed against the map edge (a move order to the edge or off the map) stack there: the clamp to
    /// the map undoes the separation push. A known limit (filed by A3, campaign 3), listed as an expected failure.</summary>
    private static bool NearEdge(SimWorld w, Vector2 p, float r) =>
        p.X < r + 1 || p.Y < r + 1 || p.X > w.Terrain.Width - r - 1 || p.Y > w.Terrain.Height - r - 1;

    /// <summary>The fog-filtered snapshot of <paramref name="army"/> holds no enemy unit it neither sees nor detects,
    /// and no wreck on a cell it never explored. Wrecks are the known leak (props are not filtered by intel, LESSONS
    /// "Relitti e giacimenti visibili"): an expected failure until track M7 filters them. Mass deposits are map data
    /// (<c>Terrain.Deposits</c>), known to every player as in SupCom, so they are not in the snapshot.</summary>
    private void CheckFog(SimWorld w, Acc acc, int army)
    {
        _snap ??= new SimSnapshot();
        var effects = w.Events.Effects.ToArray(); // the writer drains the cosmetic effects: put them back
        SnapshotWriter.Write(w, _snap, army);
        w.Events.Effects.Clear();
        w.Events.Effects.AddRange(effects);
        var u = w.Units;
        for (int k = 0; k < _snap.UnitCount; k++)
        {
            ref readonly var v = ref _snap.Units[k];
            int i = v.Index;
            if ((uint)i >= (uint)u.Capacity || (uint)v.Army >= (uint)w.Armies.Length || !w.IsEnemy(army, v.Army)) continue;
            if (!u.IsActive(i)) continue; // a death shown this tick
            if (!w.Intel.IsVisible(army, i) && !w.Intel.IsDetected(army, i))
                acc.Fail("fog.enemy.unit", $"army {army} snapshot holds {U(w, i)}");
        }
        for (int k = 0; k < _snap.PropCount; k++)
        {
            ref readonly var pv = ref _snap.Props[k];
            if (pv.Kind != PropKind.Wreck) continue;
            if (!w.Intel.IsPositionExplored(army, new Vector2(pv.Pos.X, pv.Pos.Z)))
                acc.Fail("fog.wreck", $"army {army} snapshot holds wreck {pv.Id} at {pv.Pos}", expected: true);
        }
    }
}
