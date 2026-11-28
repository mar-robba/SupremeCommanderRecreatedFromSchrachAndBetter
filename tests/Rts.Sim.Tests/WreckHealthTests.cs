using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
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
}
