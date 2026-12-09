using System.Numerics;
using Rts.Sim;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Testing;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(A3) Fuzz player, sim invariants and the command validation the fuzz campaign added (docs/architecture/testing.md).</summary>
public class FuzzTests
{
    private static Simulation Make(int seed = 42) => GameOptionsTests.Make(new GameOptions(), seed: seed);

    private static UnitHandle Commander(SimWorld w, int army = 0) => w.Armies[army].Commander;

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void ShortMixedFuzzRunIsClean()
    {
        var r = FuzzPlayer.Run(TestUtil.Db, seed: 3, ticks: 400, mode: FuzzMode.Mixed);
        Assert.Null(r.Failure);
        Assert.Equal(400, r.Ticks);
        Assert.True(r.SaveChecks >= 1 && r.ReplayHashes > 0 && r.InvariantChecks == 8, $"{r.SaveChecks} {r.ReplayHashes} {r.InvariantChecks}");
    }

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void ShortInvalidFuzzRunIsCleanAndDeterministic()
    {
        var a = FuzzPlayer.Run(TestUtil.Db, seed: 5, ticks: 250, mode: FuzzMode.Invalid);
        var b = FuzzPlayer.Run(TestUtil.Db, seed: 5, ticks: 250, mode: FuzzMode.Invalid);
        Assert.Null(a.Failure);
        Assert.Equal(a.Hash, b.Hash);
    }

    [Fact]
    public void FuzzPlayerCoversEveryCommandKind()
    {
        var sim = Make();
        var f = new FuzzPlayer(0, 11, FuzzMode.Mixed);
        var list = new List<Command>();
        f.Generate(sim.World, 3000, list);
        for (int k = 0; k < FuzzPlayer.Kinds; k++) Assert.True(f.Generated[k] > 0, FuzzPlayer.KindNames[k]);
        Assert.True(f.InvalidCount > 0);
    }

    // (M6) M5's two commands had names but no weight, so the fuzz player never sent them: every concrete command record
    // of the sim is a kind (the weights are checked against the names in FuzzPlayer's static constructor).
    [Fact]
    public void FuzzPlayerKindsAreEveryCommandRecord()
    {
        var records = typeof(Command).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(Command).IsAssignableFrom(t)).Select(t => t.Name).Order().ToArray();
        Assert.Equal(records, FuzzPlayer.KindNames.Order().ToArray());
    }

    [Fact]
    public void CheckDoesNotChangeTheStateAndFindsBrokenUnits()
    {
        var sim = Make();
        var w = sim.World;
        EconomyTestUtil.Ticks(sim, 60);
        ulong before = sim.StateHash();
        var inv = new SimInvariants(0);
        var ok = inv.Check(w);
        Assert.True(ok.Ok, ok.ToString());
        Assert.Equal(before, sim.StateHash());

        int c = Commander(w).Index;
        w.Units.Health[c] = Veterancy.MaxHealth(w, c) * 2;
        Assert.Contains(inv.Check(w).Failures, x => x.Name == "unit.health.max");
        w.Units.Pos[c] = new Vector2(float.NaN, 10);
        Assert.Contains(inv.Check(w).Failures, x => x.Name == "unit.position.finite");
    }

    // Regression (fuzz campaign): an IssueOrder with an undefined OrderType crashed in SimCoverage.OrderIssued.
    [Fact]
    public void OrderOfAnUndefinedTypeIsDropped()
    {
        var sim = Make();
        var w = sim.World;
        var o = Order.MoveTo(EconomyTestUtil.CommanderPos(w, 0) + new Vector2(5, 0));
        o.Type = (OrderType)250;
        sim.Step([new IssueOrderCommand(0, [Commander(w)], o, false)]);
        Assert.True(w.Units.Orders[Commander(w).Index].IsEmpty);
    }

    [Fact]
    public void CommandsWithNonFiniteNumbersAreDropped()
    {
        var sim = Make();
        var w = sim.World;
        float mass = w.Armies[1].Eco.Mass;
        sim.Step([
            new IssueOrderCommand(0, [Commander(w)], Order.MoveTo(new Vector2(float.NaN, 20)), false),
            new GiveResourcesCommand(0, 1, float.PositiveInfinity, 0),
        ]);
        Assert.True(w.Units.Orders[Commander(w).Index].IsEmpty);
        Assert.True(float.IsFinite(w.Armies[1].Eco.Mass) && w.Armies[1].Eco.Mass <= mass + 1000);
        Assert.True(new SimInvariants(0).Check(w).Ok);
    }

    // A handle with a generation not born yet would alias another unit once the slot is reused.
    [Fact]
    public void OrderWithAFutureHandleIsDropped()
    {
        var sim = Make();
        var w = sim.World;
        var enemy = Commander(w, 1);
        var future = new UnitHandle(enemy.Index, enemy.Generation + 1);
        sim.Step([new IssueOrderCommand(0, [Commander(w)], Order.AttackUnit(future), false)]);
        Assert.True(w.Units.Orders[Commander(w).Index].IsEmpty);
        sim.Step([new IssueOrderCommand(0, [Commander(w)], Order.AttackUnit(new UnitHandle(w.Units.Capacity + 5, 0)), false)]);
        Assert.True(w.Units.Orders[Commander(w).Index].IsEmpty);
    }

    // Campaign 3, seed 8: a path request on a layer / size with no region at all (a nav graph of 0 regions) threw in
    // NavGraph.Rebuild (EdgeStart was never allocated).
    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void PathOnALayerWithNoRegionDoesNotCrash()
    {
        var r = FuzzPlayer.Run(TestUtil.Db, seed: 8, ticks: 700, mode: FuzzMode.Mixed);
        Assert.False(r.Failure?.Contains("crash") ?? false, r.Failure);
    }

    // DebugSpawn (cheat tool) put units off the map, ships on land and structures on top of each other.
    [Fact]
    public void DebugSpawnStaysOnTheMapAndOnSpotsTheUnitCanTake()
    {
        var sim = GameOptionsTests.Make(new GameOptions { Cheats = true });
        var w = sim.World;
        Assert.True(w.CheatsEnabled);
        int tank = GameOptionsTests.Role(w, 0, FactionRoles.TankT1);
        int ship = Enumerable.Range(0, w.Blueprints.Count).First(b => w.Blueprints[b].IsMobile && w.Blueprints[b].Movement.Layer == MotionLayer.Water);
        EconomyTestUtil.Ticks(sim, 30); // the start's own spawns first
        int units = w.Units.AliveCount;
        sim.Step([new DebugSpawnCommand(0, tank, new Vector2(-1e6f, 1e30f), 1)]); // clamped to the map edge (or skipped)
        int afterTank = w.Units.AliveCount;
        Assert.True(afterTank <= units + 1);
        sim.Step([new DebugSpawnCommand(0, ship, EconomyTestUtil.CommanderPos(w, 0) + new Vector2(6, 6), 3)]); // on land: skipped
        Assert.Equal(afterTank, w.Units.AliveCount);
        // campaign 2: a naval factory spawned on land / shallow water built subs on cells subs cannot use
        int naval = Enumerable.Range(0, w.Blueprints.Count).First(b => w.Blueprints[b].IsStructure && w.Blueprints[b].HasAny(UnitCategory.Naval));
        sim.Step([new DebugSpawnCommand(0, naval, EconomyTestUtil.CommanderPos(w, 0) + new Vector2(-8, 8), 2)]); // on land: skipped
        Assert.Equal(afterTank, w.Units.AliveCount);
        var report = new SimInvariants(0).Check(w);
        Assert.True(report.Ok, report.ToString());
    }
}
