using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Data;
using Rts.Sim.Strategic;

namespace Rts.Sim.Tests;

/// <summary>(U5) Abilities restored on existing units at FAF 3810 numbers: personal shields, EMP weapons, ships' AA and
/// missile defence, stealth and cloak, deploying artillery, missile deflection. Units by faction role (hard rule 10).</summary>
public class UnitAbilityTests
{
    private static TestWorld Duel() => TestWorld.Flat(128).Army("uef").Army("cybran").ClearProps();

    [Fact]
    public void TitanPersonalShieldAbsorbsShotsBeforeItsHull()
    {
        var bp = TestWorld.Db[TestWorld.Bp("uef:assault_t3")];
        Assert.NotNull(bp.Shield);
        var t = Duel();
        var titan = t.Unit("uef:assault_t3", new Vector2(60, 64));
        t.Unit("cybran:tank_t1", new Vector2(72, 64), army: 1, heading: MathF.PI);
        t.RunUntil(w => StrategicState.Of(w).Shield[titan.Index].Hp < bp.Shield!.MaxHealth, 200);
        var s = StrategicState.Of(t.W).Shield[titan.Index];
        Assert.True(s.Hp < bp.Shield!.MaxHealth, "the shield took the hits");
        Assert.Equal(bp.MaxHealth, t.W.Units.Health[titan.Index]);
    }

    [Fact]
    public void LoyalistStunsTech2ButNotTech3()
    {
        var wb = TestWorld.Db[TestWorld.Bp("cybran:assault_t3")].Weapons[0];
        Assert.True(wb.StunDuration > 0 && wb.StunMaxTech == 2);
        var t = Duel();
        t.Unit("cybran:assault_t3", new Vector2(60, 64));
        var tank = t.Unit("uef:heavy_tank_t2", new Vector2(76, 64), army: 1, heading: MathF.PI);
        t.RunUntil(w => EmpStun.IsStunned(w, tank.Index), 150);
        Assert.True(EmpStun.IsStunned(t.W, tank.Index), "a T2 tank hit by the Loyalist is stunned");
        Assert.False(EmpStun.CanBeStunned(TestWorld.Db[TestWorld.Bp("uef:assault_t3")], wb.StunMaxTech), "T3 is immune");
    }

    [Fact]
    public void MoleIsCloakedFromVisionAndSeenByOmni()
    {
        Assert.True(TestWorld.Db[TestWorld.Bp("cybran:scout_t1")].Intel.Cloak);
        var t = TestWorld.Flat(256).Army("cybran").Army("uef").ClearProps();
        t.Unit("cybran:pgen_t1", new Vector2(30, 30));
        t.Unit("uef:pgen_t3", new Vector2(30, 220), army: 1); // the omni's upkeep
        var mole = t.Unit("cybran:scout_t1", new Vector2(120, 128));
        t.Unit("uef:tank_t1", new Vector2(112, 128), army: 1);
        t.Run(20);
        Assert.False(t.W.Intel.IsVisible(1, mole.Index), "cloaked: not seen by the tank beside it");
        Assert.False(t.W.Intel.IsDetected(1, mole.Index));
        t.Unit("uef:omni_t3", new Vector2(80, 128), army: 1);
        t.Run(5);
        Assert.True(t.W.Intel.IsVisible(1, mole.Index), "omni + vision reveal the Mole");
    }

    [Fact]
    public void CybranStealthAndJammerDataAtFafNumbers()
    {
        var db = TestWorld.Db;
        foreach (var role in new[] { FactionRoles.AirSuperiorityT3, FactionRoles.StratBomberT3, FactionRoles.SpyPlaneT3, FactionRoles.ExpAir })
            Assert.True(db[TestWorld.Bp("cybran:" + role)].Intel.RadarStealth, role);
        var monkey = db.All.First(b => b.Intel.StealthFieldRadius > 0 && b.Has(UnitCategory.Experimental));
        Assert.Equal(28, monkey.Intel.StealthFieldRadius);
        foreach (var role in new[] { FactionRoles.FrigateT1, FactionRoles.GunshipT3, FactionRoles.StratBomberT3, FactionRoles.SpyPlaneT3, FactionRoles.SonarT3 })
            Assert.True(db[TestWorld.Bp("uef:" + role)].Intel.JamBlips > 0, role);
    }
}
