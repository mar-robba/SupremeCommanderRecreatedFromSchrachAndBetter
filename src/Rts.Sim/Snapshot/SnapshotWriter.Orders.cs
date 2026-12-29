using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public static partial class SnapshotWriter
{
    /// <summary>Unit i's orders (none for an enemy of the view army) into <c>s.Orders</c>, range in <paramref name="v"/>.</summary>
    private static void WriteOrders(SimWorld w, SimSnapshot s, ref UnitView v, int i, byte[]? view, int viewArmy)
    {
        var u = w.Units;
        var orders = view != null && w.IsEnemy(viewArmy, u.Army[i]) ? default : u.Orders[i].AsSpan();
        v.OrderStart = s.OrderCount;
        v.OrderCount = Math.Min(orders.Length, 32);
        v.OrdersQueued = orders.Length;
        Ensure(ref s.Orders, s.OrderCount + v.OrderCount);
        for (int o = 0; o < v.OrderCount; o++)
        {
            var dest = orders[o].Type is OrderType.Attack or OrderType.Guard or OrderType.Repair or OrderType.Reclaim or OrderType.Load or OrderType.Dock
                       && u.IsActive(orders[o].Target)
                ? u.Pos[orders[o].Target.Index]
                : orders[o].Destination;
            // Fog of war: don't reveal where an unseen target is (the order line ends at the unit).
            if (view != null && u.IsActive(orders[o].Target) && !w.Intel.IsVisible(viewArmy, orders[o].Target.Index)) dest = u.Pos[i];
            s.Orders[s.OrderCount++] = new OrderView
            {
                Type = orders[o].Type,
                Pos = DMath.To3(dest, w.Terrain.GetSurfaceHeight(dest)),
                BlueprintIndex = orders[o].BlueprintIndex,
                Point = orders[o].Pos, Aux = orders[o].Aux, // (7b)
            };
        }
    }

    /// <summary>Unit i's factory queue (none for an enemy of the view army) into <c>s.FactoryQueue</c>.</summary>
    private static void WriteFactoryQueue(SimWorld w, SimSnapshot s, ref UnitView v, int i, byte[]? view, int viewArmy)
    {
        var u = w.Units;
        var q = view != null && w.IsEnemy(viewArmy, u.Army[i]) ? null : u.Factory[i].Queue;
        v.QueueStart = s.FactoryQueueCount;
        v.QueueCount = q?.Count ?? 0;
        if (q != null && q.Count > 0)
        {
            Ensure(ref s.FactoryQueue, s.FactoryQueueCount + q.Count);
            foreach (int b in q) s.FactoryQueue[s.FactoryQueueCount++] = b;
        }
    }
}
