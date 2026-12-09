using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.Testing;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M6) A factory guarding a factory builds its own copy of that factory's current item and sends its units
/// to that factory's rally points (SC1 / FAF); factory queue edits (FactoryEditCommand).</summary>
public class FactoryAssistTests
{
    private static (TestWorld Tw, UnitHandle A, UnitHandle B) Setup()
    {
        var tw = TestWorld.Flat(128).Army("uef").Army("uef");
        tw.Unit("uef_t3_power_generator", new Vector2(10, 10));
        tw.Unit("uef_commander", new Vector2(20, 100));
        var a = tw.Unit("uef_t1_land_factory", new Vector2(40, 40));
        var b = tw.Unit("uef_t1_land_factory", new Vector2(64, 40));
        tw.Run(1);
        var eco = tw.W.Armies[0].Eco;
        (eco.Mass, eco.Energy) = (eco.MassMax, eco.EnergyMax);
        return (tw, a, b);
    }

    private static int Bp(TestWorld tw, string id) => tw.W.Blueprints.IndexOf(id);

    [Fact]
    public void AGuardingFactoryCopiesTheCurrentItemAndUsesTheRallyOfTheOneItAssists()
    {
        var (tw, a, b) = Setup();
        var w = tw.W;
        var rally = new Vector2(40, 80);
        int eng = Bp(tw, "uef_t1_engineer");
        tw.Run(1,
            new IssueOrderCommand(0, [a], Order.MoveTo(rally), false),
            new IssueOrderCommand(0, [b], Order.GuardUnit(a), false),
            new FactoryEnqueueCommand(0, [a], eng, 1));
        tw.Run(1);
        Assert.Equal(a.Index, FactorySystem.AssistedFactory(w, b.Index));
        Assert.Equal([eng], w.Units.Factory[b.Index].Queue!);
        tw.AssertFired(CoverageEvent.FactoryAssistCopied);

        Assert.True(tw.RunUntil(_ => tw.UnitsOf(0, "uef_t1_engineer").Count(e => w.Units.IsComplete(e)) == 2, 900) >= 0, "both engineers built");
        foreach (int e in tw.UnitsOf(0, "uef_t1_engineer"))
        {
            var q = w.Units.Orders[e].AsSpan().ToArray();
            Assert.DoesNotContain(q, o => o.Type == OrderType.Guard); // the assist link is no rally order
            Assert.True(q.Length == 0 ? Vector2.Distance(w.Units.Pos[e], rally) < 4 : q[0].Type == OrderType.Move && q[0].Pos == rally,
                $"engineer {e} goes to A's rally point");
        }
        // A idle: B has nothing to copy.
        tw.Run(5);
        Assert.Empty(w.Units.Factory[b.Index].Queue!);
    }

    [Fact]
    public void QueueEditsInsertMoveAndChangeCounts()
    {
        var (tw, a, _) = Setup();
        var w = tw.W;
        int tank = Bp(tw, "uef_t1_tank"), eng = Bp(tw, "uef_t1_engineer");
        tw.Run(1, new FactoryEnqueueCommand(0, [a], tank, 2), new FactoryEnqueueCommand(0, [a], eng, 1));
        var q = w.Units.Factory[a.Index].Queue!;
        Assert.False(w.Units.Factory[a.Index].Current.IsNone); // the first tank is being built
        FactoryEditCommand Edit(FactoryEdit op, int index = 0, int to = 0, int bp = -1, int count = 0, int army = 0) =>
            new(army, [a], op, index, to, bp, count);

        tw.Run(1, Edit(FactoryEdit.InsertFront, bp: eng, count: 2));
        Assert.Equal([tank, eng, eng, tank, eng], q);
        tw.Run(1, Edit(FactoryEdit.Move, index: 4, to: 0)); // the unit being built stays first
        Assert.Equal([tank, eng, eng, eng, tank], q);
        tw.Run(1, Edit(FactoryEdit.SetCount, index: 2, count: 1));
        Assert.Equal([tank, eng, tank], q);
        tw.Run(1, Edit(FactoryEdit.SetCount, index: 1, count: 3, army: 1)); // not its factory
        Assert.Equal([tank, eng, tank], q);
        tw.Run(1, Edit(FactoryEdit.InsertFront, bp: Bp(tw, "uef_t2_tank"), count: 1)); // a T1 factory cannot build it
        Assert.Equal([tank, eng, tank], q);
        tw.AssertFired(CoverageEvent.FactoryQueueEdited, 3);

        // Count 0 on the front run cancels the unit being built (refund) and the next entry starts.
        var cur = w.Units.Factory[a.Index].Current;
        tw.Run(1, Edit(FactoryEdit.SetCount, index: 0, count: 0));
        Assert.False(w.Units.IsActive(cur));
        Assert.Equal([eng, tank], q);
    }

    [Fact]
    public void FactoryCommandsSurviveSaveAndLoad()
    {
        var (tw, a, b) = Setup();
        tw.Run(1,
            new IssueOrderCommand(0, [b], Order.GuardUnit(a), false),
            new FactoryEnqueueCommand(0, [a], Bp(tw, "uef_t1_engineer"), 2));
        tw.Run(2, new FactoryEditCommand(0, [a], FactoryEdit.InsertFront, 0, 0, Bp(tw, "uef_t1_tank"), 1));
        tw.AssertSaveRoundTrip(60, every: 20);
    }
}
