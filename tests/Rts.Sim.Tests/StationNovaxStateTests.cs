using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Experimental;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>12b-2: the per-world tables of the stations (StationState) and of the satellite centers (NovaxState)
/// survive a save, and a world with stations at work and a satellite firing is deterministic across thread counts.</summary>
public class StationNovaxStateTests
{
    private static BlueprintDb Db => TestUtil.Db;

    private sealed class Scene
    {
        public required Simulation Sim;
        public UnitHandle Center, Sat, Kennel, Hive, Factory, Site;
    }

    /// <summary>Army 0: a center with its satellite in orbit, firing at an enemy factory; a Kennel building a site
    /// (then repairing an engineer, then reclaiming a rock). Army 1: a Hive repairing the factory; tanks of both
    /// armies fight further south. 40 ticks in.</summary>
    private static Scene Busy()
    {
        var sim = NovaxTests.World();
        var w = sim.World;
        var u = w.Units;
        UnitHandle At(string id, int army, float x, float z, bool complete = true) =>
            w.SpawnUnit(Db.IndexOf(id), army, new Vector2(x, z), 0, complete);
        var (center, sat) = NovaxTests.Launch(sim, 0, 128, 128);
        var sc = new Scene
        {
            Sim = sim, Center = center, Sat = sat,
            Factory = At("uef_t1_land_factory", 1, 137, 128),
            Hive = w.SpawnUnit(Db.Factions.RoleBlueprint("cybran", FactionRoles.EngStationT1), 1, new Vector2(147, 128), 0, complete: true),
            Kennel = w.SpawnUnit(Db.Factions.RoleBlueprint("uef", FactionRoles.EngStationT2), 0, new Vector2(64, 64), 0, complete: true),
            Site = At("uef_t2_power_generator", 0, 74, 64, complete: false),
        };
        var eng = At("uef_t1_engineer", 0, 64, 70);
        u.Health[eng.Index] = 40;
        w.Props.SpawnNature(PropKind.Rock, new Vector2(58, 64), 0, 1, 1.5f, 400f, 0);
        var a = new List<UnitHandle>();
        var b = new List<UnitHandle>();
        for (int k = 0; k < 12; k++)
        {
            a.Add(At("uef_t1_tank", 0, 100 + k % 4 * 2, 200 + k / 4 * 2));
            b.Add(At("uef_t1_tank", 1, 150 + k % 4 * 2, 200 + k / 4 * 2));
        }
        NovaxTests.Run(sim, 40,
            new IssueOrderCommand(0, a.ToArray(), Order.AttackMoveTo(new Vector2(155, 202)), false),
            new IssueOrderCommand(1, b.ToArray(), Order.AttackMoveTo(new Vector2(102, 202)), false));
        return sc;
    }

    [Fact]
    public void TheSceneIsBusy()
    {
        var sc = Busy();
        var w = sc.Sim.World;
        var u = w.Units;
        Assert.Equal(StationSystem.JobRepair, StationSystem.JobOf(w, sc.Kennel.Index)); // repair comes before the site
        Assert.Equal(StationSystem.JobRepair, StationSystem.JobOf(w, sc.Hive.Index));
        Assert.Equal(sc.Factory, u.Builder[sc.Hive.Index].Target);
        Assert.Equal(sc.Factory, CybranTestWorld.Target(sc.Sim, sc.Sat));
        Assert.True(u.Health[sc.Factory.Index] < Db["uef_t1_land_factory"].MaxHealth);
        for (int t = 0; t < 60; t++) sc.Sim.Step();
        Assert.Equal(StationSystem.JobAssist, StationSystem.JobOf(w, sc.Kennel.Index));
        Assert.True(u.BuildFraction[sc.Site.Index] > 0.02f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ASaveWithASatelliteInOrbitAndStationsAtWorkContinuesTheSame(int threads)
    {
        PersistenceTestUtil.WithThreads(threads, () =>
        {
            var sc = Busy();
            var a = sc.Sim;
            var saved = WorldState.Capture(a);
            var b = WorldState.Restore(saved, a.World.Blueprints, a.World.Terrain);
            Assert.True(saved.AsSpan().SequenceEqual(WorldState.Capture(b)), "the reloaded world serializes to the same bytes");
            Assert.Equal(sc.Sat, NovaxCenter.SatelliteOf(b.World, sc.Center.Index));
            Assert.Equal(StationSystem.JobRepair, StationSystem.JobOf(b.World, sc.Kennel.Index));
            Assert.Equal(StationSystem.JobRepair, StationSystem.JobOf(b.World, sc.Hive.Index));
            for (int t = 1; t <= 200; t++)
            {
                a.Step();
                b.Step();
                if (t % 20 == 0) Assert.True(a.StateHash() == b.StateHash(), $"StateHash differs {t} ticks after the load");
            }
            Assert.True(WorldState.Capture(a).AsSpan().SequenceEqual(WorldState.Capture(b)), "serialized state differs 200 ticks after the load");
            // The loaded link still binds the two: the center dies, the satellite falls.
            Assert.True(b.World.Units.IsActive(sc.Sat));
            b.World.KillUnit(sc.Center.Index, UnitHandle.None);
            Assert.False(b.World.Units.IsActive(sc.Sat));
            return 0;
        });
    }

    [Fact]
    public void StationsAndAFiringSatelliteAreDeterministicAcrossThreadCounts()
    {
        ulong RunWith(int threads)
        {
            int old = Par.MaxThreads;
            Par.MaxThreads = threads;
            try
            {
                var sc = Busy();
                for (int t = 0; t < 300; t++) sc.Sim.Step();
                return sc.Sim.StateHash();
            }
            finally { Par.MaxThreads = old; }
        }

        Assert.Equal(RunWith(1), RunWith(8));
    }
}
