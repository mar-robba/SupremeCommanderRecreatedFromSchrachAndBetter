using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
using Rts.Sim.World;
using static Rts.Sim.Tests.EconomyTestUtil;

namespace Rts.Sim.Tests;

/// <summary>(M6) Area commands (Orders/AreaCommands): one command expanded at apply time into ordinary orders, sorted by
/// (group, distance, index) and split among the units that can carry them out.</summary>
public class AreaOrderTests
{
    private sealed record Scene(Simulation Sim, SimWorld W, Vector2 Center);

    /// <summary>A skirmish without map props, the area 20 units from army 0's commander toward the map center.</summary>
    private static Scene Setup()
    {
        var sim = TestUtil.NewSkirmish(seed: 5);
        var w = sim.World;
        TestWorld.ClearMapProps(w);
        var c = CommanderPos(w);
        var dir = Vector2.Normalize(new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f - c);
        w.Armies[0].Eco.Mass = 0;
        w.Armies[0].Eco.Energy = w.Armies[0].Eco.EnergyMax;
        return new Scene(sim, w, c + dir * 20f);
    }

    private static List<Order> Orders(SimWorld w, UnitHandle h) => w.Units.Orders[h.Index].AsSpan().ToArray().ToList();

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"not within {maxTicks} ticks: {what}");
    }

    [Fact]
    public void AreaReclaimTakesWrecksThenTreesSplitAmongEngineers()
    {
        var s = Setup();
        var w = s.W;
        var a = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center + new Vector2(-6, -6));
        var b = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center + new Vector2(-6, -4));
        int near = w.Props.Spawn(s.Center + new Vector2(2, 0), 0, Bp("uef_t1_tank"), 1f, 20f, 0f);
        int far = w.Props.Spawn(s.Center + new Vector2(0, 6), 0, Bp("uef_t1_tank"), 1f, 20f, 0f);
        int tree = w.Props.SpawnNature(PropKind.Tree, s.Center + new Vector2(1, 0), 0, 0, 0.5f, 0f, 5f);
        int outside = w.Props.Spawn(s.Center + new Vector2(14, 0), 0, Bp("uef_t1_tank"), 1f, 20f, 0f);
        s.Sim.Step([new AreaOrderCommand(0, [b, a], OrderType.Reclaim, s.Center, 10f, false)]);

        // Sorted: wrecks (near, far), then the tree; target k goes to engineer k % 2 first (a = lower slot).
        var oa = Orders(w, a);
        var ob = Orders(w, b);
        Assert.All(oa.Concat(ob), o => Assert.Equal(OrderType.Reclaim, o.Type));
        int lo = Math.Min(a.Index, b.Index);
        var first = a.Index == lo ? oa : ob;
        var second = a.Index == lo ? ob : oa;
        Assert.Equal(new[] { near, tree, far }, first.Select(o => o.Spawned.Index));
        Assert.Equal(new[] { far, near, tree }, second.Select(o => o.Spawned.Index));
        Assert.DoesNotContain(outside, first.Concat(second).Select(o => o.Spawned.Index));

        var nearH = w.Props.HandleOf(near);
        var farH = w.Props.HandleOf(far);
        var treeH = w.Props.HandleOf(tree);
        RunUntil(s.Sim, () => !w.Props.IsActive(nearH) && !w.Props.IsActive(farH) && !w.Props.IsActive(treeH), 900, "reclaim the area");
        Assert.True(w.Props.IsActive(w.Props.HandleOf(outside)));
        RunUntil(s.Sim, () => w.Units.Orders[a.Index].IsEmpty && w.Units.Orders[b.Index].IsEmpty, 100, "both engineers idle");
    }

    [Fact]
    public void MassOnlyReclaimSkipsPropsWithoutMass()
    {
        var s = Setup();
        var w = s.W;
        var e = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center + new Vector2(-6, 0));
        int wreck = w.Props.Spawn(s.Center + new Vector2(3, 0), 0, Bp("uef_t1_tank"), 1f, 20f, 0f);
        w.Props.SpawnNature(PropKind.Tree, s.Center + new Vector2(1, 0), 0, 0, 0.5f, 0f, 5f);
        s.Sim.Step([new AreaOrderCommand(0, [e], OrderType.Reclaim, s.Center, 10f, false, MassOnly: true)]);
        var o = Assert.Single(Orders(w, e));
        Assert.Equal(wreck, o.Spawned.Index);
    }

    [Fact]
    public void AreaRepairQueuesDamagedAlliesNearestFirstAndHealsThem()
    {
        var s = Setup();
        var w = s.W;
        var e = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center + new Vector2(-8, 0));
        var t1 = TestUtil.Spawn(s.Sim, "uef_t1_tank", 0, s.Center + new Vector2(5, 0));
        var t2 = TestUtil.Spawn(s.Sim, "uef_t1_tank", 0, s.Center + new Vector2(0, 2));
        var whole = TestUtil.Spawn(s.Sim, "uef_t1_tank", 0, s.Center + new Vector2(0, -3));
        var away = TestUtil.Spawn(s.Sim, "uef_t1_tank", 0, s.Center + new Vector2(30, 0));
        foreach (var h in new[] { t1, t2, away }) w.Units.Health[h.Index] *= 0.5f;
        s.Sim.Step(); // the unit grid holds units from the tick after their spawn
        s.Sim.Step([new AreaOrderCommand(0, [e], OrderType.Repair, s.Center, 8f, false)]);
        var orders = Orders(w, e);
        Assert.All(orders, o => Assert.Equal(OrderType.Repair, o.Type));
        Assert.Equal(new[] { t2, t1 }, orders.Select(o => o.Target));
        RunUntil(s.Sim, () => w.Units.Orders[e.Index].IsEmpty, 1500, "repair both tanks");
        Assert.Equal(Combat.Veterancy.MaxHealth(w, t1.Index), w.Units.Health[t1.Index], 2);
        Assert.Equal(Combat.Veterancy.MaxHealth(w, t2.Index), w.Units.Health[t2.Index], 2);
        Assert.True(w.Units.Health[away.Index] < Combat.Veterancy.MaxHealth(w, away.Index) * 0.6f);
        _ = whole;
    }

    [Fact]
    public void AreaAssistFinishesUnfinishedStructures()
    {
        var s = Setup();
        var w = s.W;
        w.Armies[0].Eco.Mass = w.Armies[0].Eco.MassMax;
        var e = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center + new Vector2(-8, 0));
        var site = w.SpawnUnit(Bp("uef_t1_radar"), 0, s.Center, 0, complete: false);
        var done = TestUtil.Spawn(s.Sim, "uef_t1_radar", 0, s.Center + new Vector2(5, 5));
        s.Sim.Step();
        s.Sim.Step([new AreaOrderCommand(0, [e], OrderType.Guard, s.Center, 10f, false)]);
        var o = Assert.Single(Orders(w, e));
        Assert.Equal(OrderType.Repair, o.Type);
        Assert.Equal(site, o.Target);
        RunUntil(s.Sim, () => w.Units.IsComplete(site.Index), 2000, "finish the site");
        _ = done;
    }

    [Fact]
    public void AreaAttackGivesArmedUnitsVisibleEnemiesAndLeavesOthersAlone()
    {
        var s = Setup();
        var w = s.W;
        var tank = TestUtil.Spawn(s.Sim, "uef_t1_tank", 0, s.Center + new Vector2(-10, 0));
        var eng = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center + new Vector2(-10, 3));
        var e1 = TestUtil.Spawn(s.Sim, "uef_t1_tank", 1, s.Center + new Vector2(3, 0));
        var e2 = TestUtil.Spawn(s.Sim, "uef_t1_tank", 1, s.Center + new Vector2(-1, 0));
        s.Sim.Step([new IssueOrderCommand(0, [eng], Order.MoveTo(s.Center + new Vector2(-20, 3)), false)]);
        s.Sim.Step(); // intel sees the enemies
        s.Sim.Step([new AreaOrderCommand(0, [tank, eng], OrderType.Attack, s.Center, 6f, false)]);
        var orders = Orders(w, tank);
        Assert.All(orders, o => Assert.Equal(OrderType.Attack, o.Type));
        Assert.Equal(new[] { e2, e1 }, orders.Select(o => o.Target));
        Assert.Equal(OrderType.Move, Assert.Single(Orders(w, eng)).Type); // cannot attack: keeps its own order
    }

    [Fact]
    public void AreaCaptureQueuesEnemiesTheBuilderMayCapture()
    {
        var s = Setup();
        var w = s.W;
        var com = w.Armies[0].Commander;
        var enemy = TestUtil.Spawn(s.Sim, "uef_t1_tank", 1, CommanderPos(w) + new Vector2(6, 0));
        s.Sim.Step();
        var center = CommanderPos(w) + new Vector2(6, 0);
        s.Sim.Step([new AreaOrderCommand(0, [com], OrderType.Capture, center, 4f, false)]);
        var o = Assert.Single(Orders(w, com));
        Assert.Equal(OrderType.Capture, o.Type);
        Assert.Equal(enemy, o.Target);
    }

    [Fact]
    public void MalformedAreaCommandIsDropped()
    {
        var s = Setup();
        Assert.False(CommandValidation.IsWellFormed(s.W, new AreaOrderCommand(0, [], OrderType.Reclaim, s.Center, float.NaN, false)));
        Assert.False(CommandValidation.IsWellFormed(s.W, new AreaOrderCommand(0, [], (OrderType)200, s.Center, 5f, false)));
        Assert.False(CommandValidation.IsWellFormed(s.W, new AreaOrderCommand(0, null!, OrderType.Reclaim, s.Center, 5f, false)));
        // A type that has no area form does nothing.
        var e = TestUtil.Spawn(s.Sim, "uef_t1_engineer", 0, s.Center);
        s.Sim.Step([new AreaOrderCommand(0, [e], OrderType.Move, s.Center, 5f, false)]);
        Assert.True(s.W.Units.Orders[e.Index].IsEmpty);
    }

    [Fact]
    public void ReplayRecreatesAnAreaReclaim()
    {
        var settings = new SkirmishSettings { Seed = 5, MapSize = 256, Players = 2, AiPlayers = new bool[2] };
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, settings);
        var info = GameInfo.ForSkirmish(settings, sim, 0, false);
        var rec = new ReplayRecorder();
        var runner = new SimRunner(sim) { Hooks = rec };
        var c = CommanderPos(sim.World);
        var eng = TestUtil.Spawn(sim, "uef_t1_engineer", 0, c + new Vector2(4, 4));
        sim.World.Props.Spawn(c + new Vector2(10, 8), 0, Bp("uef_t1_tank"), 1f, 20f, 0f);
        while (sim.World.Tick < 120)
        {
            if (sim.World.Tick == 3) runner.Enqueue(new AreaOrderCommand(0, [eng], OrderType.Reclaim, c + new Vector2(10, 8), 12f, false));
            runner.RunOneTick();
        }
        var player = SaveGame.OpenReplay(SaveGame.EncodeReplay(info, rec.Snapshot()), TestUtil.Db);
        Assert.True(player.RunToEnd(), $"desync at tick {player.DesyncTick}");
        Assert.Equal(sim.StateHash(), player.Sim.StateHash());
    }
}
