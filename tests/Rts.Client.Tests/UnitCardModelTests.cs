using Rts.Client.UI;
using Rts.Sim.Data;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(I4) The pure unit card: numbers equal to hand-computed values (DPS = the balance tools' rule: damage ×
/// projectiles × salvo shots or beam pulses × DoT pulses over 1 / RateOfFire + RackReload), every blueprint builds a
/// card, the cache returns the same object, the compare rows.</summary>
public class UnitCardModelTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static UnitCardModel Card(string id) => UnitCardModel.For(Db, Db.IndexOf(id));

    [Fact]
    public void UefT1TankMatchesHandComputedNumbers()
    {
        var c = Card("uef_t1_tank"); // 24 dmg, 1 shot/s; 300 HP, 56 mass
        Assert.Equal(24f, c.Dps, 3);
        Assert.Single(c.Weapons);
        Assert.Equal(24f, c.Weapons[0].Dps, 3);
        Assert.Equal(1f, c.Weapons[0].Cycle, 4);
        Assert.Equal("Surface", c.Weapons[0].Target);
        Assert.Equal(56f / 24f, c.MassPerDps, 3);
        Assert.Equal(56f / 300f, c.MassPerHealth, 4);
        Assert.Equal("T1", c.TierLabel);
        // The enemy faction's T1 tank by role (Cybran assault bot, 270 HP): 270 / 24 = 11.25 s.
        Assert.Equal(270f / 24f, c.KillT1TankSeconds, 3);
        Assert.NotNull(c.KillLine);
    }

    [Fact]
    public void CybranAssaultBotKillsTheUefTankByRole()
    {
        var c = Card("cybran_t1_assault_bot"); // 8 dmg × 3.333/s
        Assert.Equal(8f * 3.333f, c.Dps, 3);
        Assert.Equal(300f / (8f * 3.333f), c.KillT1TankSeconds, 3); // uef T1 tank 300 HP
    }

    [Fact]
    public void SalvoBomberCountsTheWholeSalvoPerCycle()
    {
        var c = Card("cybran_t1_bomber"); // 50 dmg, salvo 6, RoF 0.2 → 300 / 5 s
        Assert.Equal(60f, c.Dps, 3);
        Assert.Equal(6, c.Weapons[0].Shots);
        Assert.Equal("50 × 6", c.Weapons[0].DamageText);
        Assert.Equal(5f, c.Weapons[0].Cycle, 4);
    }

    [Fact]
    public void BeamAndMultiWeaponExperimentalSumsEveryWeapon()
    {
        var c = Card("cybran_x_monkeylord");
        // beam 400 × 10 pulses / 1 s; 150 × 2 at 1.428/s; AA 40 × 2 at 0.5/s; torpedo 50 at 0.25/s
        float expected = 4000f + 300f * 1.428f + 40f + 12.5f;
        Assert.Equal(expected, c.Dps, 1);
        Assert.Equal(4, c.Weapons.Length);
        Assert.Equal(10, c.Weapons[0].Shots);
        // Against a land tank only the two surface weapons hit.
        var tank = Db[Db.IndexOf("uef_t1_tank")];
        Assert.Equal(4000f + 300f * 1.428f, UnitCardModel.DpsAgainst(Db, Db[c.BpIndex], tank), 1);
        Assert.Equal("Experimental", c.ArmorClass);
    }

    [Fact]
    public void DotSubAndRackReloadTransport()
    {
        Assert.Equal(10f * 3 * 5 / 4f, Card("cybran_t1_sub").Dps, 3); // salvo 3 × DoT 5 pulses, 1 / 0.25 s
        var t = Card("cybran_t2_transport"); // 4 × 3 proj / (1/3.333 + 1 rack reload) + 12 × 3.333
        Assert.Equal(12f / (1f / 3.333f + 1f) + 12f * 3.333f, t.Dps, 2);
        Assert.Equal(-1f, UnitCardModel.KillSeconds(Db, Db[Db.IndexOf("cybran_t1_sub")], Db[Db.IndexOf("uef_t1_tank")])); // torpedoes miss land
    }

    [Fact]
    public void EveryBlueprintBuildsACardAndTheCacheKeepsIt()
    {
        Assert.True(Db.Factions.Count >= 2);
        for (int i = 0; i < Db.Count; i++)
        {
            var c = UnitCardModel.For(Db, i);
            Assert.Same(c, UnitCardModel.For(Db, i));
            Assert.False(float.IsNaN(c.Dps) || float.IsInfinity(c.Dps), Db[i].Id);
            Assert.NotEmpty(c.Rows);
            Assert.Equal(UnitCardModel.TotalDps(Db[i]), c.Dps, 2);
        }
    }

    [Fact]
    public void CompareListsTheDifferencesWithTheBetterSide()
    {
        int a = Db.IndexOf("uef_t1_tank"), b = Db.IndexOf("cybran_t1_assault_bot");
        var rows = UnitCardModel.Compare(Db, a, b);
        Assert.Same(rows, UnitCardModel.Compare(Db, a, b));
        var hp = Assert.Single(rows, r => r.Label == "HP");
        Assert.Equal(-1, hp.Better); // 300 > 270: a is better
        var dps = Assert.Single(rows, r => r.Label == "DPS");
        Assert.Equal(1, dps.Better);
        Assert.DoesNotContain(rows, r => r.A == r.B); // equal as shown = no row (kill times 11.25 s vs 11.2512 s)
    }
    [Fact]
    public void MatchupRatioIsEqualMassLanchesterAndSymmetric()
    {
        var a = Db[Db.IndexOf("uef_t1_tank")];
        var b = Db[Db.IndexOf("cybran_t1_assault_bot")];
        // Equal mass (56 each): 24 DPS × 300 HP against 26.67 DPS × 270 HP = 7200 / 7200 -> about 1.
        float r = UnitMatchups.Ratio(Db, a, b);
        Assert.InRange(r, 0.95f, 1.05f);
        Assert.Equal(1f / r, UnitMatchups.Ratio(Db, b, a), 3);
        // Neither beats nor is beaten by the other.
        var res = UnitMatchups.For(Db, Db.IndexOf("uef_t1_tank"));
        Assert.DoesNotContain(res.Beats, m => m.Bp == Db.IndexOf("cybran_t1_assault_bot"));
        Assert.DoesNotContain(res.BeatenBy, m => m.Bp == Db.IndexOf("cybran_t1_assault_bot"));
    }

    [Fact]
    public void EveryBlueprintBuildsAMatchupResultAndTheCacheKeepsIt()
    {
        for (int i = 0; i < Db.Count; i++)
        {
            var res = UnitMatchups.For(Db, i);
            Assert.Same(res, UnitMatchups.For(Db, i));
            Assert.True(res.Beats.Length <= 5 && res.BeatenBy.Length <= 5);
            Assert.All(res.Beats, m => Assert.True(m.Ratio >= UnitMatchups.BeatsAt));
            Assert.All(res.BeatenBy, m => Assert.True(m.Ratio <= UnitMatchups.BeatenAt));
            // Only the enemy faction's units, never the unit's own faction.
            Assert.All(res.Beats, m => Assert.NotEqual(Db[i].Faction, Db[m.Bp].Faction));
        }
        // Land units never list ships (they do not meet), but they do list aircraft.
        var loyalist = UnitMatchups.For(Db, Db.IndexOf("cybran_t3_assault_bot"));
        Assert.All(loyalist.Beats.Concat(loyalist.BeatenBy), m => Assert.NotEqual(MotionLayer.Water, Db[m.Bp].Movement.Layer));
        Assert.True(UnitMatchups.Meet(Db[Db.IndexOf("uef_t1_tank")], Db[Db.IndexOf("cybran_t1_bomber")]));
        Assert.Equal("×0.04", UnitMatchups.RatioText(0.04f));
        Assert.Equal("×2.4", UnitMatchups.RatioText(2.4f));
        Assert.Equal("unanswered", UnitMatchups.RatioText(float.PositiveInfinity));
        // A T1 tank has some matchup on the other side (both lists empty would mean the estimate found nothing).
        var t = UnitMatchups.For(Db, Db.IndexOf("uef_t1_tank"));
        Assert.True(t.Beats.Length + t.BeatenBy.Length > 0);
    }
}
