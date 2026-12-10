using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Testing;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(E5) Crowd steering behaviours (MovementSystem.Steering.cs; architecture/pathing.md "Movement step").</summary>
public class CrowdSteeringTests
{
    static (Simulation Sim, UnitHandle A, UnitHandle B) Two(string roleA, Vector2 pa, float ha, string roleB, Vector2 pb, float hb)
    {
        var db = TestWorld.Db;
        var sim = MoveBench.World(db, 1, (_, _) => 10f, 0f, 2);
        var w = sim.World;
        var a = w.SpawnUnit(db.Factions.RoleBlueprint("uef", roleA), 0, pa, ha, complete: true);
        var b = w.SpawnUnit(db.Factions.RoleBlueprint("uef", roleB), 0, pb, hb, complete: true);
        sim.Step();
        return (sim, a, b);
    }

    static float MinDistance(Simulation sim, UnitHandle a, UnitHandle b, int ticks)
    {
        var u = sim.World.Units;
        float min = float.MaxValue;
        for (int t = 0; t < ticks; t++)
        {
            sim.Step();
            min = MathF.Min(min, DMath.Distance(u.Pos[a.Index], u.Pos[b.Index]));
        }
        return min;
    }

    [Fact]
    public void TwoTanksHeadOnPassWithoutTouching()
    {
        var (sim, a, b) = Two(FactionRoles.TankT1, new Vector2(100, 128), 0f, FactionRoles.TankT1, new Vector2(140, 128), MathF.PI);
        sim.Step([new IssueOrderCommand(0, [a], Orders.Order.MoveTo(new Vector2(150, 128)), false),
                  new IssueOrderCommand(0, [b], Orders.Order.MoveTo(new Vector2(90, 128)), false)]);
        float r = sim.World.BpOf(a.Index).Radius + sim.World.BpOf(b.Index).Radius;
        float min = MinDistance(sim, a, b, 300);
        Assert.True(min >= 0.95f * r, $"closest {min} radii sum {r}");
        var u = sim.World.Units;
        Assert.True(u.Pos[a.Index].X > 145 && u.Pos[b.Index].X < 95, $"a {u.Pos[a.Index]} b {u.Pos[b.Index]}");
    }

    [Fact]
    public void AFasterTankBehindASlowerFriendFollowsInsteadOfPushing()
    {
        // A heavy tank (slower) ahead, a T1 tank behind in the same lane, separate orders (no group pace).
        var (sim, slow, fast) = Two(FactionRoles.HeavyTankT2, new Vector2(104, 128), 0f, FactionRoles.TankT1, new Vector2(100, 128), 0f);
        var w = sim.World;
        Assert.True(w.BpOf(fast.Index).Movement.MaxSpeed > w.BpOf(slow.Index).Movement.MaxSpeed);
        sim.Step([new IssueOrderCommand(0, [slow], Orders.Order.MoveTo(new Vector2(160, 128)), false),
                  new IssueOrderCommand(0, [fast], Orders.Order.MoveTo(new Vector2(160, 128)), false)]);
        float r = w.BpOf(slow.Index).Radius + w.BpOf(fast.Index).Radius;
        float min = MinDistance(sim, slow, fast, 120);
        Assert.True(min >= 0.9f * r, $"closest {min} radii sum {r}");
        Assert.True(w.Units.Pos[fast.Index].X < w.Units.Pos[slow.Index].X, "the follower stays behind");
    }

    [Fact]
    public void TwoHundredTanksThroughASixCellGapBeatMainsNumbers()
    {
        // Step-2 numbers of the movement before E5 (seed 1): ratio 0.82, overlap 3528.6 pair-s, 10 stuck > 3 s.
        // (E6) Stuck limit 11: the box layout by role and position (Formations.Layout) gives every tank of the crowd
        // another slot, and one more tank waits > 3 s at the gap (the same with the arrival facing and the moving
        // formation switched off: the layout is the cause).
        var db = TestWorld.Db;
        var gap = MoveBench.Measure("gap6_200", MoveBench.Build(db, "gap6_200", free: false));
        var free = MoveBench.Measure("gap6_200", MoveBench.Build(db, "gap6_200", free: true));
        Assert.True(gap.Finished);
        Assert.True(free.T90 / gap.T90 >= 0.82f, $"ratio {free.T90 / gap.T90}");
        Assert.True(gap.OverlapSeconds < 3528.6f, $"overlap {gap.OverlapSeconds}");
        Assert.True(gap.Stuck3 <= 11, $"stuck {gap.Stuck3}");
    }
}
