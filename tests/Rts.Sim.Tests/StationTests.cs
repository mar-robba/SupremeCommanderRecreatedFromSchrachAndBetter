using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>12b-2 engineering stations (StationSystem): automatic jobs inside the radius, orders, stall, upgrade, pause.
/// Flat 128 world, the station (UEF Kennel T2: build rate 40, radius 13) at (64, 64).</summary>
public class StationTests
{
    private const string Kennel = "uef_t2_engineering_station", Site = "uef_t2_power_generator"; // site: 4x4, build time 2200
    private static readonly Vector2 Center = new(64, 64);
    private static int Bp(string id) => TestUtil.Db.IndexOf(id);

    /// <summary>Flat world with storage for army 0 (2 mass + 2 energy storages at the map edge), one tick run.</summary>
    private static Simulation World()
    {
        var sim = CybranTestWorld.Flat(TestUtil.Db, 128);
        for (int k = 0; k < 2; k++)
        {
            CybranTestWorld.Spawn(sim, "uef_t1_mass_storage", 0, 8 + k * 3, 6);
            CybranTestWorld.Spawn(sim, "uef_t1_energy_storage", 0, 8 + k * 3, 10);
        }
        sim.Step();
        return sim;
    }

    private static UnitHandle Spawn(Simulation sim, string bp, float x, float z, bool complete = true) =>
        sim.World.SpawnUnit(Bp(bp), 0, new Vector2(x, z), 0, complete);

    /// <summary>Steps n ticks with full storage (energy = <paramref name="energy"/> each tick when given).</summary>
    private static void Run(Simulation sim, int n, float energy = -1, params Command[] first)
    {
        for (int t = 0; t < n; t++)
        {
            var e = sim.World.Armies[0].Eco;
            e.Mass = e.MassMax;
            e.Energy = energy >= 0 ? energy : e.EnergyMax;
            sim.Step(t == 0 ? first : []);
        }
    }

    /// <summary>Stations at work in the snapshot (the client's beams and drones).</summary>
    private static int Jobs(SimWorld w)
    {
        var snap = new Snapshot.SimSnapshot();
        Snapshot.SnapshotWriter.Write(w, snap);
        return snap.StationJobCount;
    }

    [Fact]
    public void SpeedsABuildInsideItsRadiusAndNotOutside()
    {
        var sim = World();
        var w = sim.World;
        var st = Spawn(sim, Kennel, 64, 64);
        var near = Spawn(sim, Site, 74, 64, complete: false); // edge at 8: in range
        var far = Spawn(sim, Site, 64, 94, complete: false);  // edge at 28: out of range (13)
        Run(sim, 100);
        Assert.Equal(StationSystem.JobAssist, StationSystem.JobOf(w, st.Index));
        Assert.Equal(BuilderMode.Build, w.Units.Builder[st.Index].Mode);
        // 40 build rate / 2200 build time for ~9.5 s.
        Assert.InRange(w.Units.BuildFraction[near.Index], 0.15f, 0.185f);
        Assert.Equal(0f, w.Units.BuildFraction[far.Index]);
        Assert.Equal(1, Jobs(w));
    }

    [Fact]
    public void RepairsADamagedAllyInRangeOnly()
    {
        var sim = World();
        var w = sim.World;
        var st = Spawn(sim, Kennel, 64, 64);
        // Unarmed units: a tank would shoot the enemy structure.
        var near = Spawn(sim, "uef_t1_engineer", 70, 64);
        var far = Spawn(sim, "uef_t1_engineer", 64, 100);
        var enemy = sim.World.SpawnUnit(Bp("uef_t1_mass_storage"), 1, new Vector2(60, 70), 0, complete: true);
        w.Units.Health[near.Index] = 50;
        w.Units.Health[far.Index] = 50;
        w.Units.Health[enemy.Index] = 100;
        Run(sim, 8);
        Assert.Equal(StationSystem.JobRepair, StationSystem.JobOf(w, st.Index));
        Assert.Equal(near, w.Units.Builder[st.Index].Target);
        Run(sim, 100);
        Assert.Equal(TestUtil.Db["uef_t1_engineer"].MaxHealth, w.Units.Health[near.Index]);
        Assert.Equal(50f, w.Units.Health[far.Index]);
        Assert.Equal(100f, w.Units.Health[enemy.Index]); // enemies are never repaired
        Assert.Equal(StationSystem.JobNone, StationSystem.JobOf(w, st.Index));
        Assert.Equal(BuilderMode.None, w.Units.Builder[st.Index].Mode);
    }

    [Fact]
    public void ReclaimsAPropInRangeOnly()
    {
        var sim = World();
        var w = sim.World;
        var st = Spawn(sim, Kennel, 64, 64);
        int near = w.Props.SpawnNature(PropKind.Rock, new Vector2(72, 64), 0, 1, 1.5f, 12f, 0);
        int far = w.Props.SpawnNature(PropKind.Rock, new Vector2(64, 100), 0, 1, 1.5f, 12f, 0);
        w.Armies[0].Eco.Mass = 0;
        float collected = w.Armies[0].Stats.MassCollected;
        for (int t = 0; t < 300 && w.Props.Alive[near]; t++) sim.Step();
        Assert.False(w.Props.Alive[near]);
        sim.Step();
        Assert.True(w.Props.Alive[far]);
        Assert.Equal(12f, w.Props.Mass[far]);
        Assert.InRange(w.Armies[0].Stats.MassCollected - collected, 11.5f, 12.5f);
        CybranTestWorld.Run(sim, 10);
        Assert.Equal(BuilderMode.None, w.Units.Builder[st.Index].Mode);
    }

    [Fact]
    public void TheAutomaticReclaimWaitsWhileTheStorageIsFull()
    {
        var sim = World();
        var w = sim.World;
        var st = Spawn(sim, Kennel, 64, 64);
        int rock = w.Props.SpawnNature(PropKind.Rock, new Vector2(72, 64), 0, 1, 1.5f, 400f, 0);
        Run(sim, 20); // full storage on every tick
        Assert.Equal(400f, w.Props.Mass[rock]);
        Assert.Equal(StationSystem.JobNone, StationSystem.JobOf(w, st.Index));
        Assert.Equal(BuilderMode.None, w.Units.Builder[st.Index].Mode);
        // A Reclaim order is obeyed all the same.
        Run(sim, 4, -1, new IssueOrderCommand(0, [st], Order.ReclaimAt(UnitHandle.None, w.Props.Pos[rock]), false));
        float left = w.Props.Mass[rock];
        Assert.InRange(left, 300f, 399f);
        Run(sim, 10, -1, new StopCommand(0, [st]));
        Assert.Equal(left, w.Props.Mass[rock]);
        // Room in the storage: the automatic job takes the rock and finishes it even if the storage fills meanwhile.
        w.Armies[0].Eco.Mass = 0;
        CybranTestWorld.Run(sim, 6);
        Assert.Equal(StationSystem.JobReclaim, StationSystem.JobOf(w, st.Index));
        Run(sim, 60);
        Assert.False(w.Props.Alive[rock]);
    }

    /// <summary>Build fraction a builder adds to a site in 100 ticks, with full storage or with half the energy it asks for.</summary>
    private static float Progress(bool station, bool stalled)
    {
        var sim = World();
        var w = sim.World;
        var site = Spawn(sim, Site, 74, 64, complete: false);
        var builder = station ? Spawn(sim, Kennel, 64, 64) : Spawn(sim, "uef_t2_engineer", 69, 64);
        var sbp = TestUtil.Db[Site];
        float demand = w.BpOf(builder.Index).Economy.BuildRate / sbp.Economy.BuildTime * sbp.Economy.BuildCostEnergy; // E/s
        Command[] first = station ? [] : [new IssueOrderCommand(0, [builder], Order.RepairUnit(site), false)];
        Run(sim, 100, stalled ? demand * SimWorld.Dt * 0.5f : -1, first);
        if (stalled)
        {
            Assert.InRange(w.Units.Econ[builder.Index].Efficiency, 0.45f, 0.55f);
            Assert.InRange(w.Units.Builder[builder.Index].AppliedRate / w.BpOf(builder.Index).Economy.BuildRate, 0.45f, 0.55f);
        }
        return w.Units.BuildFraction[site.Index];
    }

    [Fact]
    public void UnderAnEconomyStallItSlowsLikeAnEngineer()
    {
        float stationRatio = Progress(station: true, stalled: true) / Progress(station: true, stalled: false);
        float engineerRatio = Progress(station: false, stalled: true) / Progress(station: false, stalled: false);
        Assert.InRange(stationRatio, 0.45f, 0.55f);
        Assert.InRange(engineerRatio, 0.45f, 0.55f);
        Assert.InRange(stationRatio - engineerRatio, -0.03f, 0.03f);
    }

    private static int TanksBuilt(bool withStation, out BuilderMode stationMode)
    {
        var sim = World();
        var w = sim.World;
        var f = Spawn(sim, "uef_t1_land_factory", 76, 64);
        var st = withStation ? Spawn(sim, Kennel, 64, 64) : UnitHandle.None;
        Run(sim, 60, -1, new FactoryEnqueueCommand(0, [f], Bp("uef_t1_tank"), 20));
        stationMode = withStation ? w.Units.Builder[st.Index].Mode : BuilderMode.None;
        Run(sim, 340);
        return w.Armies[0].Stats.UnitsBuilt;
    }

    [Fact]
    public void AssistsAFactoryBuildingInRange()
    {
        int alone = TanksBuilt(false, out _);
        int helped = TanksBuilt(true, out var mode);
        Assert.Equal(BuilderMode.Assist, mode);
        Assert.True(alone >= 1 && helped >= alone * 2, $"alone {alone}, with the station {helped}");
    }

    [Fact]
    public void ExplicitOrdersWorkAndAnOutOfRangeRepairIsDropped()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var st = Spawn(sim, Kennel, 64, 64);
        var a = Spawn(sim, "uef_t1_tank", 68, 64);
        var b = Spawn(sim, "uef_t1_tank", 64, 74);
        var c = Spawn(sim, "uef_t1_tank", 64, 100);
        foreach (var t in new[] { a, b, c }) u.Health[t.Index] = 100;

        // Repair: the ordered tank (the farther one) comes first, then the automatic job takes the other.
        Run(sim, 3, -1, new IssueOrderCommand(0, [st], Order.RepairUnit(b), false));
        Assert.Equal(b, u.Builder[st.Index].Target);
        Assert.Equal(BuilderMode.Repair, u.Builder[st.Index].Mode);
        Assert.Equal(100f, u.Health[a.Index]);
        Run(sim, 120);
        Assert.Equal(TestUtil.Db["uef_t1_tank"].MaxHealth, u.Health[b.Index]);
        Assert.Equal(TestUtil.Db["uef_t1_tank"].MaxHealth, u.Health[a.Index]);
        Assert.True(u.Orders[st.Index].IsEmpty);

        // Out of range: dropped at once, the target untouched.
        Run(sim, 3, -1, new IssueOrderCommand(0, [st], Order.RepairUnit(c), false));
        Assert.True(u.Orders[st.Index].IsEmpty);
        Assert.Equal(BuilderMode.None, u.Builder[st.Index].Mode);
        Assert.Equal(100f, u.Health[c.Index]);

        // Reclaim: the ordered prop (the farther of two in range) is drained first (400 mass at rate 40 = 5 s).
        int p1 = w.Props.SpawnNature(PropKind.Rock, new Vector2(60, 64), 0, 1, 1.5f, 400f, 0);
        int p2 = w.Props.SpawnNature(PropKind.Rock, new Vector2(64, 54), 0, 1, 1.5f, 400f, 0);
        w.Armies[0].Eco.Mass = 0;
        sim.Step([new IssueOrderCommand(0, [st], Order.ReclaimAt(UnitHandle.None, w.Props.Pos[p2]), false)]);
        CybranTestWorld.Run(sim, 4);
        Assert.Equal(BuilderMode.Reclaim, u.Builder[st.Index].Mode);
        Assert.InRange(w.Props.Mass[p2], 350f, 399f);
        Assert.Equal(400f, w.Props.Mass[p1]);

        // Guard (assist) a factory in range: the station works on what the factory builds and keeps the order.
        var f = Spawn(sim, "uef_t1_land_factory", 76, 64);
        // (The order replaces the Reclaim; given once the factory has started, so no gap lets the automatic job in.)
        Run(sim, 3, -1, new FactoryEnqueueCommand(0, [f], Bp("uef_t1_tank"), 5));
        Run(sim, 12, -1, new IssueOrderCommand(0, [st], Order.GuardUnit(f), false));
        Assert.Equal(BuilderMode.Assist, u.Builder[st.Index].Mode);
        Assert.Equal(u.Factory[f.Index].Current, u.Builder[st.Index].Target);
        Assert.Equal(1, u.Orders[st.Index].Count);
        Assert.Equal(OrderType.Guard, u.Orders[st.Index].Current.Type);
        Assert.Equal(400f, w.Props.Mass[p1]); // the guard job comes before the automatic reclaim
    }

    [Fact]
    public void AnUpgradingStationDoesNotWorkAndTheUpgradedOneHasTheNewNumbers()
    {
        var sim = World();
        var w = sim.World;
        var u = w.Units;
        var st = Spawn(sim, Kennel, 64, 64);
        var site = Spawn(sim, Site, 81, 64, complete: false); // edge at 15: outside the T2 radius 13, inside the T3 radius 16
        var near = Spawn(sim, Site, 54, 64, complete: false); // edge at 8
        Run(sim, 3, -1, new UpgradeCommand(0, [st]));
        Assert.True(u.Upgrade[st.Index].Active);
        float before = u.BuildFraction[near.Index];
        int ticks = 3;
        for (; ticks < 900 && u.Upgrade[st.Index].Active; ticks++) Run(sim, 1);
        Assert.Equal("uef_t3_engineering_station", w.BpOf(st.Index).Id);
        Assert.InRange(ticks, 600, 680); // 2500 build time at its own build rate 40 = 62.5 s
        Assert.Equal(before, u.BuildFraction[near.Index]); // nothing built while it upgraded
        Assert.Equal(0f, u.BuildFraction[site.Index]);

        // T3: build rate 80, radius 16. It finishes the near site (nearest first), then reaches the far one.
        Run(sim, 10); // the scan (every 5 ticks) and the pay-first tick
        Assert.Equal(near, u.Builder[st.Index].Target);
        float f0 = u.BuildFraction[near.Index];
        Run(sim, 50);
        Assert.InRange((u.BuildFraction[near.Index] - f0) / 50, 0.98f * 80 * SimWorld.Dt / 2200, 1.02f * 80 * SimWorld.Dt / 2200);
        Run(sim, 300);
        Assert.True(u.IsComplete(near.Index));
        Assert.True(u.BuildFraction[site.Index] > 0.01f, "the T3 radius reaches the far site");
    }

    [Fact]
    public void APausedStationIdles()
    {
        var sim = World();
        var w = sim.World;
        var st = Spawn(sim, Kennel, 64, 64);
        var site = Spawn(sim, Site, 74, 64, complete: false);
        Run(sim, 60, -1, new SetPausedCommand(0, [st], true));
        Assert.Equal(0f, w.Units.BuildFraction[site.Index]);
        Assert.Equal(BuilderMode.None, w.Units.Builder[st.Index].Mode);
        Assert.Equal(0, Jobs(w));
        Run(sim, 30, -1, new SetPausedCommand(0, [st], false));
        Assert.True(w.Units.BuildFraction[site.Index] > 0.03f);
    }
}
