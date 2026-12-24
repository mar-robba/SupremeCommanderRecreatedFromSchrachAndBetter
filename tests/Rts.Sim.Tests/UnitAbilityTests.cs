using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Strategic;
using Rts.Sim.World;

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
        var seen = new Rts.Sim.Snapshot.SimSnapshot();
        t.Sim.WriteSnapshot(seen, 1);
        Assert.False(seen.TryGetUnit(mole.Index, mole.Generation, out _), "what the enemy's client gets does not hold it");
        t.Sim.WriteSnapshot(seen, 0);
        Assert.True(seen.TryGetUnit(mole.Index, mole.Generation, out var own) && (own.Status & Rts.Sim.Snapshot.UnitStatus.Cloaked) != 0, "the owner sees it, cloaked");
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
    /// <summary>A hand-made world whose east half (x &gt;= 100) is sea, 10 deep.</summary>
    private static TestWorld Sea(string a, string b) => TestWorld.Flat(256).Water(100, 0, 256, 256, 10).Army(a).Army(b).ClearProps();

    [Theory]
    [InlineData("uef", "cybran")]
    [InlineData("cybran", "uef")]
    public void DestroyerShootsAircraftWithFafPriorities(string faction, string enemy)
    {
        var bp = TestWorld.Db[TestWorld.Bp(faction + ":" + FactionRoles.DestroyerT2)];
        var aa = bp.Weapons.Single(x => x.TargetLayers.Contains("Air") && x.Damage > 0);
        Assert.Equal("Tech3 Bomber", aa.TargetPriorities[0]);
        var t = Sea(faction, enemy);
        t.Unit(faction + ":" + FactionRoles.DestroyerT2, new Vector2(180, 128));
        var gunship = t.Unit(enemy + ":" + FactionRoles.GunshipT2, new Vector2(190, 140), army: 1);
        float hp = t.W.Units.Health[gunship.Index];
        t.RunUntil(w => !w.Units.IsActive(gunship) || w.Units.Health[gunship.Index] < hp, 150);
        Assert.True(!t.W.Units.IsActive(gunship) || t.W.Units.Health[gunship.Index] < hp, "the destroyer's AA hit the gunship");
    }

    [Theory]
    [InlineData("uef:" + FactionRoles.CruiserT2)]
    [InlineData("uef:" + FactionRoles.BattleshipT3)]
    [InlineData("cybran:" + FactionRoles.BattleshipT3)] // the Galaxy: slotless defence (WeaponIndex -1, four weapons)
    public void ShipMissileDefenceShootsDownATacticalMissile(string ship)
    {
        var md = TestWorld.Db[TestWorld.Bp(ship)].MissileDefense;
        Assert.NotNull(md);
        Assert.Equal(InterceptKind.Tactical, md!.Intercepts);
        var t = Sea("cybran", ship.Split(':')[0]);
        var tml = t.Unit("cybran:" + FactionRoles.Tml, new Vector2(40, 128));
        var target = t.Unit(ship, new Vector2(170, 128), army: 1);
        t.Run(1);
        SiloSystem.SetStock(t.W, tml.Index, 1);
        t.Order([tml], Order.LaunchAt(t.W.Units.Pos[target.Index]));
        t.Run(400);
        t.AssertFired(Testing.CoverageEvent.MissileLaunched).AssertFired(Testing.CoverageEvent.MissileIntercepted);
        t.AssertNotFired(Testing.CoverageEvent.MissileDetonated);
    }

    [Fact]
    public void SirenAndFatboyStageAircraft()
    {
        var db = TestWorld.Db;
        Assert.Equal(CargoLayer.Air, db[TestWorld.Bp("cybran:" + FactionRoles.CruiserT2)].Cargo!.Layer);
        Assert.Equal(CargoLayer.Air, db[TestWorld.Bp("uef:" + FactionRoles.ExpLand)].Cargo!.Layer);
        Assert.False(db[TestWorld.Bp("uef:" + FactionRoles.ExpLand)].Cargo!.KeepDocked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeployedTrebuchetFiresAndAMovingOneDoesNot(bool moving)
    {
        var spec = "cybran:" + FactionRoles.ArtilleryT3;
        var bp = TestWorld.Db[TestWorld.Bp(spec)];
        Assert.NotNull(bp.Deploy);
        Assert.True(bp.Weapons[0].RequiresDeploy);
        var t = Duel();
        var art = t.Unit(spec, new Vector2(30, 64));
        var target = t.Unit("uef:pgen_t1", new Vector2(95, 64), army: 1);
        t.Unit("cybran:scout_t1", new Vector2(90, 80)); // a spotter: the target is beyond the artillery's own vision
        float hp = t.W.Units.Health[target.Index];
        if (moving) t.Order([art], Order.MoveTo(new Vector2(30, 4)));
        var start = t.W.Units.Pos[art.Index];
        t.Run(moving ? 120 : 250);
        if (moving)
        {
            Assert.True(Vector2.Distance(start, t.W.Units.Pos[art.Index]) > 3, "it moved");
            Assert.Equal(hp, t.W.Units.Health[target.Index]);
        }
        else Assert.True(t.W.Units.Health[target.Index] < hp, "deployed, it fired");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoyalistDeflectsATacticalMissileBackToItsLauncher(bool launcherDead)
    {
        var md = TestWorld.Db[TestWorld.Bp("cybran:assault_t3")].MissileDefense;
        Assert.True(md is { Redirect: true, WeaponIndex: -1 });
        var t = TestWorld.Flat(256).Army("uef").Army("cybran").ClearProps();
        var tml = t.Unit("uef:" + FactionRoles.Tml, new Vector2(40, 128));
        var loyalist = t.Unit("cybran:assault_t3", new Vector2(150, 128), army: 1);
        t.Run(1);
        SiloSystem.SetStock(t.W, tml.Index, 1);
        t.Order([tml], Order.LaunchAt(t.W.Units.Pos[loyalist.Index]));
        var s = StrategicState.Of(t.W);
        int Missile() => s.Missiles.FirstOrDefault(p => s.Role[p] == MissileRole.Tactical && t.W.Projectiles.Alive[p], -1);
        Assert.True(t.RunUntil(w => Missile() >= 0, 50) >= 0, "launched");
        int m = Missile();
        if (launcherDead) t.W.KillUnit(tml.Index, UnitHandle.None);
        Assert.True(t.RunUntil(w => t.Events(Testing.CoverageEvent.MissileDeflected) > 0, 400) >= 0, "deflected");
        if (launcherDead)
        {
            Assert.Equal(-1, Missile());
            t.AssertNotFired(Testing.CoverageEvent.MissileDetonated);
            return;
        }
        var P = t.W.Projectiles;
        Assert.True(P.Alive[m]);
        Assert.Equal(1, P.Army[m]);
        Assert.Equal(loyalist, P.Source[m]);
        Assert.True(Vector2.Distance(new Vector2(P.TargetPos[m].X, P.TargetPos[m].Z), t.W.Units.Pos[tml.Index]) < 1f, "aimed at the launcher");
        float hp = t.W.Units.Health[tml.Index];
        t.RunUntil(w => !w.Units.IsActive(tml) || w.Units.Health[tml.Index] < hp, 400);
        Assert.True(!t.W.Units.IsActive(tml) || t.W.Units.Health[tml.Index] < hp, "the launcher took its own missile");
        Assert.Equal(1, t.Events(Testing.CoverageEvent.MissileDeflected));
    }

    [Fact]
    public void CybranNukeStunsTheOuterRing()
    {
        var sb = TestWorld.Db[TestWorld.Bp("cybran:nuke_silo")].Silo!;
        Assert.Equal(40, sb.StunRadius);
        Assert.Equal(15, sb.StunDuration);
        var t = TestWorld.Flat(256).Army("cybran").Army("uef").ClearProps();
        var art = t.Unit("uef:" + FactionRoles.ArtilleryT3, new Vector2(164, 128), army: 1);
        t.Run(1);
        Assert.True(StrategicApi.LaunchNuke(t.W, 0, new Vector2(20, 20), new Vector2(128, 128)) >= 0);
        Assert.True(t.RunUntil(w => t.Events(Testing.CoverageEvent.MissileDetonated) > 0, 900) >= 0, "detonated");
        t.Run(2);
        Assert.True(t.W.Units.IsActive(art), "outside the inner ring it survives");
        Assert.True(EmpStun.IsStunned(t.W, art.Index), "and is stunned");
    }

    [Fact]
    public void NoBlueprintHasMoreWeaponsThanTheUnitStoreHolds()
    {
        // CombatCatalog / UnitStore keep MaxWeapons weapon slots per unit: a fifth weapon would be silently dropped.
        foreach (var bp in TestWorld.Db.All)
            Assert.True(bp.Weapons.Length <= UnitStore.MaxWeapons, $"{bp.Id}: {bp.Weapons.Length} weapons > {UnitStore.MaxWeapons}");
    }
}
