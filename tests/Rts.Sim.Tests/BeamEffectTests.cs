using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(V6) The cosmetic <see cref="EffectKind.Beam"/> event of beam shots and the builder's work target in
/// <see cref="UnitView"/>: client-facing output only (not hashed, not saved).</summary>
public class BeamEffectTests
{
    private const string Gun = "uef_t1_tank", Dummy = "uef_t1_engineer";

    private static BlueprintDb GunDb(Action<WeaponBlueprint>? tweak = null)
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var wb = db[Gun].Weapons[0];
        wb.Damage = 1; wb.DamageRadius = 0; wb.MuzzleVelocity = 0; wb.Ballistic = false; wb.Spread = 0;
        wb.RateOfFire = 1f / 20f; wb.ProjectilesPerShot = 1; wb.DoT = null; // an instant weapon, one shot per 20 s
        db[Dummy].MaxHealth = 10000;
        tweak?.Invoke(wb);
        return db;
    }

    /// <summary>Runs a gun 8 units from a dummy and collects every effect of <paramref name="ticks"/> ticks.</summary>
    private static (TestWorld tw, List<EffectEvent> fx, UnitHandle dummy) Fire(BlueprintDb db, int ticks)
    {
        var tw = TestWorld.Flat(128).With(db).Army("uef").Army("uef");
        tw.Spawn(Gun, 1, new(60, 64));
        var dummy = tw.Spawn(Dummy, 1, new(68, 64), army: 1)[0];
        var fx = new List<EffectEvent>();
        for (int t = 0; t < ticks; t++)
        {
            tw.Sim.Step();
            fx.AddRange(tw.W.Events.Effects);
            tw.W.Events.Effects.Clear();
        }
        return (tw, fx, dummy);
    }

    [Fact]
    public void AnInstantShotRaisesOneBeamWithBothEnds()
    {
        var (_, fx, _) = Fire(GunDb(), 30);
        var beams = fx.Where(e => e.Kind == EffectKind.Beam).ToList();
        var impacts = fx.Where(e => e.Kind == EffectKind.Impact).ToList();
        Assert.Single(beams);
        Assert.Single(impacts);
        var b = beams[0];
        Assert.Equal(0f, b.Size); // an instant shot: the client's default duration
        Assert.Equal(0, b.Army);
        Assert.InRange(b.Pos.X, 59f, 64f); // leaves from the gun's muzzle ...
        Assert.Equal(impacts[0].Pos, b.Pos2); // ... and ends where the hit lands
        var flash = fx.Single(e => e.Kind == EffectKind.MuzzleFlash);
        Assert.Equal(flash.Pos, b.Pos);
        Assert.Equal(flash.BlueprintIndex, b.BlueprintIndex);
        Assert.Equal(flash.WeaponIndex, b.WeaponIndex);
    }

    [Fact]
    public void EveryBeamPulseRaisesABeamThatLastsItsInterval()
    {
        var (_, fx, _) = Fire(GunDb(w => w.Beam = new BeamBlueprint { Duration = 1f, TickInterval = 0.2f }), 30);
        var beams = fx.Where(e => e.Kind == EffectKind.Beam).ToList();
        Assert.Equal(5, beams.Count); // 1 s / 0.2 s
        Assert.All(beams, b => Assert.Equal(0.2f, b.Size));
        Assert.Single(fx, e => e.Kind == EffectKind.MuzzleFlash); // a running beam flashes once
    }

    [Fact]
    public void ProjectileShotsRaiseNoBeam()
    {
        var (_, fx, _) = Fire(GunDb(w => w.MuzzleVelocity = 30f), 30);
        Assert.Contains(fx, e => e.Kind == EffectKind.MuzzleFlash);
        Assert.DoesNotContain(fx, e => e.Kind == EffectKind.Beam);
    }

    [Fact]
    public void BeamEventsLeaveTheStateHashAlone()
    {
        // The same game with and without the cosmetic list drained gives the same hash: effects are not hashed.
        var (a, _, _) = Fire(GunDb(), 30);
        var b = TestWorld.Flat(128).With(GunDb()).Army("uef").Army("uef");
        b.Spawn(Gun, 1, new(60, 64));
        b.Spawn(Dummy, 1, new(68, 64), army: 1);
        b.Run(30); // effects pile up, never drained
        Assert.Contains(b.W.Events.Effects, e => e.Kind == EffectKind.Beam);
        Assert.Equal(a.Sim.StateHash(), b.Sim.StateHash());
    }

    [Fact]
    public void AnEngineerShowsWhatItBuildsInItsUnitView()
    {
        var tw = TestWorld.Flat(128).Army("uef");
        var eng = tw.Spawn("uef_t1_engineer", 1, new(60, 64))[0];
        tw.Run(1);
        var snap = new SimSnapshot();
        SnapshotWriter.Write(tw.W, snap);
        Assert.True(snap.TryGetUnit(eng.Index, eng.Generation, out var idle));
        Assert.Equal(-1, idle.WorkTarget);

        tw.Order([eng], Order.BuildAt(tw.W.Blueprints.IndexOf("uef_t1_power_generator"), new Vector2(64, 64)));
        tw.Run(60);
        SnapshotWriter.Write(tw.W, snap);
        Assert.True(snap.TryGetUnit(eng.Index, eng.Generation, out var v));
        Assert.Equal(BuilderMode.Build, v.WorkMode);
        Assert.True(v.WorkTarget >= 0);
        Assert.True(snap.TryGetUnit(v.WorkTarget, tw.W.Units.Gen[v.WorkTarget], out var site));
        Assert.Equal(site.Pos.X, v.WorkPos.X, 3);
        Assert.Equal(site.Pos.Z, v.WorkPos.Z, 3);
        Assert.True(v.WorkPos.Y > site.Pos.Y); // the centre of the hologram
    }

    [Fact]
    public void ACaptorShowsItsTargetInItsUnitView()
    {
        var tw = TestWorld.Flat(128).Army("uef").Army("cybran");
        var eng = tw.Spawn("uef_t1_engineer", 1, new(58, 64))[0];
        var radar = tw.Spawn("cybran_t1_radar", 1, new(66, 64), army: 1)[0];
        tw.Run(2);
        tw.Order([eng], Order.CaptureUnit(radar));
        tw.Run(60);
        var snap = new SimSnapshot();
        SnapshotWriter.Write(tw.W, snap);
        Assert.True(snap.TryGetUnit(eng.Index, eng.Generation, out var v));
        Assert.Equal(BuilderMode.Capture, v.WorkMode);
        Assert.Equal(radar.Index, v.WorkTarget);
    }
}
