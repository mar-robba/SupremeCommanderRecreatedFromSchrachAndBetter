using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.Strategic;
using Rts.Sim.Systems;
using Rts.Sim.Testing;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M6) Separate toggles (Economy/Toggles): one ability per command, declared by the blueprint (FAF ToggleCaps),
/// beside Pause; an all-off unit pays no upkeep (Dormant); the state is saved.</summary>
public class ToggleTests
{
    /// <summary>A flat 128 map, UEF (army 0) and Cybran (army 1), both with a T3 power generator.</summary>
    private static TestWorld Flat()
    {
        var tw = TestWorld.Flat(128).Army("uef").Army("cybran");
        tw.Unit("uef_t3_power_generator", new Vector2(10, 10), 0);
        tw.Unit("cybran_t3_power_generator", new Vector2(118, 118), 1);
        return tw;
    }

    private static SetToggleCommand Toggle(UnitHandle h, ToggleKind k, bool on, int army = 0) => new(army, [h], k, on);

    [Fact]
    public void ShieldToggleDropsTheShieldAndItsUpkeepThenRaisesItAgain()
    {
        var tw = Flat();
        var gen = tw.Unit("uef_t2_shield_generator", new Vector2(40, 40));
        var tank = tw.Unit("uef_t1_tank", new Vector2(46, 40));
        var sh = StrategicState.Of(tw.W).Shield;
        Assert.True(tw.RunUntil(_ => sh[gen.Index].Up, 600) >= 0, "shield up");
        Assert.True(EconomySystem.IsActiveProducer(tw.W.Units, gen.Index));

        tw.Run(1, new SetToggleCommand(0, [gen, tank], ToggleKind.Shield, false));
        Assert.False(sh[gen.Index].Up);
        Assert.Equal(ToggleMask.Shield | ToggleMask.Dormant, tw.W.Units.ToggleOff[gen.Index]);
        Assert.Equal(ToggleMask.None, tw.W.Units.ToggleOff[tank.Index]); // no shield toggle: skipped
        Assert.Equal(UnitFlags.None, tw.W.Units.Flags[gen.Index] & UnitFlags.Paused);
        Assert.False(EconomySystem.IsActiveProducer(tw.W.Units, gen.Index)); // no upkeep
        tw.Run(30);
        Assert.False(sh[gen.Index].Up);
        tw.AssertFired(CoverageEvent.ToggleChanged);

        tw.Run(1, Toggle(gen, ToggleKind.Shield, true));
        Assert.Equal(ToggleMask.None, tw.W.Units.ToggleOff[gen.Index]);
        Assert.True(tw.RunUntil(_ => sh[gen.Index].Up, 1200) >= 0, "shield up again");
    }

    [Fact]
    public void ProductionToggleIsSeparateFromPause()
    {
        var tw = Flat();
        var mex = tw.Unit("uef_t1_mass_extractor", new Vector2(40, 40));
        tw.Run(2);
        var u = tw.W.Units;
        Assert.True(EconomySystem.IsActiveProducer(u, mex.Index));

        tw.Run(1, Toggle(mex, ToggleKind.Production, false));
        Assert.False(EconomySystem.IsActiveProducer(u, mex.Index));
        // Pause and unpause leave the toggle off; switching it on again restores production.
        tw.Run(1, new SetPausedCommand(0, [mex], true));
        tw.Run(1, new SetPausedCommand(0, [mex], false));
        Assert.False(EconomySystem.IsActiveProducer(u, mex.Index));
        Assert.Equal(ToggleMask.Production | ToggleMask.Dormant, u.ToggleOff[mex.Index]);
        tw.Run(1, Toggle(mex, ToggleKind.Production, true));
        Assert.True(EconomySystem.IsActiveProducer(u, mex.Index));
        // Pause still switches everything off.
        tw.Run(1, new SetPausedCommand(0, [mex], true));
        Assert.False(EconomySystem.IsActiveProducer(u, mex.Index));
    }

    [Fact]
    public void StealthAndCloakTogglesSwitchTheirBitsOnly()
    {
        var tw = Flat();
        var scout = tw.Unit("cybran_t1_scout", new Vector2(80, 80), 1);
        var field = tw.Unit("cybran_t2_stealth_field_generator", new Vector2(90, 90), 1);
        tw.Run(5);
        var w = tw.W;
        Assert.NotEqual(UnitStatus.None, StealthSystem.StatusOf(w, scout.Index, 1) & UnitStatus.Cloaked);
        Assert.NotEqual(UnitStatus.None, StealthSystem.StatusOf(w, field.Index, 1) & UnitStatus.StealthField);

        // Stealth on the scout: it has no stealth toggle (cloak only), nothing changes.
        tw.Run(2, Toggle(scout, ToggleKind.Stealth, false, 1), Toggle(field, ToggleKind.Stealth, false, 1));
        Assert.NotEqual(UnitStatus.None, StealthSystem.StatusOf(w, scout.Index, 1) & UnitStatus.Cloaked);
        Assert.Equal(UnitStatus.None, StealthSystem.StatusOf(w, field.Index, 1) & UnitStatus.StealthField);
        tw.Run(2, Toggle(scout, ToggleKind.Cloak, false, 1));
        Assert.Equal(UnitStatus.None, StealthSystem.StatusOf(w, scout.Index, 1) & UnitStatus.Cloaked);
        // Another army cannot switch them.
        tw.Run(2, Toggle(field, ToggleKind.Stealth, true, 0));
        Assert.Equal(UnitStatus.None, StealthSystem.StatusOf(w, field.Index, 1) & UnitStatus.StealthField);
        tw.Run(2, Toggle(field, ToggleKind.Stealth, true, 1));
        Assert.NotEqual(UnitStatus.None, StealthSystem.StatusOf(w, field.Index, 1) & UnitStatus.StealthField);
    }

    [Fact]
    public void IntelToggleSwitchesTheRadarOff()
    {
        var tw = Flat();
        var radar = tw.Unit("uef_t1_radar", new Vector2(30, 30));
        var tank = tw.Unit("cybran:tank_t1", new Vector2(100, 30), 1); // 70 away: radar range, out of vision
        tw.Run(20);
        var w = tw.W;
        Assert.True(w.Intel.IsBlip(0, tank.Index));
        tw.Run(20, Toggle(radar, ToggleKind.Intel, false));
        Assert.False(w.Intel.IsBlip(0, tank.Index));
        Assert.False(EconomySystem.IsActiveProducer(w.Units, radar.Index)); // its only ability: no upkeep
        tw.Run(20, Toggle(radar, ToggleKind.Intel, true));
        Assert.True(w.Intel.IsBlip(0, tank.Index));
    }

    [Fact]
    public void AUnitWithAnotherAbilityStillOnKeepsPayingUpkeep()
    {
        var tw = Flat();
        var frigate = tw.Unit("uef_t1_frigate", new Vector2(40, 40)); // jammer + radar, only the jammer toggles
        tw.Run(1, Toggle(frigate, ToggleKind.Jamming, false));
        Assert.Equal(ToggleMask.Jamming, tw.W.Units.ToggleOff[frigate.Index]);
        Assert.True(EconomySystem.IsActiveProducer(tw.W.Units, frigate.Index));
    }

    [Fact]
    public void ToggleStateSurvivesSaveAndLoad()
    {
        var tw = Flat();
        var gen = tw.Unit("uef_t2_shield_generator", new Vector2(40, 40));
        var radar = tw.Unit("uef_t1_radar", new Vector2(30, 30));
        tw.Run(2, Toggle(gen, ToggleKind.Shield, false), Toggle(radar, ToggleKind.Intel, false));
        var copy = tw.SaveAndLoad();
        Assert.Equal(ToggleMask.Shield | ToggleMask.Dormant, copy.World.Units.ToggleOff[gen.Index]);
        Assert.Equal(ToggleMask.Intel | ToggleMask.Dormant, copy.World.Units.ToggleOff[radar.Index]);
        tw.AssertSaveRoundTrip(40, every: 10);
    }

    [Fact]
    public void DeclaredTogglesMatchAbilitiesTheUnitHas()
    {
        int with = 0;
        foreach (var bp in TestUtil.Db.All)
        {
            if (bp.Toggles.Length == 0) continue;
            with++;
            Assert.True((bp.ToggleMask & ~bp.ToggleAbilities) == ToggleMask.None, $"{bp.Id}: a toggle without its ability");
            Assert.Equal(bp.Toggles.Length, bp.Toggles.Distinct().Count());
        }
        Assert.True(with >= 40, $"{with} units with toggles");
        Assert.Empty(TestUtil.Db["uef_t1_tank"].Toggles); // default: none (Pause only)
    }
}
