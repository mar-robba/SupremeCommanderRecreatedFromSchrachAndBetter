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
