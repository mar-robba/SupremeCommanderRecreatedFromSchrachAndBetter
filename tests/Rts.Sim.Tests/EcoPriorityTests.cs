using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Strategic;
using Rts.Sim.Systems;
using Rts.Sim.World;
using static Rts.Sim.Tests.EconomyTestUtil;

namespace Rts.Sim.Tests;

/// <summary>(M2) Economy priorities (High / Normal / Low served in order in a stall) and the fabricator policy.</summary>
public class EcoPriorityTests
{
    /// <summary>FNV-1a over the army's economy and every unit's efficiency (bits), per tick.</summary>
    private static ulong Mix(ulong h, float v) => (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;

    private static ulong EcoHash(SimWorld w, ulong h)
    {
        var e = w.Armies[0].Eco;
        h = Mix(Mix(Mix(Mix(Mix(Mix(h, e.Mass), e.Energy), e.MassEfficiency), e.EnergyEfficiency), e.MassIncome), e.EnergyDemand);
        for (int i = 0; i < w.Units.Capacity; i++)
            if (w.Units.IsActive(i)) h = Mix(Mix(h, w.Units.Econ[i].Efficiency), w.Units.Econ[i].MassProduction);
        return h;
    }

    /// <summary>A mass + energy stall with every kind of consumer: mex (upkeep), radar, shield, factories, engineer.</summary>
    private static (Simulation Sim, UnitHandle Shield, UnitHandle[] Factories) Stall()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var c = CommanderPos(w);
        TestUtil.Spawn(sim, "uef_t1_mass_extractor", 0, NearestDeposit(w, c, DepositType.Mass));
        TestUtil.Spawn(sim, "uef_t1_radar", 0, c + new Vector2(-12, -12));
        var shield = TestUtil.Spawn(sim, "uef_t2_shield_generator", 0, c + new Vector2(12, -12));
        var f1 = TestUtil.Spawn(sim, "uef_t1_land_factory", 0, FindSite(w, "uef_t1_land_factory", c, 20, 60));
        var f2 = TestUtil.Spawn(sim, "uef_t1_land_factory", 0, FindSite(w, "uef_t1_land_factory", c, 20, 60));
        var site = FindSite(w, "uef_t1_power_generator", c, 10, 40);
        var eng = TestUtil.Spawn(sim, "uef_t1_engineer", 0, site + new Vector2(0, 4));
        sim.Step([new FactoryEnqueueCommand(0, [f1, f2], Bp("uef_t1_tank"), 5),
                  new IssueOrderCommand(0, [eng], Order.BuildAt(Bp("uef_t1_power_generator"), site), false)]);
        w.Armies[0].Eco.Energy = 0;
        w.Armies[0].Eco.Mass = 20;
        return (sim, shield, [f1, f2]);
    }

    private static ulong RunStall(EcoPriority? forced, int ticks = 200)
    {
        var (sim, _, _) = Stall();
        var w = sim.World;
        ulong h = 14695981039346656037UL;
        for (int t = 0; t < ticks; t++)
        {
            if (forced is { } p)
                for (int i = 0; i < w.Units.Capacity; i++)
                    if (w.Units.IsActive(i)) w.Units.Econ[i].Priority = p;
            sim.Step();
            h = EcoHash(w, h);
        }
        return h;
    }

    /// <summary>Every consumer in one class = the one-class (pre-M2) economy, whichever class it is; the category
    /// defaults (radar and shield High) change it. (Old numbers bit for bit: the AI reference match with every default
    /// Normal gives the pre-M2 hash, see the M2 commit.)</summary>
    [Fact]
    public void OneClassEconomyIsTheSameForEveryClass()
    {
        ulong normal = RunStall(EcoPriority.Normal);
        Assert.Equal(normal, RunStall(EcoPriority.High));
        Assert.Equal(normal, RunStall(EcoPriority.Low));
        Assert.NotEqual(normal, RunStall(null));
    }

    [Fact]
    public void DefaultsPutUpkeepConsumersHigh()
    {
        var db = TestUtil.Db;
        Assert.Equal(EcoPriority.High, EcoPriorities.DefaultFor(db[Bp("uef_t2_shield_generator")]));
        Assert.Equal(EcoPriority.High, EcoPriorities.DefaultFor(db[Bp("uef_t1_radar")]));
        Assert.Equal(EcoPriority.Normal, EcoPriorities.DefaultFor(db[Bp("uef_t1_land_factory")]));
        Assert.Equal(EcoPriority.Normal, EcoPriorities.DefaultFor(db[Bp("uef_t1_mass_extractor")]));
        Assert.Equal(EcoPriority.Normal, EcoPriorities.DefaultFor(db[Bp("uef_t2_mass_fabricator")]));
        Assert.Equal(EcoPriority.Normal, EcoPriorities.DefaultFor(db[Bp("uef_t1_engineer")]));
    }

    /// <summary>An energy stall: a High shield keeps all its power while the Low fabricator and factory share the rest;
    /// with everything Normal the same stall collapses the shield.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HighShieldKeepsPowerWhileLowConsumersStall(bool priorities)
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var c = CommanderPos(w);
        var shield = TestUtil.Spawn(sim, "uef_t2_shield_generator", 0, c + new Vector2(12, -12));
        TestUtil.Spawn(sim, "uef_t2_power_generator", 0, FindSite(w, "uef_t2_power_generator", c, 15, 60));
        var fab = TestUtil.Spawn(sim, "uef_t3_mass_fabricator", 0, FindSite(w, "uef_t3_mass_fabricator", c, 15, 60));
        var f = TestUtil.Spawn(sim, "uef_t1_land_factory", 0, FindSite(w, "uef_t1_land_factory", c, 20, 60));
        sim.Step([new FactoryEnqueueCommand(0, [f], Bp("uef_t1_tank"), 5),
                  new SetEcoPriorityCommand(0, [fab, f], priorities ? EcoPriority.Low : EcoPriority.Normal),
                  new SetEcoPriorityCommand(0, [shield], priorities ? EcoPriority.High : EcoPriority.Normal)]);
        w.Armies[0].Eco.Energy = 0;
        float worstShield = 1, bestLow = 0;
        for (int t = 0; t < 60; t++)
        {
            sim.Step();
            if (t < 5) continue;
            worstShield = MathF.Min(worstShield, w.Units.Econ[shield.Index].Efficiency);
            bestLow = MathF.Max(bestLow, w.Units.Econ[fab.Index].Efficiency);
        }
        Assert.True(bestLow < 0.5f, $"the fabricator stalls ({bestLow})");
        if (priorities)
        {
            Assert.Equal(1f, worstShield);
            Assert.True(ShieldSystem.IsUp(w, shield.Index), "the High shield stays up");
            Assert.Equal(1f, EconomySystem.EnergyEfficiencyFor(w, 0, EcoPriority.High));
            Assert.True(EconomySystem.EnergyEfficiencyFor(w, 0, EcoPriority.Low) < 0.5f);
            Assert.True(w.Units.Econ[f.Index].Efficiency < 1f, "the Low factory is throttled");
        }
        else Assert.False(ShieldSystem.IsUp(w, shield.Index), "one class: the stall collapses the shield");
    }

    [Fact]
    public void CommandIsValidatedAndOnlyTouchesOwnConsumers()
    {
        var (sim, shield, fs) = Stall();
        var w = sim.World;
        Assert.False(CommandValidation.IsWellFormed(w, new SetEcoPriorityCommand(0, [shield], (EcoPriority)7)));
        Assert.False(CommandValidation.IsWellFormed(w, new SetEcoPriorityCommand(0, null!, EcoPriority.Low)));
        Assert.False(CommandValidation.IsWellFormed(w, new SetFabricatorPolicyCommand(0, float.NaN)));
        var enemy = w.Armies[1].Commander;
        var tank = TestUtil.Spawn(sim, "uef_t1_tank", 0, CommanderPos(w) + new Vector2(5, 5));
        sim.Step([new SetEcoPriorityCommand(0, [UnitHandle.None, enemy, tank, fs[0], new UnitHandle(fs[1].Index, fs[1].Generation + 1)], EcoPriority.Low),
                  new SetFabricatorPolicyCommand(99, 0.5f)]);
        Assert.Equal(EcoPriority.Low, w.Units.Econ[fs[0].Index].Priority);
        Assert.Equal(EcoPriority.Normal, w.Units.Econ[fs[1].Index].Priority); // stale handle
        Assert.Equal(EcoPriority.Normal, w.Units.Econ[tank.Index].Priority); // cannot pause: no priority
        Assert.Equal(EcoPriorities.DefaultFor(w.BpOf(enemy.Index)), w.Units.Econ[enemy.Index].Priority);
        Assert.False(FabricatorPolicyState.TryGet(w, out _));
    }

    [Fact]
    public void SaveLoadKeepsPrioritiesAndPolicy()
    {
        var (a, shield, fs) = Stall();
        var fab = TestUtil.Spawn(a, "uef_t2_mass_fabricator", 0, FindSite(a.World, "uef_t2_mass_fabricator", CommanderPos(a.World), 15, 60));
        a.Step([new SetEcoPriorityCommand(0, fs, EcoPriority.Low), new SetFabricatorPolicyCommand(0, 0.5f)]);
        for (int t = 0; t < 20; t++) a.Step();
        Assert.True(FabricatorPolicy.Of(a.World, 0).Off, "the policy holds the fabricator paused");
        var b = WorldState.Restore(WorldState.Capture(a), a.World.Blueprints, a.World.Terrain);
        Assert.Equal(EcoPriority.Low, b.World.Units.Econ[fs[0].Index].Priority);
        Assert.Equal(EcoPriority.High, b.World.Units.Econ[shield.Index].Priority);
        Assert.Equal((0.5f, true), FabricatorPolicy.Of(b.World, 0));
        for (int t = 0; t < 60; t++)
        {
            if (t == 30) { a.World.Armies[0].Eco.Energy = a.World.Armies[0].Eco.EnergyMax; b.World.Armies[0].Eco.Energy = b.World.Armies[0].Eco.EnergyMax; }
            a.Step();
            b.Step();
            Assert.Equal(EcoHash(a.World, 0), EcoHash(b.World, 0));
        }
        Assert.True((b.World.Units.Flags[fab.Index] & UnitFlags.Paused) == 0, "resumed after load");
        Assert.True(WorldState.Capture(a).AsSpan().SequenceEqual(WorldState.Capture(b)), "serialized state differs at the end");
    }

    /// <summary>Two fabricators, threshold 0.5, band 0.1: pause below 0.5, no flapping between 0.5 and 0.6 for 50 ticks,
    /// resume at 0.6; a fabricator paused by hand stays paused.</summary>
    [Fact]
    public void FabricatorPolicyHasHysteresisAndKeepsManualPauses()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        var c = CommanderPos(w);
        var f1 = TestUtil.Spawn(sim, "uef_t2_mass_fabricator", 0, FindSite(w, "uef_t2_mass_fabricator", c, 15, 60));
        var f2 = TestUtil.Spawn(sim, "uef_t2_mass_fabricator", 0, FindSite(w, "uef_t2_mass_fabricator", c, 15, 60));
        sim.Step([new SetFabricatorPolicyCommand(0, 0.5f)]);
        bool Paused(UnitHandle h) => (w.Units.Flags[h.Index] & UnitFlags.Paused) != 0;
        void At(float frac, int n) { for (int t = 0; t < n; t++) { w.Armies[0].Eco.Energy = frac * w.Armies[0].Eco.EnergyMax; sim.Step(); } }
        At(0.7f, 5);
        Assert.False(Paused(f1) || Paused(f2));
        At(0.45f, 1);
        Assert.True(Paused(f1) && Paused(f2), "paused below the threshold");
        sim.Step([new SetPausedCommand(0, [f2], true)]); // now paused by hand: the policy forgets it
        for (int t = 0; t < 50; t++)
        {
            At(t % 2 == 0 ? 0.51f : 0.59f, 1);
            Assert.True(Paused(f1), $"no flapping inside the band (tick {t})");
        }
        At(0.6f, 1);
        Assert.False(Paused(f1), "resumed at threshold + band");
        Assert.True(Paused(f2), "the hand-paused fabricator stays paused");
        At(0.55f, 20);
        Assert.False(Paused(f1), "no new pause above the threshold");
        Assert.Equal(1f, SimCoverageOf(w, Testing.CoverageEvent.FabricatorAutoPaused) > 0 ? 1f : 0f);
        Assert.True(SimCoverageOf(w, Testing.CoverageEvent.FabricatorAutoResumed) > 0);
    }

    private static long SimCoverageOf(SimWorld w, Testing.CoverageEvent e) => Testing.SimCoverage.Of(w).Events[(int)e];

    [Fact]
    public void FabricatorPolicyWithoutFabricatorsIsANoOp()
    {
        static ulong Run(bool policy)
        {
            var (sim, _, _) = Stall();
            if (policy) sim.Step([new SetFabricatorPolicyCommand(0, 0.9f)]); else sim.Step();
            ulong h = 0;
            for (int t = 0; t < 60; t++) { sim.Step(); h = EcoHash(sim.World, h); }
            return h;
        }
        Assert.Equal(Run(false), Run(true));
    }
}
