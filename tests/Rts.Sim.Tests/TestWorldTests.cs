using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Testing;

namespace Rts.Sim.Tests;

/// <summary>(A7) The test helper itself: role specs, terrain stamps, armies, grid spawns, RunUntil, event counters and
/// the save round-trip.</summary>
public class TestWorldTests
{
    [Fact]
    public void SpecsResolveByFactionRoleOrIdAndUnknownOnesThrow()
    {
        var db = TestWorld.Db;
        Assert.Equal(db.Factions.RoleBlueprint("cybran", FactionRoles.TankT1), TestWorld.Bp("cybran:tank_t1"));
        int uef = TestWorld.Bp("uef:tank_t1");
        Assert.Equal(uef, TestWorld.Bp(db[uef].Id));
        Assert.Throws<ArgumentException>(() => TestWorld.Bp("uef:no_such_role"));
        Assert.Throws<ArgumentException>(() => TestWorld.Bp("no_such_unit"));
    }

    [Fact]
    public void FlatWorldTakesStampsAndArmiesBeforeItIsBuilt()
    {
        var tw = TestWorld.Flat(64, height: 10f, waterLevel: 2f).Water(0, 0, 20, 64).Cliff(40, 0, 42, 64, 30f).Army("uef").Army("cybran");
        var t = tw.W.Terrain;
        Assert.True(t.GetHeight(new Vector2(10, 30)) < t.WaterLevel);
        Assert.True(t.GetHeight(new Vector2(41, 30)) > 25f);
        Assert.Equal(10f, t.GetHeight(new Vector2(30, 30)), 3);
        Assert.Equal(["uef", "cybran"], tw.W.Armies.Select(a => a.Faction));
        Assert.Throws<InvalidOperationException>(() => tw.Army("uef")); // already built
        Assert.Throws<InvalidOperationException>(() => TestWorld.Skirmish().Water(0, 0, 4, 4));
    }

    [Fact]
    public void SpawnPlacesAGridOfCompleteUnitsAndRunUntilCountsTicks()
    {
        var tw = TestWorld.Flat(64);
        var tanks = tw.Spawn("uef:tank_t1", 10, new Vector2(32, 32), army: 1);
        Assert.Equal(10, tanks.Length);
        Assert.Equal(10, tw.Alive(1, "uef:tank_t1"));
        Assert.Equal(10, tanks.Select(h => tw.W.Units.Pos[h.Index]).Distinct().Count());
        Assert.All(tanks, h => Assert.True(tw.W.Units.IsComplete(h.Index)));
        Assert.Equal(0, tw.Alive(0));
        Assert.Equal(5, tw.RunUntil(w => w.Tick >= 5, 100));
        Assert.Equal(-1, tw.RunUntil(_ => false, 10));
        Assert.Equal(15, tw.W.Tick);
    }

    [Fact]
    public void EventCountersAndSaveRoundTripOnASmallFight()
    {
        var tw = TestWorld.Flat(96).Army("uef").Army("cybran");
        var a = tw.Spawn("uef:tank_t1", 4, new Vector2(40, 48));
        tw.Spawn("cybran:tank_t1", 4, new Vector2(56, 48), army: 1);
        tw.AssertNotFired(CoverageEvent.FiredDirect);
        tw.Order(a, Order.AttackMoveTo(new Vector2(56, 48)));
        Assert.True(tw.RunUntil(_ => tw.Events(CoverageEvent.FiredDirect) > 0, 300) >= 0, "nobody fired");
        tw.AssertFired(CoverageEvent.FiredDirect).AssertSaveRoundTrip(60, every: 20);
    }
}
