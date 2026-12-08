using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M5) FAF veterancy (Combat/Veterancy): experience = victim mass × damage share, one level per kill at most,
/// thresholds from VeteranMass / the tech multipliers, old saves converted from kill counts.</summary>
public class VeterancyShareTests
{
    private static (TestWorld tw, UnitHandle a, UnitHandle b, UnitHandle victim) Three(string victimSpec = "cybran:assault_t3")
    {
        var tw = TestWorld.Flat(128);
        var a = tw.Unit("uef:tank_t1", new Vector2(20, 20));
        var b = tw.Unit("uef:tank_t1", new Vector2(20, 30));
        var victim = tw.Unit(victimSpec, new Vector2(100, 100), 1);
        tw.Run(1);
        return (tw, a, b, victim);
    }

    [Fact]
    public void ExperienceIsTheVictimMassSplitByDamage()
    {
        var (tw, a, b, victim) = Three();
        var w = tw.W;
        float hp = w.Units.Health[victim.Index];
        float mass = w.BpOf(victim.Index).Economy.BuildCostMass;
        var own = tw.Unit("uef:tank_t1", new Vector2(20, 40));
        DamageSystem.Apply(w, victim.Index, hp * 0.6f, a);
        DamageSystem.Apply(w, victim.Index, hp * 0.1f, own); // a third army-0 damager: an enemy of the victim, counts
        DamageSystem.Apply(w, victim.Index, hp * 0.3f + 1, b); // the killing blow
        Assert.False(w.Units.IsActive(victim));
        // Shares: a 0.6, own 0.1, b 0.3 (+1 HP): each capped at one level's gap (2 x a T1 tank's mass).
        float gap = Veterancy.Threshold(w.BpOf(a.Index), 1);
        float total = hp + 1;
        Assert.Equal(MathF.Min(gap, mass * hp * 0.6f / total), w.Units.VetExperience[a.Index], 2);
        Assert.Equal(MathF.Min(gap, mass * (hp * 0.3f + 1) / total), w.Units.VetExperience[b.Index], 2);
        Assert.Equal(1, w.Units.Kills[b.Index]);
        Assert.Equal(0, w.Units.Kills[a.Index]);
        tw.AssertFired(Testing.CoverageEvent.VeterancyShared);
    }

    [Fact]
    public void FriendlyDamageAndDeadDamagersGetNothing()
    {
        var (tw, a, b, victim) = Three("cybran:tank_t1");
        var w = tw.W;
        var friend = tw.Unit("cybran:tank_t1", new Vector2(90, 90), 1);
        float hp = w.Units.Health[victim.Index];
        DamageSystem.Apply(w, victim.Index, hp * 0.5f, friend); // own army: not recorded
        DamageSystem.Apply(w, victim.Index, hp * 0.25f, b);
        w.KillUnit(b.Index, UnitHandle.None);
        DamageSystem.Apply(w, victim.Index, hp, a);
        Assert.False(w.Units.IsActive(victim));
        Assert.Equal(0f, w.Units.VetExperience[friend.Index]);
        float mass = w.BpOf(victim.Index).Economy.BuildCostMass;
        float aDealt = MathF.Min(hp, Veterancy.MaxHealth(w.BpOf(victim.Index), 0));
        Assert.Equal(mass * aDealt / (hp * 0.25f + aDealt), w.Units.VetExperience[a.Index], 2); // b's share is lost
    }

    [Fact]
    public void OneKillGivesAtMostOneLevel()
    {
        var (tw, a, _, victim) = Three("cybran:assault_t3");
        var w = tw.W;
        var bp = w.BpOf(a.Index);
        Assert.True(w.BpOf(victim.Index).Economy.BuildCostMass > Veterancy.Threshold(bp, 3)); // worth 3+ levels
        DamageSystem.Apply(w, victim.Index, 1e6f, a);
        Assert.Equal(1, Veterancy.Level(w, a.Index));
        Assert.Equal(Veterancy.Threshold(bp, 1), w.Units.VetExperience[a.Index], 2);
    }

    [Fact]
    public void ThresholdsFollowFafTechMultipliersAndVeteranMass()
    {
        var db = TestWorld.Db;
        var t1 = db[TestWorld.Bp("uef:tank_t1")];
        var t2 = db[TestWorld.Bp("uef:heavy_tank_t2")];
        var t3 = db[TestWorld.Bp("uef:assault_t3")];
        Assert.Equal(3 * 2f * t1.Economy.BuildCostMass, Veterancy.Threshold(t1, 3), 2);
        Assert.Equal(3 * 1.5f * t2.Economy.BuildCostMass, Veterancy.Threshold(t2, 3), 2);
        Assert.Equal(3 * 1.25f * t3.Economy.BuildCostMass, Veterancy.Threshold(t3, 3), 2);
        var acu = db[db.Factions.CommanderOf("uef")];
        Assert.Equal([1000f, 1250f, 1750f, 2500f, 3500f], acu.VeteranMass); // FAF 3810 ACU
        Assert.Equal(1000f + 1250f + 1750f, Veterancy.Threshold(acu, 3), 2);
    }

    [Fact]
    public void OldSaveKillCountsConvertToLevels()
    {
        var tw = TestWorld.Flat(64);
        var t = tw.Unit("uef:tank_t1", new Vector2(20, 20));
        var w = tw.W;
        w.Units.Kills[t.Index] = 7; // old rule: 3 per level for T1 = level 2
        w.Units.VetFromKills = true;
        var report = new Persistence.SaveMigrationReport();
        Veterancy.MigrateKills(w, report);
        Assert.Equal(2, Veterancy.Level(w, t.Index));
        Assert.Equal(Veterancy.Threshold(w.BpOf(t.Index), 2), w.Units.VetExperience[t.Index]);
        Assert.False(w.Units.VetFromKills);
    }

    [Fact]
    public void LedgerAndLevelsSurviveSaveLoad()
    {
        var (tw, a, _, victim) = Three();
        var w = tw.W;
        DamageSystem.Apply(w, victim.Index, w.Units.Health[victim.Index] * 0.5f, a);
        Veterancy.SetLevel(w, a.Index, 2);
        var copy = tw.SaveAndLoad();
        Assert.Equal(2, Veterancy.Level(copy.World, a.Index));
        Assert.True(VetLedger.TryGet(copy.World, out var l) && l.Hits[victim.Index]!.Count == 1);
        tw.AssertSaveRoundTrip(20);
    }
}
