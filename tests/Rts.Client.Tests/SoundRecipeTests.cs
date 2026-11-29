using Rts.Client.Audio;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>(I9) Faction weapon voices: the style key, the (style, weapon class, size) choice from blueprint data, and
/// that the UEF and Cybran versions of one weapon class sound measurably different.</summary>
public class SoundRecipeTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static AudioStats Mean(SoundId id)
    {
        var all = Enumerable.Range(0, SoundBank.Info(id).Variants).Select(v => AudioMetrics.Measure(SoundBank.Generate(id, v))).ToArray();
        var bands = new float[all[0].Bands.Length];
        for (int k = 0; k < bands.Length; k++) bands[k] = all.Average(s => s.Bands[k]);
        return all[0] with { Centroid = all.Average(s => s.Centroid), Bands = bands };
    }

    [Theory]
    [InlineData(SoundId.GaussCannon, SoundId.ProtonCannon)]
    [InlineData(SoundId.GaussHeavy, SoundId.HeavyLaser)]
    [InlineData(SoundId.Railgun, SoundId.PulseLaser)]
    [InlineData(SoundId.UefMissile, SoundId.Nanodart)]
    [InlineData(SoundId.UefFlak, SoundId.ElectronFlak)]
    [InlineData(SoundId.UefArtillery, SoundId.ProtonArtillery)]
    [InlineData(SoundId.UefTorpedo, SoundId.CybranTorpedo)]
    public void UefAndCybranVersionsOfOneClassDiffer(SoundId uef, SoundId cybran)
    {
        // Threshold: centroids at least 15 % apart, or one of the five band power fractions at least 0.1 apart.
        var a = Mean(uef);
        var b = Mean(cybran);
        float ratio = MathF.Max(a.Centroid, b.Centroid) / MathF.Max(1f, MathF.Min(a.Centroid, b.Centroid));
        float band = Enumerable.Range(0, a.Bands.Length).Max(k => MathF.Abs(a.Bands[k] - b.Bands[k]));
        Assert.True(ratio >= 1.15f || band >= 0.1f,
            $"{uef} ({a.Centroid:F0} Hz) and {cybran} ({b.Centroid:F0} Hz): centroid ratio {ratio:F2}, largest band difference {band:F2}");
    }

    [Fact]
    public void FactionFilesNameTheirStyleAndMissingMeansClassic()
    {
        Assert.Equal(SoundStyle.Industrial, SoundRecipes.StyleOf("uef"));
        Assert.Equal(SoundStyle.Electronic, SoundRecipes.StyleOf("cybran"));
        Assert.Equal(SoundStyle.Classic, SoundRecipes.StyleOf("no_such_faction"));
        Assert.Equal(SoundStyle.Classic, SoundRecipes.StyleOf(null));
        Assert.Equal(SoundStyle.Classic, SoundRecipes.Parse("whatever"));
    }

    [Fact]
    public void ClassicStyleKeepsThePreviousChoiceForEveryWeapon()
    {
        foreach (var bp in Db.All)
            foreach (var w in bp.Weapons)
                Assert.Equal(GameAudio.FireSound(w), SoundRecipes.Fire(SoundStyle.Classic, w));
    }

    [Fact]
    public void FactionWeaponsGetTheirFactionsVoices()
    {
        var cybranOnly = new HashSet<SoundId> { SoundId.PulseLaser, SoundId.ElectronBolter, SoundId.HeavyLaser, SoundId.EmpCannon,
            SoundId.ProtonCannon, SoundId.ProtonArtillery, SoundId.Nanodart, SoundId.ElectronFlak, SoundId.CybranTorpedo };
        var uefOnly = new HashSet<SoundId> { SoundId.GaussCannon, SoundId.GaussHeavy, SoundId.Railgun, SoundId.UefMissile,
            SoundId.UefFlak, SoundId.UefArtillery, SoundId.UefTorpedo };
        int uef = 0, cybran = 0;
        foreach (var bp in Db.All)
        {
            var style = SoundRecipes.StyleOf(bp.Faction);
            foreach (var w in bp.Weapons)
            {
                var id = SoundRecipes.Fire(style, w);
                if (style == SoundStyle.Industrial) { Assert.DoesNotContain(id, cybranOnly); if (uefOnly.Contains(id)) uef++; }
                if (style == SoundStyle.Electronic) { Assert.DoesNotContain(id, uefOnly); if (cybranOnly.Contains(id)) cybran++; }
            }
        }
        Assert.True(uef > 20 && cybran > 20, $"faction voices used by {uef} UEF and {cybran} Cybran weapons");
    }

    [Fact]
    public void WeaponClassAndSizeComeFromBlueprintData()
    {
        var shell = new WeaponBlueprint { ProjectileVisual = "shell", Damage = 30 };
        Assert.Equal(SoundId.GaussCannon, SoundRecipes.Fire(SoundStyle.Industrial, shell));
        Assert.Equal(SoundId.ProtonCannon, SoundRecipes.Fire(SoundStyle.Electronic, shell));
        Assert.Equal(SoundId.GaussHeavy, SoundRecipes.Fire(SoundStyle.Industrial, new WeaponBlueprint { ProjectileVisual = "shell", Damage = 120 }));
        Assert.Equal(SoundId.UefArtillery, SoundRecipes.Fire(SoundStyle.Industrial, new WeaponBlueprint { ProjectileVisual = "shell", Damage = 300, Ballistic = true }));
        Assert.Equal(SoundId.EmpCannon, SoundRecipes.Fire(SoundStyle.Electronic, new WeaponBlueprint { ProjectileVisual = "shell", Damage = 90, Ballistic = true, StunDuration = 2 }));
        Assert.Equal(SoundId.PulseLaser, SoundRecipes.Fire(SoundStyle.Electronic, new WeaponBlueprint { ProjectileVisual = "laser", Damage = 6 }));
        Assert.Equal(SoundId.ElectronBolter, SoundRecipes.Fire(SoundStyle.Electronic, new WeaponBlueprint { ProjectileVisual = "laser", Damage = 30 }));
        Assert.Equal(SoundId.HeavyLaser, SoundRecipes.Fire(SoundStyle.Electronic, new WeaponBlueprint { ProjectileVisual = "laser", Damage = 300 }));
        Assert.Equal(SoundId.UefTorpedo, SoundRecipes.Fire(SoundStyle.Industrial, new WeaponBlueprint { ProjectileVisual = "torpedo", Damage = 120 }));
        // Strategic visuals keep their own sounds.
        var tml = new WeaponBlueprint { ProjectileVisual = "tactical", Damage = 2000 };
        Assert.Equal(GameAudio.FireSound(tml), SoundRecipes.Fire(SoundStyle.Electronic, tml));
    }

    [Fact]
    public void ImpactsDependOnWhatWasHit()
    {
        Assert.Equal(ImpactTarget.Unit, SoundRecipes.TargetOf(11f, 10f, 5f));
        Assert.Equal(ImpactTarget.Ground, SoundRecipes.TargetOf(10.2f, 10f, 5f));
        Assert.Equal(ImpactTarget.Water, SoundRecipes.TargetOf(5.1f, 2f, 5f));
        Assert.Equal(ImpactTarget.Unit, SoundRecipes.TargetOf(6f, 2f, 5f)); // a ship's deck
        Assert.Equal(SoundId.ImpactMetal, SoundRecipes.Impact(SoundStyle.Industrial, "shell", ImpactTarget.Unit));
        Assert.Equal(SoundId.Impact, SoundRecipes.Impact(SoundStyle.Industrial, "shell", ImpactTarget.Ground));
        Assert.Equal(SoundId.ImpactWater, SoundRecipes.Impact(SoundStyle.Electronic, "laser", ImpactTarget.Water));
        Assert.Equal(SoundId.ImpactLaser, SoundRecipes.Impact(SoundStyle.Electronic, "shell", ImpactTarget.Unit));
        Assert.Equal(SoundId.Impact, SoundRecipes.Impact(SoundStyle.Classic, "shell", ImpactTarget.Water)); // classic = as before
        Assert.Equal(SoundId.SplashLarge, SoundRecipes.Explosion(SoundStyle.Industrial, "shell", 3f, ImpactTarget.Water));
        Assert.Equal(SoundId.ImpactWater, SoundRecipes.Explosion(SoundStyle.Industrial, "shell", 1f, ImpactTarget.Water));
        Assert.Equal(SoundId.ExplosionLarge, SoundRecipes.Explosion(SoundStyle.Industrial, "shell", 3f, ImpactTarget.Ground));
        Assert.Equal(SoundId.FlakBurst, SoundRecipes.Explosion(SoundStyle.Electronic, "flak", 1f, ImpactTarget.Water));
    }
}
