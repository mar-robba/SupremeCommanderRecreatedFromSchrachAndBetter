using System.Numerics;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.Strategic;
using Rts.Sim.Systems;
using Rts.Sim.World;
using static Rts.Sim.Tests.EconomyTestUtil;

namespace Rts.Sim.Tests;

/// <summary>(M2) The snapshot's economy breakdown (ArmyView.EconBreakdown) and the unit view's priority.</summary>
public class EconBreakdownTests
{
    /// <summary>Army 0 with a shield (High), a radar (High), two factories building tanks (one set Low) and an
    /// engineer building a power generator; a few ticks run so every request is set.</summary>
    private static (Simulation Sim, Core.UnitHandle Shield, Core.UnitHandle[] Factories, Core.UnitHandle Eng) Setup()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var c = CommanderPos(w);
        TestUtil.Spawn(sim, "uef_t1_radar", 0, c + new Vector2(-12, -12));
        var shield = TestUtil.Spawn(sim, "uef_t2_shield_generator", 0, c + new Vector2(12, -12));
        var f1 = TestUtil.Spawn(sim, "uef_t1_land_factory", 0, FindSite(w, "uef_t1_land_factory", c, 20, 60));
        var f2 = TestUtil.Spawn(sim, "uef_t1_land_factory", 0, FindSite(w, "uef_t1_land_factory", c, 20, 60));
        var site = FindSite(w, "uef_t1_power_generator", c, 10, 40);
        var eng = TestUtil.Spawn(sim, "uef_t1_engineer", 0, site + new Vector2(0, 4));
        sim.Step([new FactoryEnqueueCommand(0, [f1, f2], Bp("uef_t1_tank"), 5),
                  new IssueOrderCommand(0, [eng], Order.BuildAt(Bp("uef_t1_power_generator"), site), false),
                  new SetEcoPriorityCommand(0, [f2], EcoPriority.Low)]);
        for (int t = 0; t < 5; t++) sim.Step();
        return (sim, shield, [f1, f2], eng);
    }

    private static SimSnapshot Snap(SimWorld w, int viewArmy)
    {
        var s = new SimSnapshot();
        SnapshotWriter.Write(w, s, viewArmy);
        return s;
    }

    [Fact]
    public void BreakdownSumsTheRequestsByCategoryAndClass()
    {
        var (sim, shield, factories, eng) = Setup();
        var w = sim.World;
        var b = Snap(w, -1).Armies[0].EconBreakdown;
        Assert.NotNull(b);

        // Category and class sums both add up to the per-unit requests the economy step will pay.
        var strat = StrategicState.Of(w);
        float mass = 0, energy = 0;
        foreach (var i in w.Units.AliveList[..w.Units.AliveCount])
        {
            if (w.Units.Army[i] != 0) continue;
            EconomySystem.RequestOf(w, strat, i, out float m, out float e);
            mass += m; energy += e;
        }
        Assert.True(mass > 0 && energy > 0);
        Assert.Equal(mass, b.MassRequest, 3);
        Assert.Equal(energy, b.EnergyRequest, 3);
        Assert.Equal(mass, b.MassByCategory.Sum(), 2);
        Assert.Equal(energy, b.EnergyByCategory.Sum(), 2);
        Assert.Equal(energy, b.EnergyByPriority.Sum(), 2);

        // The shield's upkeep is a Shields + High request; the factories' work is Factories; the engineer's Engineers.
        float shieldE = w.BpOf(shield.Index).Economy.MaintenanceEnergy;
        Assert.Equal(shieldE, b.EnergyByCategory[(int)EconCategory.Shields], 2);
        Assert.True(b.EnergyByCategory[(int)EconCategory.Intel] > 0); // the radar
        Assert.True(b.MassByCategory[(int)EconCategory.Factories] > 0);
        Assert.True(b.MassByCategory[(int)EconCategory.Engineers] > 0);
        Assert.True(b.MassByPriority[(int)EcoPriority.Low] > 0); // factory 2
        Assert.True(b.EnergyByPriority[(int)EcoPriority.High] >= shieldE);
        Assert.Equal(EconCategory.Factories, SnapshotWriterCategory(w, factories[0].Index));
        Assert.Equal(EconCategory.Engineers, SnapshotWriterCategory(w, eng.Index));

        // Top lists: sorted, largest first, at most 5, every entry a real consumer of army 0.
        Assert.InRange(b.TopMassCount, 1, EconBreakdown.Top);
        Assert.InRange(b.TopEnergyCount, 1, EconBreakdown.Top);
        for (int k = 1; k < b.TopEnergyCount; k++) Assert.True(b.TopEnergy[k - 1].Request >= b.TopEnergy[k].Request);
        for (int k = 0; k < b.TopMassCount; k++)
        {
            var c = b.TopMass[k];
            Assert.True(w.Units.IsActive(c.Unit) && w.Units.Army[c.Unit.Index] == 0);
            Assert.Equal(w.Units.Bp[c.Unit.Index], c.Bp);
        }
        Assert.Contains(b.TopMass[..b.TopMassCount], c => c.Unit == factories[1] && c.Priority == EcoPriority.Low);
        Assert.Equal(1f, b.EnergyEfficiency[(int)EcoPriority.High], 3); // nothing stalls with the start storage
    }

    private static EconCategory SnapshotWriterCategory(SimWorld w, int i) => SnapshotWriter.CategoryOf(w.Units, i, w.BpOf(i));

    [Fact]
    public void EnemiesGetNoBreakdownAlliesDo()
    {
        var (sim, _, factories, _) = Setup();
        var w = sim.World;
        var s = Snap(w, 1); // army 1 views: army 0 is its enemy
        Assert.Null(s.Armies[0].EconBreakdown);
        Assert.NotNull(s.Armies[1].EconBreakdown);
        if (s.TryGetUnit(factories[1].Index, factories[1].Generation, out var seen)) Assert.Equal(EcoPriority.Normal, seen.EcoPriority);

        var own = Snap(w, 0);
        Assert.NotNull(own.Armies[0].EconBreakdown);
        Assert.Null(own.Armies[1].EconBreakdown);
        Assert.True(own.TryGetUnit(factories[1].Index, factories[1].Generation, out var low));
        Assert.True(own.TryGetUnit(factories[0].Index, factories[0].Generation, out var normal));
        Assert.Equal(EcoPriority.Low, low.EcoPriority);
        Assert.Equal(EcoPriority.Normal, normal.EcoPriority);

        w.Armies[0].Team = w.Armies[1].Team = 1; // allies see each other's breakdown
        var ally = Snap(w, 1);
        Assert.NotNull(ally.Armies[0].EconBreakdown);
        Assert.True(ally.Armies[0].EconBreakdown!.MassRequest > 0);
    }

    [Fact]
    public void TopListTiesGoByUnitIndexAndTheSnapshotIsReused()
    {
        var (sim, _, _, _) = Setup();
        var w = sim.World;
        var s = new SimSnapshot();
        SnapshotWriter.Write(w, s, 0);
        var b = s.Armies[0].EconBreakdown!;
        var first = s.EconBreakdowns;
        for (int k = 1; k < b.TopMassCount; k++)
        {
            var (x, y) = (b.TopMass[k - 1], b.TopMass[k]);
            Assert.True(x.Request > y.Request || (x.Request == y.Request && x.Unit.Index < y.Unit.Index));
        }
        sim.Step();
        SnapshotWriter.Write(w, s, 0);
        Assert.Same(first, s.EconBreakdowns); // preallocated per army, reused
        Assert.Same(b, s.Armies[0].EconBreakdown);
    }
}
