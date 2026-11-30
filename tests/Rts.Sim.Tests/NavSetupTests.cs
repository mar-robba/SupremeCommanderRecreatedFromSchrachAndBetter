using System.Numerics;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(E2) Nav data built at setup: no region graph is built mid-game (architecture/pathing.md).</summary>
public class NavSetupTests
{
    [Fact]
    public void SetupBuildsEveryGraphAUnitOfTheFactionsInPlayAsksFor()
    {
        // Every mobile blueprint of the factions in play (gateway SCUs, teleporting ACUs, experimentals, navies) is
        // spawned mid-game and ordered across the map: their solves find their graphs already built.
        var sim = TestUtil.NewSkirmish(seed: 7, mapSize: 256);
        var w = sim.World;
        sim.Step();
        Assert.Equal(0, w.Paths.Stats.MidGameGraphBuilds);
        var factions = w.Armies.Select(a => a.Faction).ToHashSet();
        var units = new List<UnitHandle>();
        int k = 0;
        foreach (var bp in w.Blueprints.All)
        {
            if (!bp.IsMobile || bp.Movement.Layer is MotionLayer.Air or MotionLayer.Orbital or MotionLayer.None) continue;
            if (bp.Faction.Length > 0 && !factions.Contains(bp.Faction)) continue;
            var p = new Vector2(40 + (k % 12) * 14, 40 + (k / 12 % 12) * 14);
            k++;
            units.Add(w.SpawnUnit(bp.Index, 0, p, 0, complete: true));
        }
        Assert.True(units.Count > 20, $"only {units.Count} surface blueprints");
        sim.Step([new IssueOrderCommand(0, units.ToArray(), Order.MoveTo(new Vector2(200, 200)), false)]);
        TestUtil.Run(sim, 30);
        Assert.True(w.Paths.Stats.TotalSolves > 0);
        Assert.Equal(0, w.Paths.Stats.MidGameGraphBuilds);
    }

    [Fact]
    [Trait("Category", "slow")] // (A7) >= 1 s: not in check.py fast
    public void SaveMidGameLoadsWithRebuiltNavAndStaysInSync()
    {
        // An AI game with bases going up; a structure placed just before the save leaves a pending occupancy change
        // (the rebuilt nav data must apply it in the next tick exactly like the uninterrupted game).
        var tw = TestWorld.Skirmish(new SkirmishSettings { Seed = 5, MapSize = 256, Players = 2, AiPlayers = [true, true] });
        tw.Run(1200).Unit("uef_t1_power_generator", new Vector2(128.5f, 128.5f));
        var a = tw.W;
        Assert.True(a.Occupancy.HasPendingChanges);
        var b = tw.SaveAndLoad();
        var bp = a.Blueprints["uef_t1_tank"];
        Assert.Equal(a.Paths.GridFor(bp)!.Version, b.World.Paths.GridFor(bp)!.Version);
        tw.ContinueBoth(b, 600, every: 100); // StateHash every 100 ticks after the load
        Assert.Equal(a.Paths.GridFor(bp)!.Clear, b.World.Paths.GridFor(bp)!.Clear);
        Assert.Equal(0, b.World.Paths.Stats.MidGameGraphBuilds);
    }

    [Fact]
    [Trait("Category", "slow")] // (A7) >= 1 s: not in check.py fast
    public void AiMatchOn512BuildsNoGraphMidGame()
    {
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, new SkirmishSettings { Seed = 11, MapSize = 512, Players = 2, AiPlayers = [true, true] });
        TestUtil.Run(sim, 2400);
        Assert.True(sim.World.Paths.Stats.TotalSolves > 0);
        Assert.Equal(0, sim.World.Paths.Stats.MidGameGraphBuilds);
    }
}
