using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// Factory build queues (SEQUENTIAL, runs right after ConstructionSystem). The front of
/// <see cref="FactoryState.Queue"/> is built inside the factory as an UnderConstruction unit (it can't move or
/// shoot), progressing with the factory's BuildRate × economy efficiency (via <see cref="ConstructionSystem.Work"/>,
/// so assisting engineers add their build power). When complete the unit drives out of the factory to the exit
/// (<see cref="FactoryExitMotion"/>; aircraft take off) and receives a copy of the factory's own order queue (rally
/// orders), or a short move out of the exit. With Repeat on, the
/// finished item is re-appended to the queue. A destroyed factory kills its unfinished unit.
/// </summary>
public static class FactorySystem
{
    public const int MaxQueueLength = 500;
    /// <summary>Distance beyond the exit that units without rally orders drive to.</summary>
    public const float ExitMoveDistance = 4f;
    /// <summary>Largest parked-unit radius looked for on an exit lane (ParkedOnLane).</summary>
    private const float ParkedQueryRadius = 4f;

    public static void InitUnit(SimWorld w, int i, UnitBlueprint bp)
    {
        if (bp.Has(UnitCategory.Factory)) w.Units.Factory[i].Queue ??= new List<int>();
    }

    public static void OnUnitDeath(SimWorld w, int i, UnitBlueprint bp)
    {
        if (!bp.Has(UnitCategory.Factory)) return;
        var u = w.Units;
        var cur = u.Factory[i].Current;
        if (u.IsActive(cur) && !u.IsComplete(cur.Index)) w.KillUnit(cur.Index, UnitHandle.None);
        u.Factory[i].Current = UnitHandle.None;
    }

    public static void Enqueue(SimWorld w, FactoryEnqueueCommand c)
    {
        if ((uint)c.BlueprintIndex >= (uint)w.Blueprints.Count || c.Count <= 0 || !Rules.Restrictions.Check(w, c.BlueprintIndex)) return;
        int count = Math.Min(c.Count, MaxQueueLength);
        foreach (var h in c.Factories)
        {
            if (!CommandSystem.Owns(w, c.Army, h)) continue;
            var bp = w.BpOf(h.Index);
            if (!bp.Has(UnitCategory.Factory) || Array.IndexOf(bp.BuildIndices, c.BlueprintIndex) < 0) continue;
            var q = w.Units.Factory[h.Index].Queue ??= new List<int>();
            for (int n = 0; n < count && q.Count < MaxQueueLength; n++) q.Add(c.BlueprintIndex);
        }
    }

    /// <summary>(M6) The factory that factory <paramref name="f"/> assists: the first Guard order of its own order queue
    /// on another complete factory of its army, -1 = none. SC1 / FAF: the assisting factory builds its own copy of that
    /// factory's current item each time it is idle (<see cref="CopyAssisted"/>) and its units take that factory's rally
    /// orders (Release). No saved field: the link is the order itself.</summary>
    public static int AssistedFactory(SimWorld w, int f)
    {
        var u = w.Units;
        foreach (var o in u.Orders[f].AsSpan())
            if (IsAssistLink(w, f, o)) return o.Target.Index;
        return -1;
    }

    private static bool IsAssistLink(SimWorld w, int f, in Order o)
    {
        if (o.Type != OrderType.Guard) return false;
        var u = w.Units;
        int m = o.Target.Index;
        return m != f && u.IsActive(o.Target) && u.IsComplete(m) && u.Army[m] == u.Army[f] && w.BpOf(m).Has(UnitCategory.Factory);
    }

    /// <summary>(M6) An idle factory that assists another one queues one copy of that factory's current item (else its
    /// queue front), if it can build it.</summary>
    private static void CopyAssisted(SimWorld w, int i, UnitBlueprint bp, ref FactoryState f)
    {
        var u = w.Units;
        if (u.Orders[i].IsEmpty) return;
        int m = AssistedFactory(w, i);
        if (m < 0) return;
        var mf = u.Factory[m];
        int b = !mf.Current.IsNone && u.IsActive(mf.Current) ? u.Bp[mf.Current.Index] : mf.Queue is { Count: > 0 } ? mf.Queue[0] : -1;
        if (b < 0 || Array.IndexOf(bp.BuildIndices, b) < 0 || !Rules.Restrictions.Check(w, b)) return;
        (f.Queue ??= new List<int>()).Add(b);
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FactoryAssistCopied);
    }

    /// <summary>(M6) Queue edits (<see cref="FactoryEditCommand"/>): insert at the front, move an entry, change the count
    /// of a run. The entry whose unit is being built stays first.</summary>
    public static void Edit(SimWorld w, FactoryEditCommand c)
    {
        if (c.Factories == null) return;
        foreach (var h in c.Factories)
        {
            if (!CommandSystem.Owns(w, c.Army, h)) continue;
            var bp = w.BpOf(h.Index);
            if (!bp.Has(UnitCategory.Factory)) continue;
            ref var fs = ref w.Units.Factory[h.Index];
            bool changed = c.Op switch
            {
                FactoryEdit.InsertFront => InsertFront(w, bp, ref fs, c.BlueprintIndex, c.Count),
                FactoryEdit.Move => MoveEntry(fs, c.Index, c.ToIndex),
                FactoryEdit.SetCount => SetCount(w, h.Index, ref fs, c.Index, c.Count),
                _ => false,
            };
            if (changed) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FactoryQueueEdited);
        }
    }

    /// <summary>Entries at the front that edits keep: the one whose unit is being built.</summary>
    private static int Fixed(in FactoryState fs) => fs.Current.IsNone ? 0 : 1;

    private static bool InsertFront(SimWorld w, UnitBlueprint bp, ref FactoryState fs, int b, int count)
    {
        if ((uint)b >= (uint)w.Blueprints.Count || count <= 0 || Array.IndexOf(bp.BuildIndices, b) < 0 || !Rules.Restrictions.Check(w, b)) return false;
        var q = fs.Queue ??= new List<int>();
        int at = Math.Min(Fixed(fs), q.Count);
        int n = Math.Min(count, MaxQueueLength - q.Count);
        for (int k = 0; k < n; k++) q.Insert(at, b);
        return n > 0;
    }

    private static bool MoveEntry(in FactoryState fs, int from, int to)
    {
        var q = fs.Queue;
        int keep = Fixed(fs);
        if (q == null || from < keep || from >= q.Count) return false;
        to = Math.Clamp(to, keep, q.Count - 1);
        if (to == from) return false;
        int b = q[from];
        q.RemoveAt(from);
        q.Insert(to, b);
        return true;
    }

    private static bool SetCount(SimWorld w, int f, ref FactoryState fs, int index, int count)
    {
        var q = fs.Queue;
        if (q == null || (uint)index >= (uint)q.Count || count < 0) return false;
        int b = q[index], start = index, end = index + 1;
        while (start > 0 && q[start - 1] == b) start--;
        while (end < q.Count && q[end] == b) end++;
        int len = end - start;
        count = Math.Min(count, len + MaxQueueLength - q.Count);
        if (count == len) return false;
        for (int k = len; k < count; k++) q.Insert(end, b);
        for (int k = end - 1; k >= start && len > count; k--, len--)
        {
            if (k == 0 && !fs.Current.IsNone) CancelCurrent(w, f); // the unit being built goes last
            q.RemoveAt(k);
        }
        return true;
    }

    /// <summary>Removes up to Count entries of the blueprint from the back of each queue. Removing the entry
    /// being built cancels it and refunds what was spent.</summary>
    public static void Dequeue(SimWorld w, FactoryDequeueCommand c)
    {
        int count = Math.Max(1, c.Count);
        foreach (var h in c.Factories)
        {
            if (!CommandSystem.Owns(w, c.Army, h)) continue;
            var q = w.Units.Factory[h.Index].Queue;
            if (q == null) continue;
            int removed = 0;
            for (int k = q.Count - 1; k >= 0 && removed < count; k--)
            {
                if (q[k] != c.BlueprintIndex) continue;
                if (k == 0) CancelCurrent(w, h.Index);
                q.RemoveAt(k);
                removed++;
            }
        }
    }

    private static void CancelCurrent(SimWorld w, int f)
    {
        var u = w.Units;
        ref var fs = ref u.Factory[f];
        var cur = fs.Current;
        fs.Current = UnitHandle.None;
        ConstructionSystem.StopBuilder(w, f);
        if (!u.IsActive(cur) || u.IsComplete(cur.Index)) return;
        var cbp = w.BpOf(cur.Index);
        var eco = w.Armies[u.Army[f]].Eco;
        float frac = u.BuildFraction[cur.Index];
        eco.Mass = MathF.Min(eco.MassMax, eco.Mass + cbp.Economy.BuildCostMass * frac);
        eco.Energy = MathF.Min(eco.EnergyMax, eco.Energy + cbp.Economy.BuildCostEnergy * frac);
        ConstructionSystem.RemoveUnitSilently(w, cur.Index);
    }

    public static void Run(SimWorld w)
    {
        var u = w.Units;
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i)) continue;
            var bp = w.BpOf(i);
            if (!bp.Has(UnitCategory.Factory)) continue;
            ref var e = ref u.Econ[i];
            e.MassRequest = 0;
            e.EnergyRequest = 0;
            ref var f = ref u.Factory[i];
            if (!u.IsComplete(i) || (u.Flags[i] & (UnitFlags.Paused | UnitFlags.Stunned)) != 0)
            {
                ConstructionSystem.Idle(w, i);
                continue;
            }

            if (!f.Current.IsNone)
            {
                if (!u.IsActive(f.Current))
                {
                    f.Current = UnitHandle.None; // destroyed inside the factory: the queue front is restarted
                }
                else if (u.IsComplete(f.Current.Index))
                {
                    Release(w, i, bp, f.Current.Index);
                    f.Current = UnitHandle.None;
                    if (f.Queue is { Count: > 0 })
                    {
                        int done = f.Queue[0];
                        f.Queue.RemoveAt(0);
                        if (f.Repeat) f.Queue.Add(done);
                    }
                }
            }

            // In-place upgrade: production pauses (queue and the unit inside are kept) while the factory upgrades.
            if (u.Upgrade[i].Active) { UpgradeSystem.WorkOnSelf(w, i); continue; }

            if (f.Current.IsNone && f.Queue is not { Count: > 0 }) CopyAssisted(w, i, bp, ref f); // (M6) factory assist
            if (f.Current.IsNone && f.Queue is { Count: > 0 }) StartNext(w, i, bp, ref f);

            // A dived Atlantis whose hold is full waits (TransportSystem.WaitsForRoom): finished aircraft go aboard.
            // A mobile factory on the seabed (Megalith) holds a land-only unit until it walks ashore (MobileFactoryRelease).
            if (!f.Current.IsNone && !Transport.TransportSystem.WaitsForRoom(w, i, bp, f.Current.Index)
                && !Experimental.MobileFactoryRelease.WaitsForLand(w, i, bp, f.Current.Index))
                ConstructionSystem.Work(w, i, f.Current, BuilderMode.Build);
            else ConstructionSystem.Idle(w, i);
        }
    }

    private static void StartNext(SimWorld w, int i, UnitBlueprint bp, ref FactoryState f)
    {
        var u = w.Units;
        int b = f.Queue![0];
        if ((uint)b >= (uint)w.Blueprints.Count || Array.IndexOf(bp.BuildIndices, b) < 0 || !Rules.Restrictions.Check(w, b))
        {
            f.Queue.RemoveAt(0);
            return;
        }
        int army = u.Army[i];
        var a = w.Armies[army];
        if (a.UnitCount >= a.UnitCap) return; // wait for room
        var h = w.SpawnUnit(b, army, u.Pos[i], u.Heading[i], complete: false);
        if (h.IsNone) return;
        f.Current = h;
        var ubp = w.Blueprints[b];
        w.Events.Effects.Add(new EffectEvent
        {
            Kind = EffectKind.BuildStarted,
            Pos = DMath.To3(u.Pos[h.Index], u.Elevation[h.Index]),
            Size = MathF.Max(ubp.Visual.Size.X, ubp.Visual.Size.Z),
            Army = army,
            BlueprintIndex = b,
        });
    }

    /// <summary>Moves a finished unit to the factory exit and gives it the rally orders.</summary>
    private static void Release(SimWorld w, int f, UnitBlueprint fbp, int unit)
    {
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FactoryReleased);
        var u = w.Units;
        var ubp = w.BpOf(unit);
        var layer = ubp.Movement.Layer;
        // Mobile factories (Fatboy) let units out at the back and don't hand their own move orders over as rally.
        float half = fbp.IsMobile ? fbp.Visual.Size.Z * 0.5f : ConstructionSystem.HalfSize(fbp);
        float dist = half + ubp.Radius + 0.3f;
        float heading = u.Heading[f] + (fbp.IsMobile ? DMath.Pi : 0f);
        var exit = u.Pos[f] + DMath.Dir(heading) * dist;
        if (layer != MotionLayer.Air)
        {
            // Front exit first; if blocked try the sides and the back. A side with a unit parked on its exit lane is
            // only used when every open side has one (units parked in front of the factory don't get rammed).
            bool found = false, parkedFallback = false;
            Vector2 fallbackExit = default;
            float fallbackHeading = 0;
            List<int>? near = null;
            for (int side = 0; side < 4; side++)
            {
                float h = heading + side switch { 0 => 0f, 1 => DMath.Pi * 0.5f, 2 => -DMath.Pi * 0.5f, _ => DMath.Pi };
                var p = w.Terrain.Clamp(u.Pos[f] + DMath.Dir(h) * dist);
                int cx = (int)MathF.Floor(p.X), cz = (int)MathF.Floor(p.Y);
                if (!w.Terrain.CanTraverse(layer, cx, cz) || w.Occupancy.IsBlocked(cx, cz)) continue;
                if (ParkedOnLane(w, f, unit, ubp, p, DMath.Dir(h), ref near))
                {
                    if (!parkedFallback) { parkedFallback = true; fallbackExit = p; fallbackHeading = h; }
                    continue;
                }
                exit = p;
                heading = h;
                found = true;
                break;
            }
            if (!found && parkedFallback)
            {
                exit = fallbackExit;
                heading = fallbackHeading;
            }
        }
        exit = w.Terrain.Clamp(exit);
        // The unit starts where it was built (factory center) and drives out to the exit (FactoryExitMotion);
        // aircraft take off from the pad. A moving mobile factory (Fatboy) drops it straight at its back.
        var start = fbp.IsMobile ? exit : FactoryExitMotion.Start(w, f);
        u.Pos[unit] = start;
        u.Heading[unit] = heading;
        u.Elevation[unit] = layer switch
        {
            MotionLayer.Air => w.Terrain.GetSurfaceHeight(start),
            MotionLayer.Land or MotionLayer.Amphibious => w.Terrain.GetHeight(start),
            MotionLayer.Sub => (u.Flags[unit] & UnitFlags.Surfaced) != 0 ? w.Terrain.WaterLevel : w.Terrain.WaterLevel - Naval.NavalMotion.SubDepth,
            _ => w.Terrain.GetSurfaceHeight(start),
        };
        if (layer != MotionLayer.Air && start != exit)
        {
            ref var mv = ref u.Move[unit];
            mv.FactoryExit = exit;
            mv.LeaveTime = FactoryExitMotion.MaxLeaveTime;
        }

        var q = u.Orders[unit];
        q.Clear();
        // Mobile factories (Atlantis): their own orders are movement orders, not rally points.
        // (M6) A factory assisting another one gives its units that factory's rally orders; an assist link is no rally order.
        int src = fbp.IsMobile ? -1 : AssistedFactory(w, f) is var m and >= 0 ? m : f;
        var rally = src < 0 ? ReadOnlySpan<Order>.Empty : u.Orders[src].AsSpan();
        foreach (var o in rally)
        {
            if (IsAssistLink(w, src, o)) continue;
            var c = o;
            c.State = 0;
            c.Spawned = UnitHandle.None;
            q.Enqueue(c);
        }
        if (q.IsEmpty)
        {
            // Spread units sideways a little so they don't pile up on one spot.
            var dir = DMath.Dir(heading);
            var side = new Vector2(-dir.Y, dir.X);
            float jitter = w.RandomFor(unit, 0xFAC).Range(-2.5f, 2.5f);
            q.Enqueue(Order.MoveTo(w.Terrain.Clamp(exit + dir * ExitMoveDistance + side * jitter)));
        }
        Transport.TransportSystem.DockFinished(w, f, fbp, unit); // dived Atlantis: aboard until it surfaces
    }

    /// <summary>True if a parked (no move goal) surface unit stands on the exit lane of a side: at exit point
    /// <paramref name="p"/> or <see cref="ExitMoveDistance"/> further out along <paramref name="dir"/>. Reads the
    /// spatial grid of this tick. SEQUENTIAL.</summary>
    private static bool ParkedOnLane(SimWorld w, int f, int unit, UnitBlueprint ubp, Vector2 p, Vector2 dir, ref List<int>? near)
    {
        var u = w.Units;
        near ??= new List<int>(8);
        for (int k = 0; k < 2; k++)
        {
            var c = p + dir * (k * ExitMoveDistance);
            near.Clear();
            w.Grid.QueryRadius(u, c, ubp.Radius + ParkedQueryRadius, near);
            foreach (int j in near)
            {
                if (j == unit || j == f || !u.IsActive(j) || u.Move[j].HasGoal) continue;
                var jbp = w.BpOf(j);
                if (!jbp.IsMobile || jbp.Movement.Layer == MotionLayer.Air) continue;
                float r = ubp.Radius + jbp.Radius + 0.3f;
                if (DMath.DistanceSquared(u.Pos[j], c) < r * r) return true;
            }
        }
        return false;
    }
}
