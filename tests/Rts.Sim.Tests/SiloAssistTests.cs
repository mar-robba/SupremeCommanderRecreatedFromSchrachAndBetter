using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.Strategic;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M1) Missile silo stockpile by build power: engineers that Guard a silo speed it up (FA silo BuildRate),
/// paid first through the flow economy; the auto-build toggle (SetSiloAutoCommand).</summary>
public class SiloAssistTests
{
    /// <summary>Storage full before every tick: the economy never stalls (efficiency 1).</summary>
    private static void StepRich(Simulation sim, params Command[] cmds)
    {
        foreach (var a in sim.World.Armies) { a.Eco.Mass = a.Eco.MassMax; a.Eco.Energy = a.Eco.EnergyMax; }
        sim.Step(cmds);
    }

    private static Simulation World(out UnitHandle silo, string siloBp, string engineerBp, int engineers, out UnitHandle[] eng)
    {
        var sim = CombatWorld.Flat(size: 128);
        silo = CombatWorld.Spawn(sim, siloBp, 0, 64, 64);
        CombatWorld.Spawn(sim, "uef_t1_mass_storage", 0, 20, 110);
        CombatWorld.Spawn(sim, "uef_t1_energy_storage", 0, 24, 110);
        eng = new UnitHandle[engineers];
        for (int k = 0; k < engineers; k++) eng[k] = CombatWorld.Spawn(sim, engineerBp, 0, 56 + (k % 5) * 3, 56 - (k / 5) * 3);
        return sim;
    }

    private static int TicksToFirstMissile(Simulation sim, UnitHandle silo, int max, params Command[] first)
    {
        var s = StrategicState.Of(sim.World);
        StepRich(sim, first);
        for (int t = 1; t < max; t++)
        {
            if (s.Silo[silo.Index].Stock >= 1) return t;
            StepRich(sim);
        }
        return max;
    }

    private static float SumRate(Simulation sim, UnitHandle[] eng) => eng.Sum(h => sim.World.BpOf(h.Index).Economy.BuildRate);

    [Fact]
    public void NukeWithTenAssistingEngineersStocksInTimeOverOnePlusRateRatio()
    {
        var sim = World(out var nuke, "uef_t3_strategic_missile_launcher", "uef_t3_engineer", 10, out var eng);
        var sb = sim.World.BpOf(nuke.Index).Silo!;
        Assert.True(sb.BuildRate > 0);
        float factor = 1f + SumRate(sim, eng) / sb.BuildRate; // 1 + 300 / 1500 = 1.2
        var s = StrategicState.Of(sim.World);
        StepRich(sim, new IssueOrderCommand(0, eng, Order.GuardUnit(nuke), false));
        for (int t = 0; t < 60; t++) StepRich(sim); // walk into range
        Assert.All(eng, h => Assert.Equal(BuilderMode.Stockpile, sim.World.Units.Builder[h.Index].Mode));

        // Rate of progress with everybody working = factor / MissileBuildTime per second.
        float p0 = s.Silo[nuke.Index].Progress;
        for (int t = 0; t < 300; t++) StepRich(sim);
        float rate = (s.Silo[nuke.Index].Progress - p0) / 30f;
        Assert.InRange(rate, factor / sb.MissileBuildTime * 0.995f, factor / sb.MissileBuildTime * 1.005f);

        // Whole missile: ≈ MissileBuildTime / factor (+ the walk); resources spent = one missile.
        int total = 361;
        while (s.Silo[nuke.Index].Stock < 1 && total < 3000) { StepRich(sim); total++; }
        float expected = sb.MissileBuildTime / factor * SimWorld.TicksPerSecond;
        Assert.InRange(total, expected, expected + 60);
        var stats = sim.World.Armies[0].Stats;
        Assert.InRange(stats.MassSpent, sb.MissileCostMass * 0.99f, sb.MissileCostMass * 1.01f);
        Assert.InRange(stats.EnergySpent, sb.MissileCostEnergy * 0.99f, sb.MissileCostEnergy * 1.01f);
    }

    [Fact]
    public void AssistedTmlIsFasterAndAssistersShowTheMissileProgress()
    {
        var alone = World(out var tmlA, "uef_t2_tactical_missile_launcher", "uef_t1_engineer", 0, out _);
        int ticksAlone = TicksToFirstMissile(alone, tmlA, 400);
        var sb = alone.World.BpOf(tmlA.Index).Silo!;
        Assert.InRange(ticksAlone, sb.MissileBuildTime * 10, sb.MissileBuildTime * 10 + 3); // unassisted = today

        var sim = World(out var tml, "uef_t2_tactical_missile_launcher", "uef_t1_engineer", 4, out var eng);
        float factor = 1f + SumRate(sim, eng) / sb.BuildRate; // 1 + 20 / 80 = 1.25
        int ticks = TicksToFirstMissile(sim, tml, 400, new IssueOrderCommand(0, eng, Order.GuardUnit(tml), false));
        Assert.InRange(ticks, ticksAlone / factor, ticksAlone / factor + 25); // + the walk into range
        Assert.InRange(sim.World.Armies[0].Stats.MassSpent, sb.MissileCostMass * 0.99f, sb.MissileCostMass * 1.05f);

        for (int t = 0; t < 10; t++) StepRich(sim);
        var snap = new SimSnapshot();
        sim.WriteSnapshot(snap);
        var ve = snap.Units[snap.SlotToView[eng[0].Index]];
        Assert.Equal(BuilderMode.Stockpile, ve.WorkMode);
        Assert.Equal(StrategicState.Of(sim.World).Silo[tml.Index].Progress, ve.WorkProgress, 4);
        Assert.True(ve.WorkProgress > 0);
    }

    [Fact]
    public void AssistersWaitWhileTheSiloIsPausedOrFull()
    {
        var sim = World(out var tml, "uef_t2_tactical_missile_launcher", "uef_t1_engineer", 2, out var eng);
        var s = StrategicState.Of(sim.World);
        StepRich(sim, new IssueOrderCommand(0, eng, Order.GuardUnit(tml), false), new SetPausedCommand(0, [tml], true));
        for (int t = 0; t < 60; t++) StepRich(sim);
        Assert.Equal(0f, s.Silo[tml.Index].Progress);
        Assert.All(eng, h => Assert.NotEqual(BuilderMode.Stockpile, sim.World.Units.Builder[h.Index].Mode));
        Assert.Equal(0f, sim.World.Armies[0].Stats.MassSpent);

        StepRich(sim, new SetPausedCommand(0, [tml], false));
        var sb = sim.World.BpOf(tml.Index).Silo!;
        SiloSystem.SetStock(sim.World, tml.Index, sb.MaxStorage);
        for (int t = 0; t < 10; t++) StepRich(sim);
        float spent = sim.World.Armies[0].Stats.MassSpent;
        for (int t = 0; t < 30; t++) StepRich(sim);
        Assert.Equal(spent, sim.World.Armies[0].Stats.MassSpent); // full: nobody pays for missile work
        Assert.All(eng, h => Assert.NotEqual(BuilderMode.Stockpile, sim.World.Units.Builder[h.Index].Mode));
    }

    [Fact]
    public void AutoBuildOffFinishesTheMissileInProgressThenStops()
    {
        var sim = World(out var tml, "uef_t2_tactical_missile_launcher", "uef_t1_engineer", 0, out _);
        var s = StrategicState.Of(sim.World);
        var sb = sim.World.BpOf(tml.Index).Silo!;
        for (int t = 0; t < 30; t++) StepRich(sim);
        Assert.True(s.Silo[tml.Index].Progress > 0);
        StepRich(sim, new SetSiloAutoCommand(0, [tml], false));
        Assert.True(s.Silo[tml.Index].AutoOff);
        int max = (int)(sb.MissileBuildTime * 10) + 10;
        for (int t = 0; t < max; t++) StepRich(sim);
        Assert.Equal(1, s.Silo[tml.Index].Stock); // the started missile was finished
        Assert.Equal(0f, s.Silo[tml.Index].Progress); // and no new one started
        float spent = sim.World.Armies[0].Stats.MassSpent;
        for (int t = 0; t < 50; t++) StepRich(sim);
        Assert.Equal(spent, sim.World.Armies[0].Stats.MassSpent);

        // An enemy cannot switch it; auto on resumes.
        StepRich(sim, new SetSiloAutoCommand(1, [tml], true));
        Assert.True(s.Silo[tml.Index].AutoOff);
        StepRich(sim, new SetSiloAutoCommand(0, [tml], true));
        for (int t = 0; t < 5; t++) StepRich(sim);
        Assert.True(s.Silo[tml.Index].Progress > 0);
    }
}
