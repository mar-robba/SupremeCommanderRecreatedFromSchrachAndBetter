using System.Numerics;
using System.Text.Json;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(U1) Blueprint schema v2: salvos, rack reload, beams, muzzles, deploy, armour table, abilities.</summary>
public class BlueprintSchemaV2Tests
{
    private const string Gun = "uef_t1_tank", Dummy = "uef_t1_engineer";

    /// <summary>A db where the tank's gun is an instant 1-damage weapon firing every <paramref name="period"/> s
    /// (no spread, no lead) and the unarmed engineer has 10000 health; <paramref name="tweak"/> sets the U1 fields.</summary>
    private static BlueprintDb GunDb(float period, Action<UnitBlueprint, WeaponBlueprint>? tweak = null)
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var bp = db[Gun];
        var wb = bp.Weapons[0];
        wb.Damage = 1; wb.DamageRadius = 0; wb.MuzzleVelocity = 0; wb.Ballistic = false; wb.Spread = 0;
        wb.RateOfFire = 1f / period; wb.ProjectilesPerShot = 1; wb.DoT = null;
        db[Dummy].MaxHealth = 10000;
        tweak?.Invoke(bp, wb);
        return db;
    }

    /// <summary>Damage the dummy took in <paramref name="ticks"/> ticks from one gun 8 units away.</summary>
    private static (TestWorld tw, UnitHandle gun, UnitHandle dummy) Duel(BlueprintDb db)
    {
        var tw = TestWorld.Flat(128).With(db).Army("uef").Army("uef");
        var gun = tw.Spawn(Gun, 1, new(60, 64))[0];
        var dummy = tw.Spawn(Dummy, 1, new(68, 64), army: 1)[0];
        return (tw, gun, dummy);
    }

    private static float Taken(TestWorld tw, UnitHandle h) => 10000f - tw.W.Units.Health[h.Index];

    [Fact]
    public void DefaultsKeepTheOldBehaviour()
    {
        var wb = new WeaponBlueprint();
        Assert.Null(wb.Salvo);
        Assert.Null(wb.Beam);
        Assert.Equal(0f, wb.RackReload);
        Assert.Empty(wb.Muzzles);
        Assert.False(wb.RequiresDeploy);
        Assert.Equal("Normal", wb.DamageType);
        var bp = new UnitBlueprint();
        Assert.Null(bp.Deploy);
        Assert.Equal("", bp.ArmorType);
        Assert.Empty(bp.VeteranMass);
        var cat = new CombatCatalog(TestUtil.Db);
        foreach (var b in TestUtil.Db.All)
            for (int k = 0; k < cat.Units[b.Index].Weapons.Length; k++)
            {
                var wi = cat.Units[b.Index].Weapons[k];
                if (b.Weapons[k].Salvo != null || b.Weapons[k].Beam != null) continue;
                Assert.Equal(1, wi.SalvoCount);
                if (b.Weapons[k].RackReload == 0) Assert.Equal(wi.Period, wi.Reload);
            }
    }

    [Fact]
    public void SalvoOfThreeAtATenthFiresThreeHits()
    {
        var (tw, _, dummy) = Duel(GunDb(20f, (_, w) => w.Salvo = new SalvoBlueprint { Count = 3, Delay = 0.1f }));
        tw.Run(40); // one trigger pull (the reload is 20 s)
        Assert.Equal(3f, Taken(tw, dummy));
        tw.AssertFired(Testing.CoverageEvent.SalvoShot, 2);
        var (tw1, _, dummy1) = Duel(GunDb(20f));
        tw1.Run(40);
        Assert.Equal(1f, Taken(tw1, dummy1));
    }

    [Fact]
    public void RackReloadAddsToThePeriod()
    {
        var (a, _, da) = Duel(GunDb(1f));
        var (b, _, db) = Duel(GunDb(1f, (_, w) => w.RackReload = 1f));
        a.Run(100);
        b.Run(100);
        Assert.InRange(Taken(a, da), 10f, 11f); // every 1 s
        Assert.InRange(Taken(b, db), 5f, 6f); // every 2 s
    }

    [Fact]
    public void BeamTicksForItsDuration()
    {
        var (tw, _, dummy) = Duel(GunDb(20f, (_, w) => w.Beam = new BeamBlueprint { Duration = 1f, TickInterval = 0.2f }));
        tw.Run(40);
        Assert.Equal(5f, Taken(tw, dummy)); // 1 s / 0.2 s = 5 pulses
        tw.AssertFired(Testing.CoverageEvent.BeamPulse, 4);
        var info = new CombatCatalog(tw.W.Blueprints).Units[tw.W.Blueprints.IndexOf(Gun)].Weapons[0];
        Assert.Equal(5, info.SalvoCount);
        Assert.Equal(0.2f, info.SalvoDelay);
    }

    [Fact]
    public void MusslesFireInTurnFromTheirOffsets()
    {
        // offset along the turret heading and to its side (X along (-sin h, cos h))
        var p = WeaponSystem.MuzzleWorld(new Vector2(10, 20), 3f, 0f, new Vector3(1, 2, 4));
        Assert.Equal(new Vector3(14, 5, 21), p);
        var q = WeaponSystem.MuzzleWorld(new Vector2(10, 20), 3f, MathF.PI / 2, new Vector3(1, 0, 4));
        Assert.Equal(9f, q.X, 4);
        Assert.Equal(24f, q.Z, 4);
        var (tw, gun, dummy) = Duel(GunDb(0.5f, (_, w) => w.Muzzles = [new(-0.5f, 1, 1), new(0.5f, 1, 1)]));
        tw.Run(20);
        Assert.True(Taken(tw, dummy) >= 2);
        int fired = (int)Taken(tw, dummy);
        Assert.Equal(fired % 2, tw.W.Units.Weapons[gun.Index * UnitStore.MaxWeapons].NextMuzzle);
    }

    [Fact]
    public void DeployedOnlyWeaponIsSilentWhileMovingAndFiresWhenSetUp()
    {
        var db = GunDb(0.5f, (bp, w) => { bp.Deploy = new DeployBlueprint { Time = 1f }; w.RequiresDeploy = true; });
        var (tw, gun, dummy) = Duel(db);
        var u = tw.W.Units;
        tw.Run(5);
        Assert.Equal(DeployPhase.Deploying, u.Deploy[gun.Index].Phase);
        Assert.Equal(0f, Taken(tw, dummy));
        tw.Run(10);
        Assert.Equal(DeployPhase.Deployed, u.Deploy[gun.Index].Phase);
        Assert.True((u.Flags[gun.Index] & UnitFlags.Deployed) != 0);
        tw.AssertFired(Testing.CoverageEvent.UnitDeployed);
        tw.Run(10);
        float before = Taken(tw, dummy);
        Assert.True(before > 0);

        // a move order: it packs first (holds still for Time), then drives; its gun stays silent
        var start = u.Pos[gun.Index];
        tw.Order([gun], Order.MoveTo(new(30, 64)));
        tw.Run(5);
        Assert.Equal(DeployPhase.Packing, u.Deploy[gun.Index].Phase);
        Assert.Equal(start, u.Pos[gun.Index]);
        tw.Run(6);
        Assert.Equal(DeployPhase.Packed, u.Deploy[gun.Index].Phase);
        tw.Run(30);
        Assert.True(Vector2.Distance(start, u.Pos[gun.Index]) > 0.5f);
        Assert.Equal(before, Taken(tw, dummy), 0);

        // the save keeps the deploy state
        tw.AssertSaveRoundTrip(60);
    }

    [Fact]
    public void ArmorFileMatchesTheBuiltInTableAndOverchargeHalvesStructures()
    {
        var file = ArmorTable.Parse(File.ReadAllText(Path.Combine(DataPaths.FindDataRoot(), "armor.json")));
        var d = ArmorTable.Default;
        Assert.Equal(d.Classes, file.Classes);
        Assert.Equal(d.DamageTypes, file.DamageTypes);
        for (byte t = 0; t < d.DamageTypes.Length; t++)
        for (byte c = 0; c < d.Classes.Length; c++)
            Assert.Equal(d.Mult(t, c), file.Mult(t, c));
        Assert.Equal(0.5f, d.Mult("Overcharge", "Structure"));
        Assert.Equal(1f, d.Mult("Overcharge", "Commander"));
        Assert.Equal(1f, d.Mult("Normal", "Structure"));
        Assert.Throws<InvalidDataException>(() => ArmorTable.Parse("""{"Armor":["Normal"],"DamageTypes":{"Normal":{"Bogus":2}}}"""));

        var db = TestUtil.Db;
        Assert.Equal("Structure", db.Armor.Classes[db["uef_t1_point_defense"].ArmorIndex]);
        Assert.Equal("Commander", db.Armor.Classes[db["uef_commander"].ArmorIndex]);
        Assert.Equal("Normal", db.Armor.Classes[db[Gun].ArmorIndex]);
        var exp = db.All.First(b => b.Has(UnitCategory.Experimental) && b.IsMobile);
        Assert.Equal("Experimental", db.Armor.Classes[exp.ArmorIndex]);
    }

    [Fact]
    public void DamageTypeMultipliesByTheTargetsArmour()
    {
        var tw = TestWorld.Flat(128).Army("uef").Army("uef");
        var pd = tw.Spawn("uef_t1_point_defense", 1, new(60, 64))[0];
        var eng = tw.Spawn(Dummy, 1, new(70, 64))[0];
        var w = tw.W;
        float h0 = w.Units.Health[pd.Index], h1 = w.Units.Health[eng.Index];
        byte oc = w.Blueprints.Armor.OverchargeType;
        w.Events.Damage.Add(new DamageEvent { Target = pd, SourceArmy = 1, Amount = 100, DamageType = oc });
        w.Events.Damage.Add(new DamageEvent { Target = eng, SourceArmy = 1, Amount = 100, DamageType = oc });
        DamageSystem.Run(w);
        Assert.Equal(50f, h0 - w.Units.Health[pd.Index], 2);
        Assert.Equal(100f, h1 - w.Units.Health[eng.Index], 2);
    }

    [Fact]
    public void UnknownArmourOrDamageTypeIsALoadError()
    {
        var db = new BlueprintDb();
        db.Add(new UnitBlueprint { Id = "x_a", ArmorType = "Bogus", Categories = ["Structure"] });
        Assert.Throws<InvalidDataException>(() => db.FinalizeDb());
        var db2 = new BlueprintDb();
        db2.Add(new UnitBlueprint { Id = "x_b", Categories = ["Structure"], Weapons = [new WeaponBlueprint { DamageType = "Bogus" }] });
        Assert.Throws<InvalidDataException>(() => db2.FinalizeDb());
    }

    [Fact]
    public void NewFieldsReadFromJson()
    {
        var bp = JsonSerializer.Deserialize<UnitBlueprint>("""
            {"Id":"x_c","Deploy":{"Time":3},"ArmorType":"Experimental","VeteranMass":[100,200],"StrategicIcon":"icon_land3_artillery",
             "Sounds":{"Fire":"gun_heavy"},
             "Weapons":[{"Salvo":{"Count":4,"Delay":0.2},"RackReload":1.5,"Beam":{"Duration":2,"TickInterval":0.5},
                         "Muzzles":[[0,1,2],[0,1,-2]],"Mount":"barrel","RequiresDeploy":true,"DamageType":"Overcharge"}]}
            """, BlueprintDb.JsonOptions)!;
        Assert.Equal(3f, bp.Deploy!.Time);
        Assert.Equal([100f, 200f], bp.VeteranMass);
        Assert.Equal("gun_heavy", bp.Sounds["Fire"]);
        var w = bp.Weapons[0];
        Assert.Equal(4, w.Salvo!.Count);
        Assert.Equal(1.5f, w.RackReload);
        Assert.Equal(0.5f, w.Beam!.TickInterval);
        Assert.Equal(new Vector3(0, 1, -2), w.Muzzles[1]);
        Assert.Equal("barrel", w.Mount);
        Assert.True(w.RequiresDeploy);
    }

    [Fact]
    public void AbilitiesComeFromTheirSources()
    {
        UnitBlueprint Make(Action<UnitBlueprint> f)
        {
            var db = new BlueprintDb();
            var bp = new UnitBlueprint { Id = "x_t", Movement = new MovementBlueprint { Layer = MotionLayer.Land, MaxSpeed = 1 } };
            f(bp);
            db.Add(bp);
            db.FinalizeDb();
            return bp;
        }
        Assert.Empty(Make(_ => { }).Abilities);
        Assert.Contains("Amphibious", Make(b => b.Movement.Layer = MotionLayer.Amphibious).Abilities);
        Assert.Contains("Hover", Make(b => b.Movement.Layer = MotionLayer.Hover).Abilities);
        Assert.Contains("Radar", Make(b => b.Intel.RadarRadius = 50).Abilities);
        Assert.Contains("Sonar", Make(b => b.Intel.SonarRadius = 50).Abilities);
        Assert.Contains("Omni sensor", Make(b => b.Intel.OmniRadius = 50).Abilities);
        Assert.Contains("Cloaking", Make(b => b.Intel.Cloak = true).Abilities);
        Assert.Contains("Personal stealth", Make(b => b.Intel.RadarStealth = true).Abilities);
        Assert.Contains("Stealth field", Make(b => b.Intel.StealthFieldRadius = 10).Abilities);
        Assert.Contains("Reclaims", Make(b => b.Economy.BuildRate = 5).Abilities);
        Assert.Contains("Deploys", Make(b => b.Deploy = new DeployBlueprint()).Abilities);
        Assert.Contains("Repairs itself", Make(b => b.RegenRate = 2).Abilities);
        Assert.Contains("Teleporter", Make(b => b.Teleport = new TeleportBlueprint()).Abilities);
        Assert.Contains("Transport", Make(b => b.Cargo = new CargoBlueprint()).Abilities);
        Assert.Contains("Death explosion", Make(b => b.DeathWeapon = new DeathWeaponBlueprint()).Abilities);
        Assert.Contains("Overcharge", Make(b => b.Weapons = [new WeaponBlueprint { Overcharge = new() }]).Abilities);
        Assert.Contains("EMP", Make(b => b.Weapons = [new WeaponBlueprint { StunDuration = 1 }]).Abilities);
        Assert.Contains("Beam weapon", Make(b => b.Weapons = [new WeaponBlueprint { Beam = new() }]).Abilities);
        Assert.Contains("Anti-air", Make(b => b.Weapons = [new WeaponBlueprint { TargetLayers = ["Air"] }]).Abilities);
        Assert.Contains("Anti-submarine", Make(b => b.Weapons = [new WeaponBlueprint { TargetLayers = ["Sub"] }]).Abilities);
        Assert.Contains("Artillery", Make(b => b.Weapons = [new WeaponBlueprint { Ballistic = true }]).Abilities);
        // real data: the commander overcharges and builds
        var acu = TestUtil.Db["uef_commander"].Abilities;
        Assert.Contains("Overcharge", acu);
        Assert.Contains("Engineering", acu);
    }
}
