using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Testing;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>The mechanic coverage counters (Testing/SimCoverage, architecture/testing.md) and their hooks.</summary>
public class SimCoverageTests
{
    private static int Ev(SimWorld w, CoverageEvent e) => SimCoverage.Of(w).Events[(int)e];

    [Fact]
    public void CountersAreOrderFreeSumsFromParallelLoops()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        int before = Par.MaxThreads;
        try
        {
            Par.MaxThreads = 8;
            Par.For(10_000, 64, (c, s, e) => { for (int k = s; k < e; k++) SimCoverage.Hit(w, CoverageEvent.HitGround); });
        }
        finally { Par.MaxThreads = before; }
        Assert.Equal(10_000, Ev(w, CoverageEvent.HitGround));
        Assert.Equal(0, Ev(TestUtil.NewSkirmish().World, CoverageEvent.HitGround)); // per world
    }

    [Fact]
    public void TotalsKnowEveryKeyAndFormatATable()
    {
        var keys = CoverageTotals.AllKeys();
        Assert.Contains("event:ShieldAbsorbed", keys);
        Assert.Contains("order:Move:finished", keys);
        Assert.Contains("command:IssueOrderCommand", keys);
        Assert.DoesNotContain("order:None", keys);
        Assert.Equal(keys.Count, keys.Distinct().Count());

        var sim = TestUtil.NewSkirmish();
        SimCoverage.Hit(sim.World, CoverageEvent.PingPlaced);
        var t = new CoverageTotals();
        t.Add(SimCoverage.Of(sim.World), sim.World.Blueprints);
        t.Add(SimCoverage.Of(sim.World), sim.World.Blueprints);
        Assert.Equal(2, t.Count("event:PingPlaced"));
        Assert.Equal(["event:TeleportJump"], t.MissingRequired(["event:PingPlaced", "event:TeleportJump"]));
        string table = t.FormatTable();
        Assert.Contains("pings", table);
        Assert.Contains("never built uef", table);
        Assert.Contains("\"event:PingPlaced\": 2", t.ToJson());
    }

    [Fact]
    public void CommandsOrdersConstructionAndDeathsAreCounted()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var cov = SimCoverage.Of(w);
        var p = EconomyTestUtil.FindSite(w, "uef_t1_power_generator", EconomyTestUtil.CommanderPos(w), 15, 40);
        var eng = TestUtil.Spawn(sim, "uef_t1_engineer", 0, p + new Vector2(0, 5));
        int pg = w.Blueprints["uef_t1_power_generator"].Index;
        sim.Step([new IssueOrderCommand(0, [eng], Order.BuildAt(pg, p), false), new StopCommand(99, [eng])]);
        Assert.Equal(1, cov.CommandsApplied["IssueOrderCommand"]);
        Assert.Equal(1, cov.CommandsRefused["StopCommand"]); // no army 99
        Assert.Equal(1, cov.OrdersIssued[(int)OrderType.Build]);
        for (int t = 0; t < 600 && cov.Built[pg] == 0; t++) { var e = w.Armies[0].Eco; e.Mass = e.MassMax; e.Energy = e.EnergyMax; sim.Step(); }
        Assert.Equal(1, cov.Built[pg]);
        Assert.True(Ev(w, CoverageEvent.UnitCompleted) >= 1);
        for (int t = 0; t < 5; t++) sim.Step();
        Assert.Equal(1, cov.OrdersFinished[(int)OrderType.Build]);

        int engBp = w.Units.Bp[eng.Index];
        sim.Step([new SelfDestructCommand(0, [eng])]);
        Assert.Equal(1, cov.Died[engBp]);
        Assert.Equal(1, Ev(w, CoverageEvent.UnitDied));
    }

    [Fact]
    public void CombatShotsHitsAndKillsAreCounted()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var cov = SimCoverage.Of(w);
        var p = EconomyTestUtil.FindSite(w, "uef_t1_power_generator", EconomyTestUtil.CommanderPos(w), 30, 60);
        var a = TestUtil.Spawn(sim, "uef_t1_tank", 0, p);
        var b = TestUtil.Spawn(sim, "uef_t1_engineer", 1, p + new Vector2(8, 0));
        sim.Step([new IssueOrderCommand(0, [a], Order.AttackUnit(b), false)]);
        for (int t = 0; t < 600 && w.Units.IsActive(b); t++) sim.Step();
        Assert.False(w.Units.IsActive(b));
        int fired = Ev(w, CoverageEvent.FiredDirect) + Ev(w, CoverageEvent.FiredBallistic) + Ev(w, CoverageEvent.FiredBeam) + Ev(w, CoverageEvent.FiredHoming);
        Assert.True(fired >= 1);
        Assert.True(Ev(w, CoverageEvent.HitUnit) + Ev(w, CoverageEvent.HitGround) >= 1);
        Assert.Equal(1, cov.Kills[w.Units.Bp[a.Index]]);
        Assert.Equal(1, cov.OrdersIssued[(int)OrderType.Attack]);
    }

    [Fact]
    public void PingsAndDefeatsAreCounted()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        sim.Step([new MapPingCommand(0, PingKind.Alert, new Vector2(50, 50))]);
        Assert.Equal(1, Ev(w, CoverageEvent.PingPlaced));
        sim.Step([new SelfDestructCommand(1, [w.Armies[1].Commander])]);
        for (int t = 0; t < 5; t++) sim.Step();
        Assert.Equal(1, Ev(w, CoverageEvent.ArmyDefeated));
        Assert.Equal(1, Ev(w, CoverageEvent.VictoryAssassination)); // default rule
    }

    [Fact]
    public void StrategicMissilesAndShieldsAreCounted()
    {
        var sim = CombatWorld.Flat(size: 256);
        var w = sim.World;
        // Shield: a spawned (complete) generator is up; one big hit is absorbed and collapses it.
        var gen = CombatWorld.Spawn(sim, "uef_t2_shield_generator", 0, 64, 200);
        Assert.True(Strategic.ShieldSystem.Damage(w, gen.Index, TestUtil.Db["uef_t2_shield_generator"].Shield!.MaxHealth + 10, new Vector3(64, 20, 200), 0, 0));
        Assert.Equal(1, Ev(w, CoverageEvent.ShieldAbsorbed));
        Assert.Equal(1, Ev(w, CoverageEvent.ShieldCollapsed));
        // Tactical missile launched and shot down by a TMD; the launcher then builds its next missile.
        var tml = CombatWorld.Spawn(sim, "uef_t2_tactical_missile_launcher", 0, 40, 40);
        var pd = CombatWorld.Spawn(sim, "uef_t1_point_defense", 1, 180, 120);
        CombatWorld.Spawn(sim, "uef_t2_tactical_missile_defense", 1, 176, 116);
        CombatWorld.Spawn(sim, "uef_t1_mass_storage", 0, 20, 100);
        CombatWorld.Spawn(sim, "uef_t1_energy_storage", 0, 248, 6);
        for (int k = 0; k < 4; k++) CombatWorld.Spawn(sim, "uef_t1_power_generator", 0, 6 + k * 2.5f, 6);
        w.Armies[0].Eco.Mass = 500;
        w.Armies[0].Eco.Energy = 5000;
        sim.Step();
        Strategic.SiloSystem.SetStock(w, tml.Index, 1);
        sim.Step([new IssueOrderCommand(0, [tml], Order.LaunchAt(w.Units.Pos[pd.Index]), false)]);
        for (int t = 0; t < 300; t++) sim.Step();
        Assert.Equal(1, Ev(w, CoverageEvent.MissileLaunched));
        Assert.Equal(1, Ev(w, CoverageEvent.MissileIntercepted));
        Assert.True(Ev(w, CoverageEvent.SiloMissileBuilt) >= 1);
        Assert.Equal(0, Ev(w, CoverageEvent.MissileDetonated));
        // A strategic missile detonates.
        var silo = CombatWorld.Spawn(sim, "uef_t3_strategic_missile_launcher", 0, 30, 220);
        sim.Step();
        Strategic.SiloSystem.SetStock(w, silo.Index, 1);
        sim.Step([new IssueOrderCommand(0, [silo], Order.LaunchAt(new Vector2(200, 220)), false)]);
        for (int t = 0; t < 900 && Ev(w, CoverageEvent.MissileDetonated) == 0; t++) sim.Step();
        Assert.Equal(1, Ev(w, CoverageEvent.MissileDetonated));
        Assert.Equal(2, Ev(w, CoverageEvent.MissileLaunched));
    }

    [Fact]
    public void TransportLoadUnloadFerryAndDockAreCounted()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var s = w.Units.Pos[w.Armies[0].Commander.Index] + new Vector2(8, 8);
        var tr = TestUtil.Spawn(sim, "uef_t1_transport", 0, s);
        UnitHandle[] tanks = [TestUtil.Spawn(sim, "uef_t1_tank", 0, s + new Vector2(10, 0)), TestUtil.Spawn(sim, "uef_t1_tank", 0, s + new Vector2(12.2f, 0))];
        sim.Step([new IssueOrderCommand(0, tanks, Transport.TransportOrders.Load(tr), false)]);
        for (int t = 0; t < 400 && Ev(w, CoverageEvent.TransportLoaded) < 2; t++) sim.Step();
        Assert.Equal(2, Ev(w, CoverageEvent.TransportLoaded));
        var drop = w.Terrain.Clamp(s + new Vector2(-30, 25));
        sim.Step([new IssueOrderCommand(0, [tr], Transport.TransportOrders.Unload(drop), false)]);
        for (int t = 0; t < 600 && Ev(w, CoverageEvent.TransportUnloaded) < 2; t++) sim.Step();
        Assert.Equal(2, Ev(w, CoverageEvent.TransportUnloaded));
        // Ferry: the transport picks the tanks up at a beacon next to them and leaves on a trip.
        sim.Step();
        var beacon = w.Units.Pos[tanks[0].Index];
        sim.Step([
            new IssueOrderCommand(0, [tr], Transport.TransportOrders.Ferry(beacon, w.Terrain.Clamp(s + new Vector2(20, 30))), false),
            new IssueOrderCommand(0, tanks, Transport.TransportOrders.Ferry(beacon, beacon), false),
        ]);
        for (int t = 0; t < 1500 && Ev(w, CoverageEvent.FerryTrip) == 0; t++) sim.Step();
        Assert.True(Ev(w, CoverageEvent.FerryTrip) >= 1);
        // An aircraft docks at an air staging pad and is released when serviced.
        var site = EconomyTestUtil.FindSite(w, "uef_t2_air_staging", s, 8, 40);
        TestUtil.Spawn(sim, "uef_t2_air_staging", 0, site);
        var fighter = TestUtil.Spawn(sim, "uef_t1_interceptor", 0, site + new Vector2(30, 0));
        w.Units.Health[fighter.Index] *= 0.6f;
        sim.Step();
        sim.Step([new IssueOrderCommand(0, [fighter], Transport.TransportOrders.Dock(UnitHandle.None), false)]);
        for (int t = 0; t < 800 && Ev(w, CoverageEvent.CarrierLaunched) == 0; t++) sim.Step();
        Assert.Equal(1, Ev(w, CoverageEvent.AircraftDocked));
        Assert.Equal(1, Ev(w, CoverageEvent.CarrierLaunched));
    }

    [Fact]
    public void NavalDiveSurfaceAndWalkingAshoreAreCounted()
    {
        var sim = NavalWorld.Basin();
        var w = sim.World;
        var sub = NavalWorld.Spawn(sim, "uef_t1_sub", 0, 100, 60);
        sim.Step([new SetSubmergedCommand(0, [sub], false)]);
        sim.Step([new SetSubmergedCommand(0, [sub], false)]); // already surfaced: no transition
        Assert.Equal(1, Ev(w, CoverageEvent.Surfaced));
        Assert.Equal(0, Ev(w, CoverageEvent.Submerged));
        sim.Step([new SetSubmergedCommand(0, [sub], true)]);
        Assert.Equal(1, Ev(w, CoverageEvent.Submerged));
        // A Salem on the dry land strip (x 60-68) moves along it.
        var salem = NavalWorld.Spawn(sim, "cybran_t2_destroyer", 0, 64, 20);
        Assert.Equal(0, Ev(w, CoverageEvent.WalkingShipOnLand));
        sim.Step([new IssueOrderCommand(0, [salem], Order.MoveTo(new Vector2(64, 40)), false)]);
        TestUtil.Run(sim, 20);
        Assert.True(Ev(w, CoverageEvent.WalkingShipOnLand) >= 1);
    }

    [Fact]
    public void StealthAndCloakPassesAreCounted()
    {
        var sim = CybranTestWorld.Flat(CybranTestWorld.StealthDb, 128);
        var w = sim.World;
        TestUtil.Run(sim, 3);
        Assert.Equal(0, Ev(w, CoverageEvent.StealthActive) + Ev(w, CoverageEvent.CloakActive));
        CybranTestWorld.Power(sim, 0, 3);
        CybranTestWorld.Spawn(sim, "uef_t1_mobile_aa", 0, 50, 40); // radar stealth in this db
        TestUtil.Run(sim, 3);
        Assert.True(Ev(w, CoverageEvent.StealthActive) >= 1);
        Assert.Equal(0, Ev(w, CoverageEvent.CloakActive));
        CybranTestWorld.Spawn(sim, "uef_t1_engineer", 0, 40, 40); // cloak in this db
        TestUtil.Run(sim, 3);
        Assert.True(Ev(w, CoverageEvent.CloakActive) >= 1);
    }

    [Fact]
    public void StructureUpgradeCountsItsTargetAsBuilt()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var p = EconomyTestUtil.FindSite(w, "uef_t1_land_factory", EconomyTestUtil.CommanderPos(w), 20, 60);
        var fac = TestUtil.Spawn(sim, "uef_t1_land_factory", 0, p);
        sim.Step();
        int target = w.BpOf(fac.Index).UpgradesToIndex;
        Assert.True(target >= 0);
        w.Units.Upgrade[fac.Index] = new UpgradeState { Active = true, TargetBp = target };
        Systems.UpgradeSystem.Complete(w, fac.Index);
        Assert.Equal(1, Ev(w, CoverageEvent.UpgradeCompleted));
        Assert.Equal(0, Ev(w, CoverageEvent.EnhancementCompleted));
        Assert.Equal(1, SimCoverage.Of(w).Built[target]);
        Assert.Equal(target, w.Units.Bp[fac.Index]);
    }

    [Fact]
    public void TeleportJumpIsCounted()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var acu = w.Armies[0].Commander;
        sim.Step();
        var bp = w.BpOf(acu.Index);
        int e = Commander.EnhancementCatalog.Find(bp, "PersonalTeleporter");
        w.Units.Upgrade[acu.Index] = new UpgradeState { Active = true, TargetBp = Commander.EnhancementCatalog.WithSlot(w.Blueprints, bp, bp.Enhancements[e].Slot, e) };
        Systems.UpgradeSystem.Complete(w, acu.Index);
        Assert.Equal(1, Ev(w, CoverageEvent.EnhancementCompleted));
        var c = w.Units.Pos[acu.Index];
        var dest = c + Vector2.Normalize(new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f - c) * 40;
        sim.Step([new IssueOrderCommand(0, [acu], Order.TeleportTo(dest), false)]);
        for (int t = 0; t < 1200 && Ev(w, CoverageEvent.TeleportJump) == 0; t++)
        {
            w.Armies[0].Eco.Energy = w.Armies[0].Eco.EnergyMax;
            sim.Step();
        }
        Assert.Equal(1, Ev(w, CoverageEvent.TeleportJump));
    }

    [Fact]
    public void UnitsAndResourcesGivenAreCounted()
    {
        var sim = GameOptionsTests.Make(new GameOptions(), players: 3, teams: [0, 0, 1]);
        var w = sim.World;
        var tank = w.SpawnUnit(GameOptionsTests.Role(w, 0, Data.FactionRoles.TankT1), 0, EconomyTestUtil.CommanderPos(w, 0) + new Vector2(4, 6), 0, complete: true);
        sim.Step([new GiveUnitsCommand(0, [tank, w.Armies[0].Commander], 1)]); // the commander is never given
        Assert.Equal(1, Ev(w, CoverageEvent.UnitsGiven));
        sim.Step([new GiveResourcesCommand(0, 1, 0, 0)]); // nothing to give
        Assert.Equal(0, Ev(w, CoverageEvent.ResourcesGiven));
        w.Armies[1].Eco.Mass = 0;
        sim.Step([new GiveResourcesCommand(0, 1, 50, 0)]);
        Assert.Equal(1, Ev(w, CoverageEvent.ResourcesGiven));
    }

    [Fact]
    public void StationDronesAndNovaxShotsAreCounted()
    {
        var sim = NovaxTests.World();
        var w = sim.World;
        var st = w.SpawnUnit(TestUtil.Db.IndexOf("uef_t2_engineering_station"), 0, new Vector2(64, 64), 0, true);
        var eng = w.SpawnUnit(TestUtil.Db.IndexOf("uef_t1_engineer"), 0, new Vector2(70, 64), 0, true);
        w.Units.Health[eng.Index] = 50;
        NovaxTests.Run(sim, 8);
        Assert.True(Ev(w, CoverageEvent.StationDroneWork) >= 1);
        Assert.Equal(0, Ev(w, CoverageEvent.NovaxShot));
        var (_, sat) = NovaxTests.Launch(sim, 0, 180, 180);
        var p = w.Units.Pos[sat.Index];
        w.SpawnUnit(TestUtil.Db.IndexOf("uef_t1_mass_storage"), 1, new Vector2(p.X + 6, p.Y), 0, true);
        NovaxTests.Run(sim, 40);
        Assert.True(Ev(w, CoverageEvent.NovaxShot) >= 1);
        Assert.True(st.Index >= 0);
    }

    [Fact]
    public void CoverageIsNeitherSavedNorHashed()
    {
        var sim = TestUtil.NewSkirmish();
        sim.Step();
        ulong h = sim.StateHash();
        SimCoverage.Hit(sim.World, CoverageEvent.Crush);
        Assert.Equal(h, sim.StateHash());
        Assert.DoesNotContain(Persistence.WorldState.Tables, t => t.ValueType == typeof(SimCoverage));
    }
}
