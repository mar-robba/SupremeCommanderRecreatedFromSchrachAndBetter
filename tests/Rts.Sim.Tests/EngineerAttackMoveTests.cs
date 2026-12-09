using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using static Rts.Sim.Tests.EconomyTestUtil;

namespace Rts.Sim.Tests;

/// <summary>(M6) Engineer attack-move (Economy/EngineerPatrol.ExecAttackMove): patrol jobs on the way, the order ends at
/// the destination.</summary>
public class EngineerAttackMoveTests
{
    [Fact]
    public void EngineerOnAttackMoveReclaimsAWreckOnTheWayAndStopsAtTheDestination()
    {
        var sim = TestUtil.NewSkirmish(seed: 5);
        var w = sim.World;
        TestWorld.ClearMapProps(w);
        var c = CommanderPos(w);
        var dir = Vector2.Normalize(new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f - c);
        var side = new Vector2(-dir.Y, dir.X);
        var start = c + dir * 10f;
        var end = c + dir * 40f;
        var e = TestUtil.Spawn(sim, "uef_t1_engineer", 0, start);
        w.Armies[0].Eco.Mass = 0;
        int wreck = w.Props.Spawn(Vector2.Lerp(start, end, 0.5f) + side * 6f, 0, Bp("uef_t1_tank"), 1f, 20f, 0f);
        var wreckH = w.Props.HandleOf(wreck);
        sim.Step([new IssueOrderCommand(0, [e], Order.AttackMoveTo(end), false)]);
        bool jobSeen = false;
        for (int t = 0; t < 900 && !w.Units.Orders[e.Index].IsEmpty; t++)
        {
            sim.Step();
            if (!w.Units.Orders[e.Index].IsEmpty && EngineerPatrol.HasJob(w.Units.Orders[e.Index].Current)) jobSeen = true;
        }
        Assert.True(jobSeen, "a job on the way");
        Assert.False(w.Props.IsActive(wreckH), "the wreck was reclaimed");
        Assert.True(w.Units.Orders[e.Index].IsEmpty, "the order ended");
        Assert.True(Vector2.Distance(w.Units.Pos[e.Index], end) < 4f, "stopped at the destination");
    }

    [Fact]
    public void TankOnAttackMoveIsUnchanged()
    {
        var sim = TestUtil.NewSkirmish(seed: 5);
        var w = sim.World;
        var c = CommanderPos(w);
        var t = TestUtil.Spawn(sim, "uef_t1_tank", 0, c + new Vector2(8, 0));
        sim.Step([new IssueOrderCommand(0, [t], Order.AttackMoveTo(c + new Vector2(30, 0)), false)]);
        for (int k = 0; k < 20; k++) sim.Step();
        Assert.False(EngineerPatrol.HasJob(w.Units.Orders[t.Index].Current));
    }
}
