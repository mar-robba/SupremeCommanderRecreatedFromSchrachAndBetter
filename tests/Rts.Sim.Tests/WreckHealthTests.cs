using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M3) Wreck health: a wreck has Wreckage.HealthMult (0.9, FAF 3810) × the unit's MaxHealth; area damage
/// hurts it (falloff as units), its reclaim value shrinks with its health, at 0 HP it is gone.</summary>
public class WreckHealthTests
{
    private const string Tank = "uef_t1_tank";

    private static (Simulation sim, int prop, Vector2 at) Setup()
    {
        var sim = TestUtil.NewSkirmish(seed: 42, mapSize: 256);
        var w = sim.World;
        TestUtil.ClearMapProps(w);
        var at = new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f;
        var bp = TestUtil.Db[TestUtil.Db.IndexOf(Tank)];
        int p = ConstructionSystem.SpawnWreck(w, bp, at, 0, 40f);
        Assert.True(p >= 0);
        Assert.Equal(bp.MaxHealth * 0.9f, w.Props.HealthMax[p], 3);
        Assert.Equal(w.Props.HealthMax[p], w.Props.Health[p]);
        return (sim, p, at);
    }

    private static void Blast(SimWorld w, Vector2 at, float amount) =>
        w.Events.AreaDamage.Add(new AreaDamageEvent { Center = at, Radius = 2f, Amount = amount, Source = UnitHandle.None, SourceArmy = 0 });

    [Fact]
    public void AreaDamageHurtsAWreckAndShrinksItsReclaim()
    {
        var (sim, p, at) = Setup();
        var w = sim.World;
        float max = w.Props.HealthMax[p];
        Blast(w, at, max * 0.5f); // at the centre: full damage
        sim.Step();
        Assert.True(w.Props.Alive[p]);
        Assert.Equal(max * 0.5f, w.Props.Health[p], 2);
        Assert.Equal(20f, w.Props.Mass[p], 2); // half the health = half the mass
        var snap = new Rts.Sim.Snapshot.SimSnapshot();
        Rts.Sim.Snapshot.SnapshotWriter.Write(w, snap, -1);
        var view = snap.Props.Take(snap.PropCount).Single(v => v.Id == w.Props.Id[p]);
        Assert.Equal(w.Props.Health[p], view.Health);
        Assert.Equal(max, view.HealthMax);
    }

    [Fact]
    public void AWreckShotApartIsGone()
    {
        var (sim, p, at) = Setup();
        var w = sim.World;
        int id = w.Props.Id[p];
        Blast(w, at, w.Props.HealthMax[p] * 0.6f);
        sim.Step();
        Blast(w, at, w.Props.HealthMax[p] * 0.6f);
        sim.Step();
        Assert.False(w.Props.Alive[p] && w.Props.Id[p] == id, "the wreck survived");
    }

    [Fact]
    public void AWreckStopsStraightShotsOfBothSides()
    {
        var sim = TestUtil.NewSkirmish(seed: 42, mapSize: 256);
        var w = sim.World;
        TestUtil.ClearMapProps(w);
        var at = new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f;
        var pgen = TestUtil.Db[TestUtil.Db.IndexOf("uef_t3_power_generator")];
        int p = ConstructionSystem.SpawnWreck(w, pgen, at, 0, 100f); // footprint 6: a dome of radius 3
        var a = TestUtil.Spawn(sim, Tank, 0, at - new Vector2(7, 0));
        var b = TestUtil.Spawn(sim, Tank, 1, at + new Vector2(7, 0));
        var cov = Rts.Sim.Testing.SimCoverage.Of(w);
        for (int t = 0; t < 60; t++) sim.Step();
        Assert.True(w.Props.Health[p] < w.Props.HealthMax[p], "no shot hit the wreck");
        Assert.True(cov.Events[(int)Rts.Sim.Testing.CoverageEvent.ImpactWreck] > 0);
        Assert.Equal(w.BpOf(a.Index).MaxHealth, w.Units.Health[a.Index]);
        Assert.Equal(w.BpOf(b.Index).MaxHealth, w.Units.Health[b.Index]);
    }

    [Fact]
    public void BuildingOnItsOwnWreckCreditsTheWreckMass()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        const string Pgen = "uef_t1_power_generator";
        var site = EconomyTestUtil.FindSite(w, Pgen, EconomyTestUtil.CommanderPos(w), 15, 40);
        var bp = w.Blueprints[Pgen];
        float wreckMass = bp.Economy.BuildCostMass * 0.9f;
        int p = ConstructionSystem.SpawnWreck(w, bp, site, 0, wreckMass);
        int id = w.Props.Id[p];
        var eng = TestUtil.Spawn(sim, "uef_t1_engineer", 0, site + new Vector2(0, 5));
        sim.Step([new IssueOrderCommand(0, [eng], Order.BuildAt(bp.Index, site), false)]);
        int t = -1;
        for (int k = 0; k < 100 && t < 0; k++)
        {
            sim.Step();
            foreach (int j in w.Units.AliveList)
                if (w.Units.Bp[j] == bp.Index && !w.Units.IsComplete(j)) t = j;
        }
        Assert.True(t >= 0, "no site");
        Assert.False(w.Props.Alive[p] && w.Props.Id[p] == id, "the wreck is still there");
        Assert.True(w.Units.BuildFraction[t] >= wreckMass / bp.Economy.BuildCostMass - 1e-4f, $"fraction {w.Units.BuildFraction[t]}");
        Assert.True(w.Units.Health[t] >= bp.MaxHealth * 0.89f);
        Assert.True(Rts.Sim.Testing.SimCoverage.Of(w).Events[(int)Rts.Sim.Testing.CoverageEvent.RebuildCredit] > 0);
    }
}
