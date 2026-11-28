using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M1) FA adjacency table (FAF AdjacencyBuffs.lua @3810), value per pair, and energy from reclaimed units.</summary>
public class EconomyRulesTests
{
    private static AdjacencyEffect Fx(string giver, string receiver) =>
        AdjacencyRules.Effect(TestUtil.Db[giver], TestUtil.Db[receiver], 1); // any shared edge counts whole

    [Fact]
    public void SizeClassesFollowTheFootprintSide()
    {
        Assert.Equal(0, AdjacencyRules.SizeClass(TestUtil.Db["uef_t1_power_generator"])); // 2×2 = SIZE4
        Assert.Equal(3, AdjacencyRules.SizeClass(TestUtil.Db["uef_t1_land_factory"]));    // 6×6 = SIZE16
    }

    [Fact]
    public void FaAdjacencyValuesPerPair()
    {
        // Power generators -> energy users (EnergyActive for builders / silos, EnergyMaint for upkeep users).
        Assert.Equal(0.01563f, Fx("uef_t1_power_generator", "uef_t1_land_factory").EnergyUse, 5);
        Assert.Equal(0.125f, Fx("uef_t2_power_generator", "uef_t1_land_factory").EnergyUse, 5);
        Assert.Equal(0.1562f, Fx("uef_t3_power_generator", "uef_t1_land_factory").EnergyUse, 5);
        Assert.Equal(0.0625f, Fx("uef_t1_power_generator", "uef_t2_mass_fabricator").EnergyUse, 5);
        Assert.Equal(0.1875f, Fx("uef_t3_power_generator", "uef_t2_mass_fabricator").EnergyUse, 5);
        // Mass extractors / fabricators -> active receivers (MassActive), never to upkeep-only users.
        Assert.Equal(0.075f, Fx("uef_t1_mass_extractor", "uef_t1_land_factory").MassUse, 5);
        Assert.Equal(0.0125f, Fx("uef_t2_mass_fabricator", "uef_t1_land_factory").MassUse, 5);
        Assert.Equal(0f, Fx("uef_t1_mass_extractor", "uef_t2_mass_fabricator").MassUse);
        // Storages -> producers (MassProduction to extractors AND fabricators, EnergyProduction to power generators).
        Assert.Equal(0.125f, Fx("uef_t1_mass_storage", "uef_t1_mass_extractor").MassProd, 5);
        Assert.Equal(0.125f, Fx("uef_t1_mass_storage", "uef_t2_mass_fabricator").MassProd, 5);
        Assert.Equal(0.25f, Fx("uef_t1_energy_storage", "uef_t1_power_generator").EnergyProd, 5);
        // No edge, nothing.
        Assert.True(AdjacencyRules.Effect(TestUtil.Db["uef_t1_mass_extractor"], TestUtil.Db["uef_t1_land_factory"], 0).IsZero);
    }

    [Fact]
    public void ReclaimingAUnitGivesBackEnergyWithTheSameFractionAsMass()
    {
        var sim = CombatWorld.Flat(size: 128);
        var eng = CombatWorld.Spawn(sim, "uef_t1_engineer", 0, 60, 60);
        var tank = CombatWorld.Spawn(sim, "uef_t1_tank", 0, 63, 60);
        var tbp = sim.World.BpOf(tank.Index);
        sim.Step([new IssueOrderCommand(0, [eng], Order.ReclaimAt(tank, sim.World.Units.Pos[tank.Index]), false)]);
        ref var e = ref sim.World.Units.Econ[eng.Index];
        for (int t = 0; t < 40 && e.ReclaimMass <= 0; t++) sim.Step();
        Assert.True(e.ReclaimMass > 0);
        Assert.Equal(tbp.Economy.BuildCostEnergy / tbp.Economy.BuildCostMass * ConstructionSystem.UnitReclaimEnergyFraction,
            e.ReclaimEnergy / e.ReclaimMass, 3);
    }
}
