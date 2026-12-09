using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Per-world state of <see cref="StationSystem"/>: the engineering stations and the automatic job of each.
/// Plain data (saved like every per-world table).
/// </summary>
public sealed class StationState
{
    private static readonly ConditionalWeakTable<SimWorld, StationState> Table = new();

    public static StationState Of(SimWorld w) => Table.GetValue(w, static x => new StationState(x));
    public static bool TryGet(SimWorld w, [NotNullWhen(true)] out StationState? s) => Table.TryGetValue(w, out s);

    /// <summary>The stations, in spawn order (dead ones are pruned in Run).</summary>
    public readonly List<UnitHandle> Stations = new();
    /// <summary>Automatic job per unit slot (<see cref="StationSystem.JobNone"/>...).</summary>
    public readonly byte[] Job;
    /// <summary>The job's subject per unit slot: an allied unit (repair / assist) or a prop (reclaim).</summary>
    public readonly UnitHandle[] Target;

    private StationState(SimWorld w)
    {
        Job = new byte[w.Units.Capacity];
        Target = new UnitHandle[w.Units.Capacity];
        Array.Fill(Target, UnitHandle.None);
    }
}

/// <summary>
/// Engineering stations (UEF Kennel, Cybran Hive; blueprint block <c>Station</c>, <see cref="UnitBlueprint.IsStation"/>):
/// an immobile builder that works inside its radius without orders. Called by <see cref="ConstructionSystem.Run"/>
/// after the engineers' orders (SEQUENTIAL), so a station uses the same <see cref="ConstructionSystem.Work"/> /
/// <see cref="ConstructionSystem.ReclaimProp"/> path as an engineer: pay first, stall with the economy.
/// <list type="bullet">
/// <item>Range: a unit or prop whose edge is within <c>Station.Radius</c> of the station's center
/// (<see cref="ConstructionSystem.BuildRange"/> with the radius in place of the engineer base range). A station never moves.</item>
/// <item>Automatic job (empty order queue), picked by a scan every <see cref="ScanInterval"/> ticks (staggered by unit
/// index) and kept while it is valid: repair the nearest damaged ally &gt; assist the nearest work (an unfinished allied
/// structure, an upgrade or enhancement in progress, the unit a factory is building, the unit another structure is
/// building) &gt; reclaim the nearest prop (started only while the army has room in storage for what the prop
/// gives; once started it is finished). Flying aircraft, satellites and carried units are never picked; paused or
/// stunned owners of work are left alone.</item>
/// <item>Orders: Repair, Reclaim and Guard (assist), run by the engineer code. A Repair / Reclaim whose target is out of
/// range is dropped; a Guard is kept and comes first whenever its target has work in range (the automatic job fills
/// the gaps); a Guard on a structure out of range or on a dead unit is dropped.</item>
/// <item>A paused, stunned, unfinished or upgrading station does nothing (its own upgrade uses its build power:
/// <see cref="UpgradeSystem.Run"/>).</item>
/// </list>
/// </summary>
public static class StationSystem
{
    /// <summary>An idle station scans every this many ticks, staggered by unit index ((tick + i) % N == 0).</summary>
    public const int ScanInterval = 5;
    /// <summary>Extra radius of the unit query (centers) so big structures whose EDGE is in range are found.</summary>
    private const float QueryPad = 8f;

    public const byte JobNone = 0, JobRepair = 1, JobAssist = 2, JobReclaim = 3;

    // Scratch, cleared before use (per thread: several SimWorlds may step at once in one process).
    [ThreadStatic, Persistence.NoSave] private static List<int>? t_tmp;
    private static List<int> _tmp => t_tmp ??= new();

    /// <summary>Spawn hook (from ConstructionSystem.InitUnit; re-run on blueprint swaps, so idempotent). Sequential.</summary>
    public static void InitUnit(SimWorld w, int i, UnitBlueprint bp)
    {
        StationState? s;
        if (bp.IsStation) s = StationState.Of(w);
        else if (!StationState.TryGet(w, out s)) return;
        s.Job[i] = JobNone;
        s.Target[i] = UnitHandle.None;
        var h = w.Units.HandleOf(i);
        bool registered = s.Stations.Contains(h);
        if (bp.IsStation) { if (!registered) s.Stations.Add(h); }
        else if (registered) s.Stations.Remove(h);
    }

    /// <summary>The automatic job of station i (<see cref="JobNone"/> when it has none or is not a station).</summary>
    public static byte JobOf(SimWorld w, int i) => StationState.TryGet(w, out var s) ? s.Job[i] : JobNone;

    /// <summary>True if the edge of unit j is inside the work radius of station i.</summary>
    public static bool InRange(SimWorld w, int i, UnitBlueprint bp, int j)
    {
        float r = ConstructionSystem.BuildRange(bp, w.BpOf(j));
        return DMath.DistanceSquared(w.Units.Pos[i], w.Units.Pos[j]) <= r * r;
    }

    internal static void Run(SimWorld w)
    {
        if (!StationState.TryGet(w, out var s) || s.Stations.Count == 0) return;
        var u = w.Units;
        int n = 0;
        for (int k = 0; k < s.Stations.Count; k++)
            if (u.IsActive(s.Stations[k])) s.Stations[n++] = s.Stations[k];
        s.Stations.RemoveRange(n, s.Stations.Count - n);
        foreach (var h in s.Stations) Step(w, s, h.Index);
    }

    private static void Step(SimWorld w, StationState s, int i)
    {
        var u = w.Units;
        var bp = w.BpOf(i);
        if (!bp.IsStation) return;
        ref var e = ref u.Econ[i];
        e.MassRequest = 0;
        e.EnergyRequest = 0;
        e.ReclaimMass = 0;
        e.ReclaimEnergy = 0;
        if (u.Upgrade[i].Active) { ClearJob(s, i); return; } // UpgradeSystem.Run: the station's build power goes into its own upgrade
        if (!u.IsComplete(i) || (u.Flags[i] & (UnitFlags.Paused | UnitFlags.Stunned)) != 0 || Toggles.IsOff(u, i, Orders.ToggleMask.Production)) // (M6)
        {
            ClearJob(s, i);
            ConstructionSystem.Idle(w, i);
            return;
        }

        var q = u.Orders[i];
        if (!q.IsEmpty && ExecOrder(w, i, bp, q)) { ClearJob(s, i); return; }

        if (s.Job[i] != JobNone && !StepJob(w, s, i, bp)) ClearJob(s, i);
        if (s.Job[i] != JobNone) return;
        if ((w.Tick + i) % ScanInterval == 0 && Scan(w, s, i, bp) && StepJob(w, s, i, bp)) { Testing.SimCoverage.Hit(w, Testing.CoverageEvent.StationDroneWork); return; }
        ClearJob(s, i);
        ConstructionSystem.Idle(w, i);
    }

    private static void ClearJob(StationState s, int i)
    {
        s.Job[i] = JobNone;
        s.Target[i] = UnitHandle.None;
    }

    /// <summary>Runs the front order with the engineer code. True = the station worked on it this tick; false = it did
    /// nothing (dropped, or a Guard with no work in range), so the automatic job may run.</summary>
    private static bool ExecOrder(SimWorld w, int i, UnitBlueprint bp, OrderQueue q)
    {
        var u = w.Units;
        ref var o = ref q.Current;
        switch (o.Type)
        {
            case OrderType.Repair:
            case OrderType.Reclaim:
            {
                int count = q.Count;
                if (o.Type == OrderType.Repair) ConstructionSystem.ExecRepair(w, i, bp, q, ref o);
                else ConstructionSystem.ExecReclaim(w, i, bp, q, ref o);
                if (u.Builder[i].Mode != BuilderMode.None) return true;
                // A finished order popped itself. Still there and idle = out of range (a station cannot walk): drop it.
                if (q.Count == count) Testing.SimCoverage.Pop(w, q);
                return false;
            }
            case OrderType.Guard:
            {
                var g = o.Target;
                if (!u.IsActive(g) || g.Index == i || !w.IsAlly(u.Army[i], u.Army[g.Index])) { Testing.SimCoverage.Pop(w, q); return false; }
                ConstructionSystem.ExecGuardAssist(w, i, bp, ref o);
                if (u.Builder[i].Mode != BuilderMode.None) return true;
                if (w.BpOf(g.Index).IsStructure && !InRange(w, i, bp, g.Index)) Testing.SimCoverage.Pop(w, q); // it will never be in range
                return false;
            }
            default:
                Testing.SimCoverage.Pop(w, q); // nothing else is accepted by CommandSystem
                return false;
        }
    }

    /// <summary>One tick of the automatic job. False = the job is over (done, target gone, out of range, not needed).</summary>
    private static bool StepJob(SimWorld w, StationState s, int i, UnitBlueprint bp)
    {
        var t = s.Target[i];
        if (s.Job[i] == JobReclaim)
        {
            return w.Props.IsActive(t)
                && ConstructionSystem.ReclaimProp(w, i, bp, t.Index) == ConstructionSystem.PropReclaim.Draining;
        }
        if (!w.Units.IsActive(t)) return false;
        if (JobFor(w, i, t.Index, scan: false, out var work, out var mode) != s.Job[i]) return false;
        if (!InRange(w, i, bp, t.Index)) return false;
        ConstructionSystem.Work(w, i, work, mode);
        return true;
    }

    /// <summary>
    /// What station i can do for unit j: <see cref="JobRepair"/> (j is damaged), <see cref="JobAssist"/> (j is a site,
    /// upgrades, or builds a unit: <paramref name="work"/> is the unit that receives the build power) or
    /// <see cref="JobNone"/>. Range is not checked here.
    /// </summary>
    private static byte JobFor(SimWorld w, int i, int j, bool scan, out UnitHandle work, out BuilderMode mode)
    {
        var u = w.Units;
        work = UnitHandle.None;
        mode = BuilderMode.None;
        if (j == i || !u.IsActive(j) || (u.Flags[j] & UnitFlags.Carried) != 0 || !w.IsAlly(u.Army[i], u.Army[j])) return JobNone;
        var jbp = w.BpOf(j);
        if (!u.IsComplete(j))
        {
            if (!jbp.IsStructure) return JobNone; // a unit inside a factory is assisted through its factory
            work = u.HandleOf(j);
            mode = BuilderMode.Build;
            return JobAssist;
        }
        bool held = (u.Flags[j] & (UnitFlags.Paused | UnitFlags.Stunned)) != 0;
        if (u.Upgrade[j].Active)
        {
            if (held) return JobNone;
            work = u.HandleOf(j);
            mode = BuilderMode.Upgrade;
            return JobAssist;
        }
        float max = Combat.Veterancy.MaxHealth(w, j);
        if (u.Health[j] < (scan ? max * EngineerPatrol.RepairBelowFraction : max))
        {
            if ((OrderSystem.LayerOf(w, j) & (LayerMask.Air | LayerMask.Orbital)) != 0) return JobNone; // out of reach
            work = u.HandleOf(j);
            mode = BuilderMode.Repair;
            return JobRepair;
        }
        if (held || jbp.IsStation) return JobNone; // a station's own work is found by itself: no chains of stations
        var built = jbp.Has(UnitCategory.Factory) ? u.Factory[j].Current
            : jbp.IsStructure && u.Builder[j].Mode == BuilderMode.Build ? u.Builder[j].Target // e.g. a satellite center
            : UnitHandle.None;
        if (!u.IsActive(built) || u.IsComplete(built.Index)) return JobNone;
        work = built;
        mode = BuilderMode.Assist;
        return JobAssist;
    }

    /// <summary>Picks the automatic job: repair &gt; assist &gt; reclaim, the nearest of each (ties: lowest index).
    /// Independent of the query order.</summary>
    private static bool Scan(SimWorld w, StationState s, int i, UnitBlueprint bp)
    {
        var u = w.Units;
        var pos = u.Pos[i];
        float radius = bp.Station!.Radius;
        int best = -1;
        byte bestJob = JobNone;
        float bestD = float.MaxValue;
        var tmp = _tmp;
        tmp.Clear();
        w.Grid.QueryRadius(u, pos, radius + QueryPad, tmp);
        foreach (int j in tmp)
        {
            byte job = JobFor(w, i, j, scan: true, out _, out _);
            if (job == JobNone) continue;
            float d = DMath.Distance(pos, u.Pos[j]) - ConstructionSystem.HalfSize(w.BpOf(j));
            if (d > radius) continue;
            if (best < 0 || job < bestJob || (job == bestJob && (d < bestD || (d == bestD && j < best))))
            {
                best = j;
                bestJob = job;
                bestD = d;
            }
        }
        tmp.Clear();
        if (best >= 0)
        {
            s.Job[i] = bestJob;
            s.Target[i] = u.HandleOf(best);
            return true;
        }
        int p = w.Props.FindNearest(pos, radius);
        if (p < 0) return false;
        // Nobody ordered this reclaim: a prop is never poured into full storage (a Reclaim order still does it).
        var eco = w.Armies[u.Army[i]].Eco;
        bool room = (w.Props.Mass[p] > 0 && eco.Mass < eco.MassMax) || (w.Props.Energy[p] > 0 && eco.Energy < eco.EnergyMax);
        if (!room) return false;
        s.Job[i] = JobReclaim;
        s.Target[i] = w.Props.HandleOf(p);
        return true;
    }

    /// <summary>The point station i works on this tick (for the client's beams and drones). False = idle.</summary>
    internal static bool WorkPoint(SimWorld w, StationState s, int i, out Vector3 point)
    {
        var u = w.Units;
        point = default;
        ref readonly var b = ref u.Builder[i];
        if (b.Mode == BuilderMode.None) return false;
        if (u.IsActive(b.Target))
        {
            int t = b.Target.Index;
            point = DMath.To3(u.Pos[t], u.Elevation[t] + w.BpOf(t).Visual.Size.Y * 0.5f);
            return true;
        }
        if (b.Mode != BuilderMode.Reclaim) return false;
        // Reclaiming a prop: the automatic job's, or the Reclaim order's.
        var prop = s.Job[i] == JobReclaim ? s.Target[i] : UnitHandle.None;
        var q = u.Orders[i];
        if (prop.IsNone && !q.IsEmpty && q.Current.Type == OrderType.Reclaim) prop = q.Current.Spawned;
        if (!w.Props.IsActive(prop)) return false;
        var pp = w.Props.Pos[prop.Index];
        point = DMath.To3(pp, w.Terrain.GetHeight(pp) + 0.3f);
        return true;
    }
}
