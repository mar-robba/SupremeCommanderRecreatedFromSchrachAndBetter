using Rts.Sim.Data;

namespace Rts.Sim.Tests;

/// <summary>12b-1 roster: the Forged Alliance combat units (Broadsword, Continental, Wailer, Hoplite, Brick, Megalith).
/// Data only; the behaviour tests are in FaUnitsTests.</summary>
public class FaUnitsRosterTests
{
    private static BlueprintDb Db => TestUtil.Db;

    [Theory]
    [InlineData("uef", FactionRoles.GunshipT3, "uef_t3_heavy_gunship")]
    [InlineData("uef", FactionRoles.TransportT3, "uef_t3_transport")]
    [InlineData("cybran", FactionRoles.GunshipT3, "cybran_t3_heavy_gunship")]
    [InlineData("cybran", FactionRoles.RocketBotT2, "cybran_t2_rocket_bot")]
    [InlineData("cybran", FactionRoles.ArmoredAssaultT3, "cybran_t3_armored_assault_bot")]
    [InlineData("cybran", FactionRoles.ExpLand2, "cybran_x_megalith")]
    public void NewUnitsFillTheirRoles(string faction, string role, string id)
    {
        Assert.Equal(Db.IndexOf(id), Db.Factions.RoleBlueprint(faction, role));
        Assert.False(FactionRoles.IsRequired(role)); // optional: the AI must cope with -1
        var bp = Db[id];
        Assert.Equal(faction, bp.Faction);
        Assert.True(bp.MaxHealth > 0 && bp.Economy.BuildCostMass > 0 && bp.Economy.BuildTime > 0, id);
        Assert.Contains("fa_", bp.Visual.Shape);
        Assert.True(bp.Radius <= 3f, id); // mobile Radius sizes every unit's separation query
    }

    [Theory]
    [InlineData("uef_t3_heavy_gunship", "uef_t3_air_factory", "uef_t2_air_factory")]
    [InlineData("uef_t3_transport", "uef_t3_air_factory", "uef_t2_air_factory")]
    [InlineData("cybran_t3_heavy_gunship", "cybran_t3_air_factory", "cybran_t2_air_factory")]
    [InlineData("cybran_t2_rocket_bot", "cybran_t2_land_factory", "cybran_t1_land_factory")]
    [InlineData("cybran_t2_rocket_bot", "cybran_t3_land_factory", "cybran_t1_land_factory")]
    [InlineData("cybran_t3_armored_assault_bot", "cybran_t3_land_factory", "cybran_t2_land_factory")]
    [InlineData("cybran_x_megalith", "cybran_t3_engineer", "cybran_t2_engineer")]
    public void BuiltByTheRightBuilders(string id, string builder, string notBuilder)
    {
        Assert.Contains(Db.IndexOf(id), Db[builder].BuildIndices);
        Assert.DoesNotContain(Db.IndexOf(id), Db[notBuilder].BuildIndices);
    }

    [Fact]
    public void StatsKeepTheirRatiosToTheirKin()
    {
        foreach (string f in new[] { "uef", "cybran" })
        {
            // Heavy gunships (FAF 3810: Broadsword / Wailer 1500 mass, 6000 / 5900 HP vs Stinger 192 / 700, Renegade
            // 270 / 832): 5.5-8x the T2 gunship's cost, 7-9x its health, slower, ~4x its ground damage per second.
            var g2 = Db[Db.Factions.RoleBlueprint(f, FactionRoles.GunshipT2)];
            var g3 = Db[Db.Factions.RoleBlueprint(f, FactionRoles.GunshipT3)];
            Assert.True(g3.Has(UnitCategory.Gunship | UnitCategory.Air | UnitCategory.Tech3));
            Assert.InRange(g3.Economy.BuildCostMass / g2.Economy.BuildCostMass, 5f, 8.5f);
            Assert.InRange(g3.MaxHealth / g2.MaxHealth, 6.5f, 9f);
            Assert.True(g3.Movement.MaxSpeed < g2.Movement.MaxSpeed);
            Assert.InRange(GroundDps(g3) / GroundDps(g2), 3f, 5f);
            Assert.Contains(g3.Weapons, w => w.TargetLayers.Contains("Air")); // light anti-air
        }
        Assert.True(Db["cybran_t3_heavy_gunship"].Intel.RadarStealth);

        // Continental (FAF 3810: 4500 HP vs the C14's 1675): ~2.7x the C-14's health, a hold of 28 slots
        // (28 small / 14 medium / 7 large), a shield, FAF's two weapons (a SAM launcher, a plasma cannon).
        var c14 = Db[Db.Factions.RoleBlueprint("uef", FactionRoles.TransportT2)];
        var cont = Db["uef_t3_transport"];
        Assert.InRange(cont.MaxHealth / c14.MaxHealth, 2.4f, 3f);
        Assert.Equal(28, cont.Cargo!.Capacity);
        Assert.Equal(c14.Cargo!.Layer, cont.Cargo.Layer);
        Assert.NotNull(cont.Shield);
        Assert.True(cont.Economy.MaintenanceEnergy > 0);
        Assert.Equal(2, cont.Weapons.Length);

        // Hoplite (FAF 3810: 200 mass, 550 HP, speed 3.4, range 37 vs the Rhino's 290 / 1900 / 2.9 / 24):
        // ~0.7x a T2 tank's cost, under a third of its health, faster, ~1.5x its range.
        var rhino = Db[Db.Factions.RoleBlueprint("cybran", FactionRoles.HeavyTankT2)];
        var hop = Db["cybran_t2_rocket_bot"];
        Assert.InRange(hop.Economy.BuildCostMass / rhino.Economy.BuildCostMass, 0.6f, 0.8f);
        Assert.InRange(hop.MaxHealth / rhino.MaxHealth, 0.25f, 0.35f);
        Assert.True(hop.Movement.MaxSpeed > rhino.Movement.MaxSpeed);
        Assert.InRange(hop.Weapons[0].Range / rhino.Weapons[0].Range, 1.4f, 1.7f);

        // Brick (FAF 3810: 1280 mass, 7500 HP vs the Loyalist's 480 / 3000): ~2.7x its cost, 2.5x its health, slower,
        // longer range, amphibious with a torpedo.
        var loy = Db[Db.Factions.RoleBlueprint("cybran", FactionRoles.AssaultT3)];
        var brick = Db["cybran_t3_armored_assault_bot"];
        Assert.InRange(brick.Economy.BuildCostMass / loy.Economy.BuildCostMass, 2.4f, 2.9f);
        Assert.InRange(brick.MaxHealth / loy.MaxHealth, 2.3f, 2.7f);
        Assert.True(brick.Movement.MaxSpeed < loy.Movement.MaxSpeed);
        Assert.True(brick.Weapons[0].Range > loy.Weapons[0].Range);
        Assert.Equal(MotionLayer.Amphibious, brick.Movement.Layer);
        Assert.Contains(brick.Weapons, w => w.ProjectileVisual == "torpedo");

        // Megalith (FAF 3810: 37500 mass, 110000 HP vs the Monkeylord's 20000 / 45000): ~1.9x its cost, ~2.4x its
        // health, slower, amphibious, its cannons outrange T2 point defense,
        // a mobile factory with the T3 land factory's list.
        var ml = Db[Db.Factions.RoleBlueprint("cybran", FactionRoles.ExpLand)];
        var mega = Db["cybran_x_megalith"];
        Assert.InRange(mega.Economy.BuildCostMass / ml.Economy.BuildCostMass, 1.7f, 2.1f);
        Assert.InRange(mega.MaxHealth / ml.MaxHealth, 2.2f, 2.7f);
        Assert.True(mega.Movement.MaxSpeed < ml.Movement.MaxSpeed);
        Assert.Equal(MotionLayer.Amphibious, mega.Movement.Layer);
        Assert.True(mega.Has(UnitCategory.Experimental | UnitCategory.Factory));
        Assert.NotNull(mega.Experimental);
        foreach (string f in new[] { "uef", "cybran" })
        {
            var pd2 = Db[Db.Factions.RoleBlueprint(f, FactionRoles.PdT2)];
            Assert.True(mega.Weapons[0].Range > pd2.Weapons[0].Range && mega.Weapons[1].Range > pd2.Weapons[0].Range);
        }
        Assert.Contains(mega.Weapons, w => w.ProjectileVisual == "torpedo");
        Assert.Contains(mega.Weapons, w => w.TargetLayers.SequenceEqual(new[] { "Air" }));
        Assert.True(mega.Economy.BuildRate > 0);
        Assert.Contains(Db.IndexOf("cybran_t3_armored_assault_bot"), mega.BuildIndices);
        Assert.Contains(Db.IndexOf("cybran_t2_rocket_bot"), mega.BuildIndices);
        Assert.Contains(Db.IndexOf("cybran_t3_assault_bot"), mega.BuildIndices);
        Assert.DoesNotContain(mega.BuildIndices, b => Db[b].Has(UnitCategory.Experimental));
    }

    /// <summary>Damage per second against land, counting salvos, beam pulses, DoT pulses and rack reload (as
    /// BalanceSheetTests and tools/balance/fidelity.py do).</summary>
    private static float GroundDps(UnitBlueprint bp) => bp.Weapons.Where(w => w.TargetLayers.Contains("Land"))
        .Sum(w =>
        {
            int shots = w.Beam is { } bm ? Math.Max(1, (int)MathF.Round(bm.Duration / bm.TickInterval)) : Math.Max(1, w.Salvo?.Count ?? 1);
            return w.Damage * w.ProjectilesPerShot * shots * (w.DoT?.Pulses ?? 1) / (1f / w.RateOfFire + w.RackReload);
        });
}
