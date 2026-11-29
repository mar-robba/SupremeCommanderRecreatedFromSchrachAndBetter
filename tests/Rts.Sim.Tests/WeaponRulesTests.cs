using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Testing;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>
/// (M4) Weapon rules from blueprints: TargetPriorities masks and ranks, turret arcs (Combat/WeaponArcs), area damage
/// falloff, DamageFriendly = false, damage over time (Combat/DamageOverTime), missile turn rate / fuel defaults.
/// </summary>
public class WeaponRulesTests
{
    private const float Deg = MathF.PI / 180f;

    private static ulong C(UnitCategory c) => (ulong)c;

    [Fact]
    public void PrioritiesCompileToMasksAndRankInListOrder()
    {
        var p = TargetPriorities.Compile("test", ["Tech3 Bomber", "Bomber", "Air -Transport", "All"])!.Value;
        ulong t3Bomber = C(UnitCategory.Air | UnitCategory.Bomber | UnitCategory.Tech3 | UnitCategory.Mobile);
        ulong t1Bomber = C(UnitCategory.Air | UnitCategory.Bomber | UnitCategory.Tech1 | UnitCategory.Mobile);
        ulong gunship = C(UnitCategory.Air | UnitCategory.Gunship | UnitCategory.Mobile);
        ulong transport = C(UnitCategory.Air | UnitCategory.Transport | UnitCategory.Mobile);
        ulong tank = C(UnitCategory.Land | UnitCategory.Mobile);
        Assert.Equal(0, TargetPriorities.Rank(p.Require, p.Exclude, t3Bomber));
        Assert.Equal(1, TargetPriorities.Rank(p.Require, p.Exclude, t1Bomber));
        Assert.Equal(2, TargetPriorities.Rank(p.Require, p.Exclude, gunship));
        Assert.Equal(3, TargetPriorities.Rank(p.Require, p.Exclude, transport)); // excluded from "Air -Transport"
        Assert.Equal(3, TargetPriorities.Rank(p.Require, p.Exclude, tank));
        // without "All" a target matching nothing ranks after every entry
        var q = TargetPriorities.Compile("test", ["Air"])!.Value;
        Assert.Equal(1, TargetPriorities.Rank(q.Require, q.Exclude, tank));
        Assert.Null(TargetPriorities.Compile("test", []));
        Assert.Throws<InvalidDataException>(() => TargetPriorities.Compile("test", ["Tech3 Bommer"]));
    }

    [Fact]
    public void DefaultsKeepTheOldRules()
    {
        var wb = new WeaponBlueprint();
        Assert.Equal(0.5f, wb.DamageFalloff);
        Assert.True(wb.DamageFriendly);
        Assert.Empty(wb.TargetPriorities);
        Assert.Equal(-180f, wb.YawMin);
        Assert.Equal(180f, wb.YawMax);
        Assert.False(wb.HullAimed);
        Assert.Null(wb.DoT);
        Assert.Equal(0f, wb.TurnRate);
        Assert.Equal(0f, wb.FuelTime);
        Assert.Equal(0.5f, new AreaDamageEvent().Falloff); // every non-weapon site keeps half damage at the edge
        // the catalog: a weapon without TurnRate steers at the old 5 rad/s
        var cat = new CombatCatalog(TestUtil.Db);
        float c = DMath.Cos(Systems.ProjectileSystem.HomingTurnRate * SimWorld.Dt);
        foreach (var bp in TestUtil.Db.All)
            for (int k = 0; k < cat.Units[bp.Index].Weapons.Length; k++)
                if (bp.Weapons[k].TurnRate == 0) Assert.Equal(c, cat.Units[bp.Index].Weapons[k].HomingCos);
    }

    private static WeaponInfo Arc(float minDeg, float maxDeg) =>
        new(WeaponKind.Direct, false, false, 30, 1, 1, 0.5f * Deg) { HasArc = true, ArcMin = minDeg * Deg, ArcMax = maxDeg * Deg };

    [Fact]
    public void TurretArcLimitsTargetsAndNeverSlewsThroughTheDeadZone()
    {
        var wi = Arc(-140, 140);
        float hull = 90 * Deg;
        var at = new Vector2(10, 10);
        Vector2 Dir(float relDeg) => at + DMath.Dir(hull + relDeg * Deg) * 20;
        Assert.True(WeaponArcs.InArc(wi, hull, at, Dir(0)));
        Assert.True(WeaponArcs.InArc(wi, hull, at, Dir(-139)));
        Assert.False(WeaponArcs.InArc(wi, hull, at, Dir(170)));
        Assert.False(WeaponArcs.InArc(wi, hull, at, Dir(-150)));
        // turret at +130, target at -130: the short way crosses the rear (dead zone); the arc turret goes through 0
        float turret = hull + 130 * Deg;
        float step = 10 * Deg;
        float rel0 = DMath.AngleDiff(hull, turret);
        turret = WeaponArcs.Slew(wi, turret, hull - 130 * Deg, hull, step);
        Assert.True(DMath.AngleDiff(hull, turret) < rel0, "the turret must turn back through the front");
        for (int k = 0; k < 40; k++) turret = WeaponArcs.Slew(wi, turret, hull - 130 * Deg, hull, step);
        Assert.Equal(-130f, DMath.AngleDiff(hull, turret) / Deg, 2);
        // a target in the dead zone: the turret stops at the arc edge
        for (int k = 0; k < 40; k++) turret = WeaponArcs.Slew(wi, turret, hull + 180 * Deg, hull, step);
        Assert.Equal(140f, DMath.AngleDiff(hull, turret) / Deg, 2);
    }

    // ---- area damage rules, through DoT pulses (DamageOverTime.Run adds them inside DamageSystem.Run) ----

    private const string Tank = "uef_t1_engineer"; // unarmed: the two armies do not shoot each other

    private static (Simulation sim, Vector2 c) NewGame()
    {
        var sim = TestUtil.NewSkirmish(seed: 42, mapSize: 256);
        TestUtil.ClearMapProps(sim.World);
        return (sim, new Vector2(128, 128));
    }

    private static void QueueBlast(SimWorld w, Vector2 c, float radius, float amount, int army, float falloff, bool friendly, int pulses = 2)
    {
        var wb = new WeaponBlueprint { DamageFalloff = falloff, DamageFriendly = friendly, DoT = new DotBlueprint { Pulses = pulses, Interval = 0.1f } };
        var ev = new AreaDamageEvent
        {
            Center = c, Radius = radius, Amount = amount, Source = UnitHandle.None, SourceArmy = army, Layers = LayerMask.All,
            Falloff = wb.DamageFalloff, SparesFriends = !wb.DamageFriendly,
        };
        DamageOverTime.Queue(w, wb, ev, true, UnitHandle.None, amount, UnitHandle.None, army);
    }

    [Fact]
    public void FalloffZeroIsFullDamageAcrossTheRadius()
    {
        var (sim, c) = NewGame();
        var w = sim.World;
        var near = TestUtil.Spawn(sim, Tank, 0, c + new Vector2(0, 0));
        var edge = TestUtil.Spawn(sim, Tank, 0, c + new Vector2(4, 0));
        float h0 = w.Units.Health[near.Index], h1 = w.Units.Health[edge.Index];
        QueueBlast(w, c, 4f, 50f, 1, falloff: 0f, friendly: true);
        TestUtil.Run(sim, 3);
        Assert.Equal(50f, h0 - w.Units.Health[near.Index], 0);
        Assert.Equal(50f, h1 - w.Units.Health[edge.Index], 0);
        // the old rule: half at the edge (r = blast radius + target radius)
        float r = 4f + w.BpOf(edge.Index).Radius;
        h1 = w.Units.Health[edge.Index];
        QueueBlast(w, c, 4f, 50f, 1, falloff: 0.5f, friendly: true);
        TestUtil.Run(sim, 3);
        float d = Vector2.Distance(w.Units.Pos[edge.Index], c);
        Assert.Equal(50f * (1 - 0.5f * d / r), h1 - w.Units.Health[edge.Index], 0);
    }

    [Fact]
    public void UnfriendlySplashSparesOwnUnitsAndDotRepeatsTheHit()
    {
        var (sim, c) = NewGame();
        var w = sim.World;
        var own = TestUtil.Spawn(sim, Tank, 1, c + new Vector2(-1.5f, 0));
        var enemy = TestUtil.Spawn(sim, Tank, 0, c + new Vector2(1.5f, 0));
        float ho = w.Units.Health[own.Index], he = w.Units.Health[enemy.Index];
        int spared0 = SimCoverage.Of(w).Events[(int)CoverageEvent.FriendlySplashSpared];
        QueueBlast(w, c, 4f, 20f, 1, falloff: 0f, friendly: false, pulses: 4); // 3 queued pulses, one per tick
        Assert.Single(DotState.Of(w).Pending);
        TestUtil.Run(sim, 6);
        Assert.Equal(ho, w.Units.Health[own.Index]);
        Assert.Equal(60f, he - w.Units.Health[enemy.Index], 0);
        Assert.Empty(DotState.Of(w).Pending);
        Assert.True(SimCoverage.Of(w).Events[(int)CoverageEvent.FriendlySplashSpared] >= spared0 + 3);
        Assert.True(SimCoverage.Of(w).Events[(int)CoverageEvent.DotPulse] >= 3);
    }

    [Fact]
    public void ArtilleryPrefersADefenseOverANearerTank()
    {
        // FA T1 mobile artillery TargetPriorities: "Structure Defense" before mobile units (data/blueprints, step 3).
        var (sim, c) = NewGame();
        var w = sim.World;
        var arty = TestUtil.Spawn(sim, "uef_t1_artillery", 0, c);
        TestUtil.Spawn(sim, "uef_t1_tank", 1, c + new Vector2(9, 0));
        var pd = TestUtil.Spawn(sim, "uef_t1_point_defense", 1, c + new Vector2(17, 0)); // both in vision and range
        TestUtil.Run(sim, 5);
        Assert.Equal(pd, w.Units.Weapons[arty.Index * UnitStore.MaxWeapons].Target);
        Assert.True(SimCoverage.Of(w).Events[(int)CoverageEvent.TargetPriorityChosen] >= 1);
    }

    [Fact]
    public void HullAimedRiotgunTurnsItsHullToTheTarget()
    {
        // FA Riotgun01 (UEF T2 amphibious tank): TurretYawRange 10, SlavedToBody: the hull turns to a target off the arc.
        var (sim, c) = NewGame();
        var w = sim.World;
        var tank = TestUtil.Spawn(sim, "uef_t2_amphibious_tank", 0, c, heading: 0f);
        TestUtil.Spawn(sim, "uef_t1_engineer", 1, c + new Vector2(0, 14));
        TestUtil.Run(sim, 40);
        float h = w.Units.Heading[tank.Index];
        Assert.True(MathF.Abs(MathF.Cos(h)) < 0.2f && MathF.Sin(h) > 0.95f, $"heading {h} should face +z");
        Assert.True(SimCoverage.Of(w).Events[(int)CoverageEvent.HullTurnToTarget] >= 1);
    }

    [Fact]
    public void MissileOutOfFuelStopsSteeringAndFalls()
    {
        // FA ProjectileLifetime of the UEF T2 MML rocket = FuelTime 20 s (data/blueprints, step 3): a missile lives
        // FuelTime + FuelFallTime; in the last FuelFallTime seconds it no longer homes and falls under gravity.
        var (sim, c) = NewGame();
        var w = sim.World;
        int bp = w.Blueprints.IndexOf("uef_t2_mobile_missile");
        Assert.True(w.Blueprints[bp].Weapons[0].FuelTime > 0);
        var target = TestUtil.Spawn(sim, "uef_t1_tank", 1, c + new Vector2(60, 0));
        float h = w.Terrain.GetHeight(c.X, c.Y) + 20f;
        int Fire(float timeLeft)
        {
            int p = w.Projectiles.Spawn(new Vector3(c.X, h, c.Y), new Vector3(0, 0, 10f), 0, UnitHandle.None, bp, 0,
                target, new Vector3(c.X + 60, h, c.Y), 10f, 0f, timeLeft, 0f);
            w.Projectiles.Flags[p] = ProjectileFlags.Homing;
            return p;
        }
        int fresh = Fire(20f + Systems.ProjectileSystem.FuelFallTime);
        int spent = Fire(Systems.ProjectileSystem.FuelFallTime - 0.05f); // out of fuel from its first step
        TestUtil.Run(sim, 5);
        var P = w.Projectiles;
        Assert.True(P.Alive[fresh] && P.Alive[spent]);
        Assert.Equal(ProjectileFlags.Homing, P.Flags[fresh] & (ProjectileFlags.Homing | ProjectileFlags.OutOfFuel));
        Assert.True(P.Vel[fresh].X > 1f, "the fueled missile turns toward its target (+x)");
        Assert.Equal(ProjectileFlags.OutOfFuel, P.Flags[spent] & (ProjectileFlags.Homing | ProjectileFlags.OutOfFuel));
        Assert.True(P.Gravity[spent] > 0f && P.Vel[spent].Y < 0f, "out of fuel it falls");
        Assert.True(MathF.Abs(P.Vel[spent].X) < 0.5f, "and no longer steers");
        Assert.True(SimCoverage.Of(w).Events[(int)CoverageEvent.MissileOutOfFuel] >= 1);
    }
}
