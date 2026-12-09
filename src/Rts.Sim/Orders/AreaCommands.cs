using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Orders;

/// <summary>
/// (M6) Area command (BAR / FAF area reclaim, repair, capture, assist, attack): every target inside the circle
/// <paramref name="Center"/> / <paramref name="Radius"/> becomes one ordinary order, expanded ONCE when the command is
/// applied (<see cref="AreaOrders.Apply"/>; targets that appear later are not added). <paramref name="Type"/>:
/// <see cref="OrderType.Reclaim"/> (wrecks first, then trees and rocks; <paramref name="MassOnly"/> = only props that
/// hold mass), <see cref="OrderType.Repair"/> (damaged allied units), <see cref="OrderType.Guard"/> (= assist: allied
/// unfinished structures, as Repair orders that finish them), <see cref="OrderType.Capture"/> (visible enemy units the
/// builder may capture), <see cref="OrderType.Attack"/> (visible enemy units the unit's weapons can hit); other types
/// are ignored. Queue=false replaces the units' orders (a unit that gets no order keeps its own).
/// </summary>
public sealed record AreaOrderCommand(int Army, UnitHandle[] Units, OrderType Type, Vector2 Center, float Radius,
    bool Queue, bool MassOnly = false) : Command(Army);

/// <summary>(M6) Expands <see cref="AreaOrderCommand"/> into ordinary orders (sequential, via CommandSystem).</summary>
public static class AreaOrders
{
    /// <summary>Largest area radius honoured (a larger one is clamped).</summary>
    public const float MaxRadius = 128f;

    public static bool IsAreaType(OrderType t) =>
        t is OrderType.Reclaim or OrderType.Repair or OrderType.Guard or OrderType.Capture or OrderType.Attack;

    /// <summary>One target: a unit slot or a prop slot, with its sort key.</summary>
    private readonly record struct Target(int Index, bool Prop, int Group, float Dist);

    public static void Apply(SimWorld w, AreaOrderCommand c)
    {
        if (!IsAreaType(c.Type) || !float.IsFinite(c.Radius) || c.Radius <= 0f
            || !float.IsFinite(c.Center.X) || !float.IsFinite(c.Center.Y)) return;
        float radius = MathF.Min(c.Radius, MaxRadius);
        var center = w.Terrain.Clamp(c.Center);

        // Units that can carry out this type (deduplicated, by slot index: deterministic).
        var doers = new List<int>(c.Units.Length);
        foreach (var h in c.Units)
            if (CommandSystem.Owns(w, c.Army, h) && !doers.Contains(h.Index) && CanDo(w.BpOf(h.Index), c.Type)) doers.Add(h.Index);
        if (doers.Count == 0) return;
        doers.Sort();

        var targets = Targets(w, c.Army, c.Type, center, radius, c.MassOnly);
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.AreaOrderExpanded);
        if (targets.Count == 0) return;
        Testing.SimCoverage.OrderIssued(w, c.Type == OrderType.Guard ? OrderType.Repair : c.Type);

        // Split: target k belongs to doer k % n. Each doer queues its own share first, then the others' targets (it
        // helps once its share is done; finished targets are skipped by the executing systems).
        int n = doers.Count;
        var mine = new List<Order>();
        for (int b = 0; b < n; b++)
        {
            int i = doers[b];
            mine.Clear();
            var q = w.Units.Orders[i];
            int room = OrderQueue.MaxOrders - (c.Queue ? q.Count : 0);
            for (int pass = 0; pass < 2 && mine.Count < room; pass++)
                for (int k = 0; k < targets.Count && mine.Count < room; k++)
                {
                    if ((k % n == b) != (pass == 0)) continue;
                    if (Accepts(w, i, c.Type, targets[k])) mine.Add(OrderFor(w, c.Type, targets[k]));
                }
            if (mine.Count == 0) continue;
            if (!c.Queue) CommandSystem.StopUnit(w, i);
            foreach (var o in mine) q.Enqueue(o);
        }
    }

    /// <summary>Who takes which area type: builders (mobile, build power) reclaim / repair / assist / capture; armed
    /// mobile units attack. Structures (factories, stations) take none.</summary>
    public static bool CanDo(UnitBlueprint bp, OrderType type)
    {
        if (bp.IsStructure) return false;
        return type == OrderType.Attack ? bp.Weapons.Length > 0 : bp.Economy.BuildRate > 0;
    }

    /// <summary>The targets inside the circle, sorted by (group, distance to the center, slot index).</summary>
    private static List<Target> Targets(SimWorld w, int army, OrderType type, Vector2 center, float radius, bool massOnly)
    {
        var list = new List<Target>();
        var tmp = new List<int>();
        if (type == OrderType.Reclaim)
        {
            var p = w.Props;
            p.QueryRadius(center, radius, tmp);
            foreach (int j in tmp)
            {
                if (!p.Alive[j]) continue;
                float d = DMath.Distance(p.Pos[j], center);
                if (d > radius || massOnly && p.Mass[j] <= 0f) continue;
                list.Add(new Target(j, true, p.Kind[j] == PropKind.Wreck ? 0 : 1, d));
            }
        }
        else
        {
            var u = w.Units;
            w.Grid.QueryRadius(u, center, radius, tmp);
            foreach (int j in tmp)
            {
                if (!u.IsActive(j) || (u.Flags[j] & UnitFlags.Carried) != 0) continue;
                float d = DMath.Distance(u.Pos[j], center);
                if (d > radius || !IsTarget(w, army, type, j)) continue;
                list.Add(new Target(j, false, 0, d));
            }
        }
        list.Sort(static (a, b) =>
        {
            int c = a.Group.CompareTo(b.Group);
            if (c != 0) return c;
            c = a.Dist.CompareTo(b.Dist);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        });
        return list;
    }

    private static bool IsTarget(SimWorld w, int army, OrderType type, int j)
    {
        var u = w.Units;
        bool ally = w.IsAlly(army, u.Army[j]);
        switch (type)
        {
            case OrderType.Repair:
                return ally && u.IsComplete(j) && u.Health[j] < Combat.Veterancy.MaxHealth(w, j)
                       && (OrderSystem.LayerOf(w, j) & (LayerMask.Air | LayerMask.Orbital)) == 0; // flying aircraft: not chased (as patrol)
            case OrderType.Guard:
                return ally && !u.IsComplete(j) && w.BpOf(j).IsStructure;
            case OrderType.Capture:
            case OrderType.Attack:
                return !ally && Combat.CombatState.CanSee(w, army, j);
            default:
                return false;
        }
    }

    /// <summary>Per-unit check: Capture needs this builder to be able to capture the target; Attack needs a weapon that
    /// can hit its layer; the unit never targets itself.</summary>
    private static bool Accepts(SimWorld w, int i, OrderType type, Target t)
    {
        if (t.Prop) return true;
        if (t.Index == i) return false;
        if (type == OrderType.Capture) return CaptureSystem.CanCapture(w, i, t.Index);
        if (type == OrderType.Attack)
        {
            foreach (var wbp in w.BpOf(i).Weapons)
                if (OrderSystem.CanTargetLayer(w, wbp, t.Index)) return true;
            return false;
        }
        return true;
    }

    private static Order OrderFor(SimWorld w, OrderType type, Target t)
    {
        if (t.Prop)
        {
            // Bound to this prop (ExecReclaim State 1), not "the nearest prop to Pos".
            var o = Order.ReclaimAt(UnitHandle.None, w.Props.Pos[t.Index]);
            o.Spawned = w.Props.HandleOf(t.Index);
            o.State = 1;
            return o;
        }
        var h = w.Units.HandleOf(t.Index);
        return type switch
        {
            OrderType.Capture => Order.CaptureUnit(h),
            OrderType.Attack => Order.AttackUnit(h),
            _ => Order.RepairUnit(h), // Repair, and Guard = assist an unfinished structure (a Repair order finishes a site)
        };
    }
}
