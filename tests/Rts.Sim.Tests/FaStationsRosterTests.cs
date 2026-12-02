using Rts.Sim.Data;
using Rts.Sim.Systems;

namespace Rts.Sim.Tests;

/// <summary>12b-2 roster: the engineering stations (UEF Kennel, Cybran Hive), the Novax center and its satellite.
/// Data only; the behaviour tests are in StationTests and NovaxTests.</summary>
public class FaStationsRosterTests
{
    private static BlueprintDb Db => TestUtil.Db;
    private static UnitBlueprint Role(string faction, string role) => Db[Db.Factions.RoleBlueprint(faction, role)];

    [Theory]
    [InlineData("uef", FactionRoles.EngStationT2, "uef_t2_engineering_station")]
    [InlineData("uef", FactionRoles.EngStationT3, "uef_t3_engineering_station")]
    [InlineData("uef", FactionRoles.ExpSatellite, "uef_x_novax_center")]
    [InlineData("uef", FactionRoles.OrbitalSatellite, "uef_x_novax_satellite")]
    [InlineData("cybran", FactionRoles.EngStationT1, "cybran_t1_engineering_station")]
    [InlineData("cybran", FactionRoles.EngStationT2, "cybran_t2_engineering_station")]
    [InlineData("cybran", FactionRoles.EngStationT3, "cybran_t3_engineering_station")]
    public void NewUnitsFillTheirRoles(string faction, string role, string id)
    {
        Assert.Equal(Db.IndexOf(id), Db.Factions.RoleBlueprint(faction, role));
        Assert.False(FactionRoles.IsRequired(role)); // optional: the AI must cope with -1
        var bp = Db[id];
        Assert.Equal(faction, bp.Faction);
        Assert.True(bp.MaxHealth > 0 && bp.Economy.BuildCostMass > 0 && bp.Economy.BuildTime > 0, id);
        Assert.Contains("fa_", bp.Visual.Shape);
    }

    [Fact]
    public void RolesAFactionLacksAreMinusOne()
    {
        Assert.Equal(-1, Db.Factions.RoleBlueprint("uef", FactionRoles.EngStationT1)); // the Kennel starts at T2
        Assert.Equal(-1, Db.Factions.RoleBlueprint("cybran", FactionRoles.ExpSatellite));
        Assert.Equal(-1, Db.Factions.RoleBlueprint("cybran", FactionRoles.OrbitalSatellite));
    }

    [Theory]
    [InlineData("uef_t2_engineering_station", "uef_t2_engineer", "uef_t1_engineer")]
    [InlineData("uef_t2_engineering_station", "uef_t3_engineer", "uef_commander")]
    [InlineData("cybran_t1_engineering_station", "cybran_t1_engineer", "cybran_t1_land_factory")]
    [InlineData("cybran_t1_engineering_station", "cybran_commander", "uef_t1_engineer")]
    [InlineData("cybran_t1_engineering_station", "cybran_t3_engineer", "uef_t3_engineer")]
    [InlineData("uef_x_novax_center", "uef_t3_engineer", "uef_t2_engineer")]
    public void BuiltByTheRightBuilders(string id, string builder, string notBuilder)
    {
        Assert.Contains(Db.IndexOf(id), Db[builder].BuildIndices);
        Assert.DoesNotContain(Db.IndexOf(id), Db[notBuilder].BuildIndices);
    }

    [Fact]
    public void UpgradeChainsAndWhatNobodyBuilds()
    {
        // Kennel T2 -> T3, Hive T1 -> T2 -> T3; the end of each chain upgrades no further.
        Assert.Equal(Db.IndexOf("uef_t3_engineering_station"), Db["uef_t2_engineering_station"].UpgradesToIndex);
        Assert.Equal(-1, Db["uef_t3_engineering_station"].UpgradesToIndex);
        Assert.Equal(Db.IndexOf("cybran_t2_engineering_station"), Db["cybran_t1_engineering_station"].UpgradesToIndex);
        Assert.Equal(Db.IndexOf("cybran_t3_engineering_station"), Db["cybran_t2_engineering_station"].UpgradesToIndex);
        Assert.Equal(-1, Db["cybran_t3_engineering_station"].UpgradesToIndex);

        // The upgraded stations and the satellite are in no build list: an upgrade or the center makes them.
        foreach (string id in new[] { "uef_t3_engineering_station", "cybran_t2_engineering_station", "cybran_t3_engineering_station", "uef_x_novax_satellite" })
            Assert.DoesNotContain(Db.All, b => b.BuildIndices.Contains(Db.IndexOf(id)));

        // The center is linked to its satellite, a unit of the orbital layer.
        var center = Role("uef", FactionRoles.ExpSatellite);
        Assert.Equal(Db.Factions.RoleBlueprint("uef", FactionRoles.OrbitalSatellite), center.SatelliteIndex);
        Assert.Equal(MotionLayer.Orbital, Db[center.SatelliteIndex].Movement.Layer);
        Assert.DoesNotContain(Db.All, b => b != center && b.SatelliteIndex >= 0);
    }

    [Fact]
    public void StationsAreStationsAndNothingTheAiCounts()
    {
        var stations = Db.All.Where(b => b.IsStation).Select(b => b.Id).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[]
        {
            "cybran_t1_engineering_station", "cybran_t2_engineering_station", "cybran_t3_engineering_station",
            "uef_t2_engineering_station", "uef_t3_engineering_station",
        }, stations);
        foreach (string id in stations)
        {
            var bp = Db[id];
            Assert.True(bp.IsStructure, id);
            Assert.False(bp.HasAny(UnitCategory.Engineer | UnitCategory.Factory | UnitCategory.Commander | UnitCategory.Mobile), id);
            Assert.Empty(bp.BuildIndices); // it builds nothing by itself
            Assert.Empty(bp.Weapons);
            Assert.True(bp.Economy.BuildRate > 0 && bp.Station!.Radius > ConstructionSystem.BuildRangeBase, id);
        }
        // The Novax center: an experimental structure, neither a factory nor a builder nor a station.
        var center = Role("uef", FactionRoles.ExpSatellite);
        Assert.True(center.Has(UnitCategory.Structure | UnitCategory.Experimental));
        Assert.False(center.HasAny(UnitCategory.Engineer | UnitCategory.Factory));
        Assert.False(center.IsStation);
        Assert.Empty(center.BuildIndices);
        Assert.Empty(center.Weapons);
    }

    [Fact]
    public void StatsKeepTheirRatiosToTheirKin()
    {
        var e1c = Role("cybran", FactionRoles.EngineerT1);
        var e2c = Role("cybran", FactionRoles.EngineerT2);
        var e2u = Role("uef", FactionRoles.EngineerT2);
        const float engineerRange = ConstructionSystem.BuildRangeBase;

        // Kennel: the build power of 3-4 T2 engineers in about 2.5x an engineer's build range; the T3 upgrade about 2x.
        var k2 = Role("uef", FactionRoles.EngStationT2);
        var k3 = Role("uef", FactionRoles.EngStationT3);
        Assert.InRange(k2.Economy.BuildRate / e2u.Economy.BuildRate, 3f, 4f);
        Assert.InRange(k2.Station!.Radius / engineerRange, 2.2f, 2.9f);
        Assert.InRange(k3.Economy.BuildRate / k2.Economy.BuildRate, 1.8f, 2.2f);
        Assert.InRange(k3.Station!.Radius / k2.Station.Radius, 1.1f, 1.4f);
        Assert.True(k3.MaxHealth > k2.MaxHealth && k3.Economy.BuildCostMass > k2.Economy.BuildCostMass);
        Assert.Equal(2, k2.Tech);
        Assert.Equal(3, k3.Tech);

        // Hive: the same steps one tier earlier (T1 = 3-4 T1 engineers), its T2 and T3 equal to the Kennel's.
        var h1 = Role("cybran", FactionRoles.EngStationT1);
        var h2 = Role("cybran", FactionRoles.EngStationT2);
        var h3 = Role("cybran", FactionRoles.EngStationT3);
        Assert.InRange(h1.Economy.BuildRate / e1c.Economy.BuildRate, 3f, 4f);
        Assert.InRange(h1.Station!.Radius / engineerRange, 2f, 2.9f);
        Assert.InRange(h2.Economy.BuildRate / e2c.Economy.BuildRate, 3f, 4f);
        Assert.InRange(h2.Station!.Radius / engineerRange, 2.2f, 2.9f);
        Assert.InRange(h3.Economy.BuildRate / h2.Economy.BuildRate, 1.8f, 2.2f);
        Assert.True(h1.Station.Radius < h2.Station.Radius && h2.Station.Radius < h3.Station!.Radius);
        Assert.True(h1.MaxHealth < h2.MaxHealth && h2.MaxHealth < h3.MaxHealth);
        Assert.True(h1.Economy.BuildCostMass < h2.Economy.BuildCostMass && h2.Economy.BuildCostMass < h3.Economy.BuildCostMass);
        Assert.Equal(k2.Economy.BuildRate, h2.Economy.BuildRate);
        Assert.Equal(k3.Economy.BuildRate, h3.Economy.BuildRate);
        Assert.Equal(k2.Economy.BuildCostMass, h2.Economy.BuildCostMass);

        // Mass per build power: in the class of the engineer of its tier (between half and 1.5x), not a free lunch.
        float perPower = k2.Economy.BuildCostMass / k2.Economy.BuildRate, engineerPerPower = e2u.Economy.BuildCostMass / e2u.Economy.BuildRate;
        Assert.InRange(perPower / engineerPerPower, 0.5f, 1.5f);

        // Novax center (U3, FAF 3810 xeb2402 vs ueb2305): about twice the T3 strategic missile launcher (36000 / 16500 mass).
        var silo = Role("uef", FactionRoles.NukeSilo);
        var center = Role("uef", FactionRoles.ExpSatellite);
        Assert.InRange(center.Economy.BuildCostMass / silo.Economy.BuildCostMass, 1.8f, 2.6f);
        Assert.InRange(center.Economy.BuildCostEnergy / silo.Economy.BuildCostEnergy, 1.0f, 1.5f);
        Assert.InRange(center.Economy.BuildTime / silo.Economy.BuildTime, 1.5f, 2.1f);
        Assert.InRange(center.MaxHealth / silo.MaxHealth, 1.8f, 2.7f);

        // Satellite (FAF 3810 xea0002: an 8 s beam of 60 per tick every 20 s = 240 DPS, range 32, 100 HP, 10000 mass vs
        // the Stinger's 53 DPS / 22): ~4.5x a T2 gunship's ground damage per second, ~1.45x its reach, modest health (it
        // is unreachable), a slow orbit.
        var gun = Role("uef", FactionRoles.GunshipT2);
        var sat = Role("uef", FactionRoles.OrbitalSatellite);
        Assert.InRange(GroundDps(sat) / GroundDps(gun), 4f, 5f);
        Assert.InRange(sat.Weapons[0].Range / gun.Weapons[0].Range, 1.3f, 1.6f);
        Assert.True(sat.MaxHealth <= center.MaxHealth * 0.5f);
        Assert.True(sat.Movement.MaxSpeed < gun.Movement.MaxSpeed);
        Assert.True(sat.Movement.Altitude > gun.Movement.Altitude * 3f);
        Assert.True(sat.Economy.BuildCostMass < center.Economy.BuildCostMass * 0.5f);
        Assert.All(sat.Weapons, w => Assert.Equal(new[] { "Land", "Water" }, w.TargetLayers));
        Assert.Equal(0f, sat.WreckMassFraction);
    }

    [Fact]
    public void NoWeaponTargetsTheOrbitalLayer()
    {
        Assert.Equal(LayerMask.None, LayerMask.All & LayerMask.Orbital); // "All" does not include it
        foreach (var bp in Db.All)
            foreach (var w in bp.Weapons)
                Assert.True((w.TargetMask & LayerMask.Orbital) == 0, $"{bp.Id} / {w.Name}");
    }

    [Fact]
    public void BlueprintDbRefusesAWeaponThatTargetsOrbital()
    {
        var db = new BlueprintDb();
        db.Add(new UnitBlueprint
        {
            Id = "bad_aa", Categories = ["Structure"], Movement = new(),
            Weapons = [new WeaponBlueprint { Name = "Orbital gun", TargetLayers = ["Air", "Orbital"] }],
        });
        var ex = Assert.Throws<InvalidDataException>(db.FinalizeDb);
        Assert.Contains("Orbital", ex.Message);
    }

    [Fact]
    public void BlueprintDbRefusesASatelliteThatIsNotOrbital()
    {
        var db = new BlueprintDb();
        db.Add(new UnitBlueprint { Id = "plane", Categories = ["Mobile", "Air"], Movement = new() { Layer = MotionLayer.Air } });
        db.Add(new UnitBlueprint { Id = "center", Categories = ["Structure"], Movement = new(), Satellite = new SatelliteBlueprint { Unit = "plane" } });
        Assert.Throws<InvalidDataException>(db.FinalizeDb);
    }

    [Fact]
    public void OrbitalUnitsAreNeverCarriedAndHaveNoFuel()
    {
        var orbital = Db.All.Where(b => b.Movement.Layer == MotionLayer.Orbital).ToList();
        Assert.Single(orbital);
        foreach (var bp in orbital)
        {
            Assert.Equal(0, bp.CargoSize); // no transport, no air staging, no carrier
            Assert.Equal(0f, bp.FuelSeconds);
            Assert.True(bp.IsMobile && !bp.IsStructure, bp.Id);
            Assert.Null(bp.Cargo);
            Assert.Equal(0f, bp.Economy.BuildRate);
        }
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
