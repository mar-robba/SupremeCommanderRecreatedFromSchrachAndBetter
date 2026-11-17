using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>One broken invariant (or an expected failure / a listed observation): its name, the first offending
/// object and how many objects broke it in this check.</summary>
public readonly record struct InvariantFailure(string Name, string Detail, int Count);

/// <summary>Result of one <see cref="SimInvariants.Check"/>.</summary>
public sealed class InvariantReport
{
    public int Tick;
    /// <summary>Real failures: the run is broken.</summary>
    public readonly List<InvariantFailure> Failures = new();
    /// <summary>Known failures that a later module fixes (listed, never fail a run): the fog leak of wrecks (M7).</summary>
    public readonly List<InvariantFailure> Expected = new();
    /// <summary>Units with a move order and no progress for <see cref="SimInvariants.StuckTicks"/> (listed, not failed).</summary>
    public readonly List<string> Stuck = new();
    public bool Ok => Failures.Count == 0;
    public override string ToString() =>
        $"tick {Tick}: {(Ok ? "ok" : string.Join("; ", Failures.Select(f => $"{f.Name} x{f.Count} ({f.Detail})")))}" +
        (Expected.Count > 0 ? $"; expected: {string.Join(", ", Expected.Select(f => $"{f.Name} x{f.Count}"))}" : "") +
        (Stuck.Count > 0 ? $"; stuck {Stuck.Count}" : "");
}

/// <summary>
/// (A3) Invariants of a running world, checked between ticks (docs/architecture/testing.md "Sim invariants"): finite
/// numbers, units inside the map on a cell their layer allows, health and storage in range, handles not from the
/// future, bounded queues, no deep hull overlap of ships or of structures, a fog-filtered snapshot without unseen
/// enemies; stuck movers are listed. Read-only: it never changes the world (the snapshot it writes for the fog check
/// puts the cosmetic effect list back), so a run with checks ends with the same hash as one without. Off by default:
/// callers (fuzz bench, <c>ai --invariants</c>, tests) call <see cref="Check"/> every <see cref="DefaultInterval"/> ticks.
/// An instance keeps the stuck-unit tracking between checks (not saved: a test instrument).
/// </summary>
public sealed partial class SimInvariants
{
    public const int DefaultInterval = 50;
    /// <summary>60 s at 10 Hz.</summary>
    public const int StuckTicks = 600;
    /// <summary>Two hulls (ships, or structures) overlap when their centres are closer than this share of the sum of their radii.</summary>
    public const float OverlapShare = 0.5f;
    /// <summary>Upper bound of a factory's build queue (a queue this long means a count was not clamped).</summary>
    public const int MaxFactoryQueue = 2000;

    /// <summary>Army whose fog-filtered snapshot is checked (-1 = none).</summary>
    public int FogArmy;
    private readonly Dictionary<int, (int gen, Vector2 pos, int since)> _progress = new();
    [Persistence.NoSave] private SimSnapshot? _snap;

    public SimInvariants(int fogArmy = 0) => FogArmy = fogArmy;

    public InvariantReport Check(SimWorld w)
    {
        var r = new InvariantReport { Tick = w.Tick };
        var acc = new Acc(r);
        CheckUnits(w, acc);
        CheckProjectiles(w, acc);
        CheckArmies(w, acc);
        CheckOverlap(w, acc);
        if ((uint)FogArmy < (uint)w.Armies.Length && w.Intel.Enabled) CheckFog(w, acc, FogArmy);
        acc.Flush();
        return r;
    }

    /// <summary>Counts failures per name, keeps the first detail.</summary>
    private sealed class Acc(InvariantReport r)
    {
        private readonly List<(string name, string detail, int count, bool expected)> _items = new();
        public void Fail(string name, string detail, bool expected = false)
        {
            for (int k = 0; k < _items.Count; k++)
                if (_items[k].name == name) { _items[k] = _items[k] with { count = _items[k].count + 1 }; return; }
            _items.Add((name, detail, 1, expected));
        }
        public void Flush()
        {
            foreach (var it in _items)
                (it.expected ? r.Expected : r.Failures).Add(new InvariantFailure(it.name, it.detail, it.count));
        }
        public InvariantReport Report => r;
    }

    private static bool Finite(float f) => float.IsFinite(f);
    private static bool Finite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static string U(SimWorld w, int i) => $"unit {i} {w.BpOf(i).Id} army {w.Units.Army[i]} at {w.Units.Pos[i]}";

    private void CheckUnits(SimWorld w, Acc acc)
    {
        var u = w.Units;
        float W = w.Terrain.Width, H = w.Terrain.Height;
        var seen = new HashSet<int>();
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i)) continue;
            seen.Add(i);
            var bp = w.BpOf(i);
            var p = u.Pos[i];
            if (!Finite(p) || !Finite(u.Elevation[i]) || !Finite(u.Heading[i])) acc.Fail("unit.position.finite", U(w, i));
            if (!Finite(u.Move[i].Velocity) || !Finite(u.Move[i].Speed)) acc.Fail("unit.velocity.finite", U(w, i));
            if (!Finite(u.Health[i])) acc.Fail("unit.health.finite", U(w, i));
            else if (u.Health[i] > Veterancy.MaxHealth(w, i) * 1.001f + 0.01f) acc.Fail("unit.health.max", $"{U(w, i)} health {u.Health[i]} > {Veterancy.MaxHealth(w, i)}");
            bool carried = (u.Flags[i] & UnitFlags.Carried) != 0;
            bool air = bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital;
            float margin = air ? 40f : 0.01f;
            if (Finite(p) && !carried && (p.X < -margin || p.Y < -margin || p.X > W + margin || p.Y > H + margin))
                acc.Fail("unit.inside.map", U(w, i));
            else if (Finite(p) && !carried && !air && bp.IsMobile && u.IsComplete(i) && !OnAllowedCell(w, bp, p))
                acc.Fail("unit.layer.cell", $"{U(w, i)} layer {bp.Movement.Layer}");
            CheckHandles(w, acc, i);
            if (u.Orders[i].Count > Orders.OrderQueue.MaxOrders) acc.Fail("queue.orders.bounded", U(w, i));
            if (u.Factory[i].Queue is { Count: > MaxFactoryQueue } fq) acc.Fail("queue.factory.bounded", $"{U(w, i)} queue {fq.Count}");
            TrackStuck(w, acc, i);
        }
        if (_progress.Count > seen.Count)
            foreach (int gone in _progress.Keys.Where(x => !seen.Contains(x)).ToList()) _progress.Remove(gone);
    }

    /// <summary>The unit's cell or a neighbour is terrain its layer may stand on (terrain only: a unit may stand on a
    /// structure's edge cell while it is pushed out, and a finished unit leaves its factory's footprint).</summary>
    private static bool OnAllowedCell(SimWorld w, UnitBlueprint bp, Vector2 p)
    {
        var g = w.Paths.GridFor(bp);
        if (g == null) return true; // nav grids are built on the first tick
        int cx = (int)MathF.Floor(p.X), cz = (int)MathF.Floor(p.Y);
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = Math.Clamp(cx + dx, 0, w.Terrain.Width - 1), z = Math.Clamp(cz + dz, 0, w.Terrain.Height - 1);
                if (Pathfinding.NavGrid.Traversable(w.Terrain, g.Layer, g.MaxSlope, x, z)) return true;
            }
        return false;
    }

    /// <summary>A stored handle is None or names a slot in range whose generation is not in the future (a handle with
    /// a later generation would become valid, for another unit, once the slot is reused).</summary>
    private static void CheckHandle(SimWorld w, Acc acc, int i, UnitHandle h, string where)
    {
        if (h.IsNone) return; // any negative index is None for the sim (UnitHandle.IsNone)
        var u = w.Units;
        if ((uint)h.Index >= (uint)u.Capacity) acc.Fail("handle.range", $"{U(w, i)} {where} {h}");
        else if (h.Generation > u.Gen[h.Index]) acc.Fail("handle.generation", $"{U(w, i)} {where} {h} (slot gen {u.Gen[h.Index]})");
    }

    private static void CheckHandles(SimWorld w, Acc acc, int i)
    {
        var u = w.Units;
        foreach (ref readonly var o in u.Orders[i].AsSpan())
        {
            CheckHandle(w, acc, i, o.Target, $"order {o.Type} target");
            if (o.Type == Orders.OrderType.Build) CheckHandle(w, acc, i, o.Spawned, "order Build spawned"); // Reclaim keeps a prop handle there
            if (!Finite(o.Pos) || !Finite(o.FormationOffset) || !Finite(o.Aux) || !Finite(o.Heading))
                acc.Fail("order.finite", $"{U(w, i)} order {o.Type} pos {o.Pos}");
        }
        foreach (ref readonly var ws in u.WeaponsOf(i)) CheckHandle(w, acc, i, ws.Target, "weapon target");
        CheckHandle(w, acc, i, u.Builder[i].Target, "builder target");
        CheckHandle(w, acc, i, u.Factory[i].Current, "factory current");
    }

    private void TrackStuck(SimWorld w, Acc acc, int i)
    {
        var u = w.Units;
        var q = u.Orders[i];
        bool moving = !q.IsEmpty && q.Current.Type is Orders.OrderType.Move && w.BpOf(i).IsMobile;
        if (!moving) { _progress.Remove(i); return; }
        if (!_progress.TryGetValue(i, out var pr) || pr.gen != u.Gen[i] || Vector2.DistanceSquared(pr.pos, u.Pos[i]) > 4f)
        {
            _progress[i] = (u.Gen[i], u.Pos[i], w.Tick);
            return;
        }
        if (w.Tick - pr.since >= StuckTicks) acc.Report.Stuck.Add($"{U(w, i)} -> {q.Current.Destination} since tick {pr.since}");
    }

    private static void CheckProjectiles(SimWorld w, Acc acc)
    {
        var pj = w.Projectiles;
        for (int k = 0; k < pj.AliveCount; k++)
        {
            int i = pj.AliveList[k];
            if (!pj.Alive[i]) continue;
            if (!Finite(pj.Pos[i]) || !Finite(pj.Vel[i]) || !Finite(pj.TargetPos[i]) || !Finite(pj.TimeLeft[i]) || !Finite(pj.Damage[i]))
                acc.Fail("projectile.finite", $"projectile {i} from bp {pj.SourceBp[i]} pos {pj.Pos[i]} vel {pj.Vel[i]}");
        }
    }

    private static void CheckArmies(SimWorld w, Acc acc)
    {
        for (int a = 0; a < w.Armies.Length; a++)
        {
            var ar = w.Armies[a].Eco;
            if (!Finite(ar.Mass) || !Finite(ar.Energy) || !Finite(ar.MassMax) || !Finite(ar.EnergyMax) || !Finite(ar.MassIncome)
                || !Finite(ar.EnergyIncome) || !Finite(ar.MassDemand) || !Finite(ar.EnergyDemand))
                acc.Fail("army.resources.finite", $"army {a} mass {ar.Mass}/{ar.MassMax} energy {ar.Energy}/{ar.EnergyMax}");
            else if (ar.Mass < -0.01f || ar.Energy < -0.01f || ar.Mass > ar.MassMax + 0.01f || ar.Energy > ar.EnergyMax + 0.01f)
                acc.Fail("army.storage.range", $"army {a} mass {ar.Mass}/{ar.MassMax} energy {ar.Energy}/{ar.EnergyMax}");
        }
    }
}
