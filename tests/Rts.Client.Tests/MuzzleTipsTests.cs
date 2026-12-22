using System.Numerics;
using Rts.Client.Rendering;
using Rts.Sim.Data;

namespace Rts.Client.Tests;

/// <summary>
/// (Owner session 2026-12-15) Shots leave the barrel tip (docs/architecture/rendering.md "Shots leave the barrel tip"):
/// the tip finder <see cref="MuzzleTips"/> on the real models (built without the GPU through
/// <see cref="UnitModels.Builders"/>), and the pure rules of <see cref="MuzzleMath"/> (barrel turns, the fade of the
/// offset onto the sim path, the streak cap).
/// </summary>
public class MuzzleTipsTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    [Fact]
    public void T1TankHasOnePitchingTipAtTheEndOfItsBarrel()
    {
        var bp = Db["uef_t1_tank"];
        var m = UnitModels.Builders(bp);
        var tip = Assert.Single(m.Muzzles);
        var s = bp.Visual.Size;
        Assert.True(tip.Pitches);
        Assert.Equal(0f, tip.Tip.X, 0.01f);
        Assert.InRange(tip.Tip.Y / s.Y, 0.08f, 0.16f);
        Assert.InRange(tip.Tip.Z / s.Z, 0.65f, 0.75f);
    }

    [Fact]
    public void NitrousHasTwoTipsSideBySideAtTheMuzzles()
    {
        var (_, turret, _) = UnitModels.NitrousBuilders(UnitModels.NitrousWidth, 3f, UnitModels.NitrousLength); // metres
        var tips = MuzzleTips.Find(turret);
        Assert.Equal(2, tips.Length);
        for (int i = 0; i < 2; i++)
        {
            Assert.True(tips[i].Pitches);
            Assert.Equal((i == 0 ? -1 : 1) * UnitModels.NitrousBarrelX, tips[i].Tip.X, 0.01f); // sorted by x
            Assert.Equal(UnitModels.NitrousBarrelY, tips[i].Tip.Y, 0.01f);
            Assert.Equal(UnitModels.NitrousMuzzle, tips[i].Tip.Z, 0.001f);
        }
    }

    [Fact]
    public void EveryWeaponTurretHasTipsInsideItsModel()
    {
        int turrets = 0;
        foreach (var bp in Db.All)
        {
            if (bp.Weapons.Length == 0) continue;
            var m = UnitModels.Builders(bp);
            if (m.Turret == null || m.Mode != TurretMode.Weapon) { Assert.Empty(m.Muzzles); continue; }
            turrets++;
            Assert.True(m.Muzzles.Length is >= 1 and <= MuzzleTips.MaxTips, $"{bp.Id}: {m.Muzzles.Length} tips");
            float pivot = new Vector2(m.Pivots[0].X, m.Pivots[0].Z).Length();
            foreach (var t in m.Muzzles)
            {
                // A point of the model, not a stray vertex: turned any way, near the cull radius (some long barrels,
                // e.g. uef_t1_artillery's, already reach a little past it).
                float reach = pivot + new Vector2(t.Tip.X, t.Tip.Z).Length();
                Assert.True(reach <= m.Radius * 1.5f, $"{bp.Id}: tip {t.Tip} reaches {reach:F2} > radius {m.Radius:F2}");
                Assert.True(t.Tip.Z > 0f || MathF.Abs(t.Tip.Z) < 0.1f * bp.Visual.Size.Z, $"{bp.Id}: tip {t.Tip} behind the pivot");
            }
        }
        Assert.True(turrets > 100, $"only {turrets} weapon turrets");
    }

    [Fact]
    public void EnhancementsOnACommanderTurretAreNoBarrels()
    {
        int variants = 0;
        foreach (var bp in Db.All)
        {
            int plus = bp.Id.IndexOf('+');
            if (plus < 0 || bp.Weapons.Length == 0) continue;
            var plain = UnitModels.Builders(Db[bp.Id[..plus]]);
            var m = UnitModels.Builders(bp);
            if (plain.Muzzles.Length == 0) continue;
            variants++;
            Assert.Equal(plain.Muzzles.Length, m.Muzzles.Length);
            for (int i = 0; i < m.Muzzles.Length; i++)
                Assert.True(Vector3.Distance(plain.Muzzles[i].Tip, m.Muzzles[i].Tip) < 1e-3f, $"{bp.Id}: tip {i} moved");
        }
        Assert.True(variants > 50, $"only {variants} variants");
    }

    [Fact]
    public void WorldTipFollowsTheTurretAndTheBarrelPitch()
    {
        var tip = new MuzzleTip(new Vector3(0, 1, 3), new Vector3(0, 1, 1), true);
        var turret = Matrix4x4.CreateTranslation(10, 2, 20);
        Assert.Equal(new Vector3(10, 3, 23), MuzzleTips.World(tip, turret, 0.5f, false)); // a far unit: no drawn pitch
        var up = MuzzleTips.World(tip, turret, 0.5f, true);                                 // 2 u in front of the pivot, raised
        Assert.Equal(3f + 2f * MathF.Sin(0.5f), up.Y, 1e-4f);
        Assert.Equal(21f + 2f * MathF.Cos(0.5f), up.Z, 1e-4f);
        var fixedTip = tip with { Pitches = false };
        Assert.Equal(new Vector3(10, 3, 23), MuzzleTips.World(fixedTip, turret, 0.5f, true)); // not a pitching part
    }

    [Fact]
    public void BarrelsTakeTurnsShotByShot()
    {
        var t = default(MuzzleMath.BarrelTurn);
        // Tick 5: the flash shows the barrel of the shot it belongs to; the projectile takes it.
        Assert.Equal(0, MuzzleMath.TakeBarrel(ref t, 5, consume: false));
        Assert.Equal(0, MuzzleMath.TakeBarrel(ref t, 5, consume: true));
        // Tick 15: the next reload, the other barrel.
        Assert.Equal(1, MuzzleMath.TakeBarrel(ref t, 15, consume: false));
        Assert.Equal(1, MuzzleMath.TakeBarrel(ref t, 15, consume: true));
        // Tick 25: a salvo of two in one tick; the flash comes with the first.
        Assert.Equal(2, MuzzleMath.TakeBarrel(ref t, 25, consume: false));
        Assert.Equal(2, MuzzleMath.TakeBarrel(ref t, 25, consume: true));
        Assert.Equal(3, MuzzleMath.TakeBarrel(ref t, 25, consume: true));
        // Tick 26: a continuous beam's pulses keep one barrel.
        Assert.Equal(4, MuzzleMath.TakeBarrel(ref t, 26, consume: false));
        Assert.Equal(4, MuzzleMath.TakeBarrel(ref t, 27, consume: false));
    }

    [Fact]
    public void OffsetFadesSmoothlyOntoTheSimPath()
    {
        Assert.Equal(2f, MuzzleMath.FadeLength(0.1f, 20f));  // at least 2 u
        Assert.Equal(6f, MuzzleMath.FadeLength(1f, 20f), 1e-5f);
        Assert.Equal(10f, MuzzleMath.FadeLength(5f, 20f));   // at most half the range
        Assert.Equal(2f, MuzzleMath.FadeLength(1f, 1f));     // a short range keeps the floor
        Assert.Equal(1f, MuzzleMath.OffsetShare(0f, 6f));
        Assert.Equal(0f, MuzzleMath.OffsetShare(6f, 6f));
        Assert.Equal(0f, MuzzleMath.OffsetShare(50f, 6f));
        Assert.Equal(0.5f, MuzzleMath.OffsetShare(3f, 6f), 1e-5f);
        float last = 1f;
        for (float d = 0; d <= 6f; d += 0.25f)
        {
            float f = MuzzleMath.OffsetShare(d, 6f);
            Assert.True(f <= last + 1e-6f, $"share rises at {d}");
            last = f;
        }
        Assert.True(MuzzleMath.MinTail < MuzzleMath.TailFree);
    }

    [Fact]
    public void TubesBaysAndSilosAreNoBarrels()
    {
        foreach (var v in new[] { "shell", "laser", "missile", "beam", "flak" }) Assert.True(MuzzleMath.FromBarrel(v), v);
        foreach (var v in new[] { "torpedo", "antitorpedo", "bomb", "tactical", "nuke", "interceptor", "antinuke" })
            Assert.False(MuzzleMath.FromBarrel(v), v);
    }
}
