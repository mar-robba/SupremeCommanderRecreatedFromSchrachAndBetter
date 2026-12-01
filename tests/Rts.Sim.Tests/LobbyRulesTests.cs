using System.Numerics;
using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Rules;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M8) Lobby rules: share conditions, unit restrictions, AI cheat multipliers, no-rush timer.</summary>
public class LobbyRulesTests
{
    private static Simulation Make(GameOptions o, int players = 2, int[]? teams = null, bool[]? ai = null) =>
        GameSetup.CreateSkirmish(TestUtil.Db, new SkirmishSettings
        {
            Seed = 42, MapSize = 256, Players = players, AiPlayers = ai ?? new bool[players], Teams = teams, Options = o,
        });

    private static Snapshot.SimSnapshot Snap(SimWorld w) => new() { Options = w.Options, Tick = w.Tick };

    private static int Role(SimWorld w, int army, string role) => GameOptionsTests.Role(w, army, role);

    private static UnitHandle Spawn(SimWorld w, int army, string role, float dx = 12)
    {
        int bp = Role(w, army, role);
        var near = EconomyTestUtil.CommanderPos(w, army);
        var p = w.Blueprints[bp].IsStructure ? EconomyTestUtil.FindSite(w, w.Blueprints[bp].Id, near, 12, 40) : near + new Vector2(dx, 0);
        return w.SpawnUnit(bp, army, p, 0, complete: true);
    }

    // ------------------------------------------------------------------ share

    [Fact]
    public void FullShareGivesUnitsAndResourcesToTheStrongestLivingAlly()
    {
        var sim = Make(new GameOptions { Share = ShareCondition.FullShare }, 3, [1, 1, 2]);
        var w = sim.World;
        var pgen = Spawn(w, 1, FactionRoles.PgenT1);
        var tank = Spawn(w, 1, FactionRoles.TankT1);
        sim.Step();
        w.Armies[0].Eco.Mass = 0;
        float mass1 = w.Armies[1].Eco.Mass;
        Assert.True(mass1 > 0);
        w.KillUnit(w.Armies[1].Commander.Index, UnitHandle.None);
        EconomyTestUtil.Ticks(sim, 3);
        Assert.True(w.Armies[1].Defeated);
        Assert.True(w.Units.IsActive(pgen) && w.Units.IsActive(tank));
        Assert.Equal(0, w.Units.Army[pgen.Index]);
        Assert.Equal(0, w.Units.Army[tank.Index]);
        Assert.True(w.Armies[0].Stats.MassReceived > 0);
        Assert.Equal(-1, w.WinningTeam); // army 2 still alive
        Assert.Equal(-1, FullShare.Heir(w, 2)); // army 2 has no ally
    }

    [Fact]
    public void FullShareWithoutALivingAllyDestroysTheUnitsAndShareUntilDeathAlwaysDoes()
    {
        foreach (var share in new[] { ShareCondition.FullShare, ShareCondition.ShareUntilDeath })
        {
            var sim = Make(new GameOptions { Share = share }, 3, [1, 1, 2]);
            var w = sim.World;
            var pgen = Spawn(w, 2, FactionRoles.PgenT1);
            var allyPgen = Spawn(w, 1, FactionRoles.PgenT1);
            sim.Step();
            w.KillUnit(w.Armies[2].Commander.Index, UnitHandle.None); // army 2 has no ally
            if (share == ShareCondition.ShareUntilDeath) w.KillUnit(w.Armies[1].Commander.Index, UnitHandle.None);
            EconomyTestUtil.Ticks(sim, 3);
            Assert.False(w.Units.IsActive(pgen));
            if (share == ShareCondition.ShareUntilDeath) Assert.False(w.Units.IsActive(allyPgen));
        }
    }

    [Fact]
    public void FullShareHeirIsTheAllyWithTheHighestScore()
    {
        var sim = Make(new GameOptions { Share = ShareCondition.FullShare }, 3, [1, 1, 1]);
        var w = sim.World;
        w.Armies[2].Stats.UnitsKilled = 5;
        Assert.Equal(2, FullShare.Heir(w, 0));
        Assert.Equal(2, FullShare.Heir(w, 1));
        Assert.Equal(0, FullShare.Heir(w, 2)); // tie 0 / 1: the lowest index
    }

    // ------------------------------------------------------------------ restrictions

    [Fact]
    public void RestrictionMasksFollowCategoriesAndRoles()
    {
        var db = TestUtil.Db;
        var air = Restrictions.Build(db, UnitRestrictions.NoAir);
        var t3 = Restrictions.Build(db, UnitRestrictions.NoT3);
        var scu = Restrictions.Build(db, UnitRestrictions.NoSupportCommanders);
        var nukes = Restrictions.Build(db, UnitRestrictions.NoNukes);
        foreach (var f in db.Factions.All)
        {
            int R(string role) => f.Role(role);
            Assert.True(air[R(FactionRoles.AirFactoryT1)]);
            Assert.True(air[R(FactionRoles.InterceptorT1)]);
            Assert.False(air[R(FactionRoles.LandFactoryT1)]);
            Assert.True(t3[R(FactionRoles.EngineerT3)]);
            Assert.False(t3[R(FactionRoles.EngineerT2)]);
            Assert.True(scu[R(FactionRoles.Scu)]);
            Assert.True(scu[R(FactionRoles.QuantumGateway)]); // builds nothing else
            Assert.True(nukes[R(FactionRoles.NukeSilo)]);
            Assert.False(nukes[R(FactionRoles.AntiNuke)]);
            Assert.False(nukes[R(FactionRoles.Tml)]);
        }
        var all = Restrictions.Build(db, (UnitRestrictions)0x3FF);
        for (int i = 0; i < db.Count; i++)
            if (db[i].Has(UnitCategory.Commander)) Assert.False(all[i], db[i].Id);
        Assert.DoesNotContain(true, Restrictions.Build(db, UnitRestrictions.None));
    }

    [Fact]
    public void NoBuildPathMakesARestrictedUnit()
    {
        var sim = Make(new GameOptions { Restrictions = UnitRestrictions.NoAir | UnitRestrictions.NoT3, Cheats = true });
        var w = sim.World;
        int airFac = Role(w, 0, FactionRoles.AirFactoryT1), landFac = Role(w, 0, FactionRoles.LandFactoryT1);
        int tank = Role(w, 0, FactionRoles.TankT1), eng3 = Role(w, 0, FactionRoles.EngineerT3), scout = Role(w, 0, FactionRoles.AirScoutT1);
        var cmd = w.Armies[0].Commander;
        var site = EconomyTestUtil.FindSite(w, w.Blueprints[airFac].Id, EconomyTestUtil.CommanderPos(w, 0), 12, 40);
        sim.Step([new IssueOrderCommand(0, [cmd], Order.BuildAt(airFac, site), false)]);
        Assert.True(w.Units.Orders[cmd.Index].IsEmpty); // engineer order refused
        sim.Step([new DebugSpawnCommand(0, scout, site, 2)]); // sandbox spawn refused
        Assert.Empty(EconomyTestUtil.UnitsOf(w, 0, w.Blueprints[scout].Id));
        var fac = Spawn(w, 0, FactionRoles.LandFactoryT1);
        sim.Step([new FactoryEnqueueCommand(0, [fac], eng3, 2), new FactoryEnqueueCommand(0, [fac], tank, 1)]);
        Assert.Equal([tank], w.Units.Factory[fac.Index].Queue!); // T3 refused (and not in a T1 list anyway), tank queued
        Assert.True(Restrictions.Allowed(w, landFac));
        Assert.False(Restrictions.Allowed(w, airFac));
        Assert.True(Snap(w).IsRestricted(w.Blueprints, airFac));
        // A T2 mex cannot upgrade to the banned T3 mex.
        var mexAt = TestWorld.NearestDeposit(w, EconomyTestUtil.CommanderPos(w, 0), Map.DepositType.Mass);
        var mex2 = w.SpawnUnit(Role(w, 0, FactionRoles.MexT2), 0, mexAt, 0, complete: true);
        sim.Step([new UpgradeCommand(0, [mex2])]);
        Assert.False(w.Units.Upgrade[mex2.Index].Active);
        Assert.True(Testing.SimCoverage.Of(w).Events[(int)Testing.CoverageEvent.RestrictedBuildRefused] > 0);
    }

    [Fact]
    public void AiRosterDropsRestrictedRoles()
    {
        var db = TestUtil.Db;
        var mask = Restrictions.Build(db, UnitRestrictions.NoNaval | UnitRestrictions.NoExperimentals);
        foreach (var f in db.Factions.All)
        {
            var r = new AiRoster(db, f.Id, mask);
            Assert.Equal(-1, r.NavalFactory[1]);
            Assert.Equal(-1, r.Frigate1);
            Assert.Equal(-1, r.ExpLand);
            Assert.True(r.LandFactory[1] >= 0);
            Assert.True(new AiRoster(db, f.Id).NavalFactory[1] >= 0);
        }
    }

    [Fact]
    public void RestrictionSpecRoundTrips()
    {
        var o = GameOptions.Parse("restrict=noair+NoNukes,share=full,aires=1.5,aibuild=2,norush=10,norushradius=80");
        Assert.Equal(UnitRestrictions.NoAir | UnitRestrictions.NoNukes, o.Restrictions);
        Assert.Equal(ShareCondition.FullShare, o.Share);
        Assert.Equal(1.5f, o.AiResourceMult);
        Assert.Equal(2f, o.AiBuildMult);
        Assert.Equal(10, o.NoRushMinutes);
        Assert.Equal(80f, o.NoRushRadius);
        Assert.True(GameOptions.Parse(o.ToSpec()).SameAs(o), o.ToSpec());
        Assert.Throws<FormatException>(() => GameOptions.Parse("restrict=nobananas"));
        Assert.Throws<FormatException>(() => GameOptions.Parse("aires=0"));
        Assert.Equal(ShareCondition.ShareUntilDeath, new GameOptions().Share);
        Assert.Equal(ShareCondition.FullShare, GameOptions.SetupDefaults().Share);
    }

    // ------------------------------------------------------------------ AI multipliers

    [Fact]
    public void AiMultipliersGoToAiArmiesOnlyAndScaleIncomeAndBuildRate()
    {
        var o = new GameOptions { AiResourceMult = 2f, AiBuildMult = 3f };
        var sim = Make(o, 2, null, [false, true]);
        var w = sim.World;
        Assert.Equal(1f, w.Armies[0].IncomeMult);
        Assert.Equal(1f, w.Armies[0].BuildMult);
        Assert.Equal(2f, w.Armies[1].IncomeMult);
        Assert.Equal(3f, w.Armies[1].BuildMult);
        Assert.All(Make(new GameOptions(), 2, null, [true, true]).World.Armies, a => Assert.True(a.IncomeMult == 1f && a.BuildMult == 1f));

        // Same world, two humans; army 1 gets the multipliers by hand: income x2, build progress x3.
        var a = Make(new GameOptions());
        var wa = a.World;
        wa.Armies[1].IncomeMult = 2f;
        wa.Armies[1].BuildMult = 3f;
        int pgen = Role(wa, 0, FactionRoles.PgenT1);
        var c0 = wa.Armies[0].Commander; var c1 = wa.Armies[1].Commander;
        var s0 = EconomyTestUtil.FindSite(wa, wa.Blueprints[pgen].Id, EconomyTestUtil.CommanderPos(wa, 0), 10, 40);
        var s1 = EconomyTestUtil.FindSite(wa, wa.Blueprints[pgen].Id, EconomyTestUtil.CommanderPos(wa, 1), 10, 40);
        a.Step([new IssueOrderCommand(0, [c0], Order.BuildAt(pgen, s0), false), new IssueOrderCommand(1, [c1], Order.BuildAt(Role(wa, 1, FactionRoles.PgenT1), s1), false)]);
        EconomyTestUtil.Ticks(a, 3);
        Assert.Equal(wa.Armies[0].Eco.EnergyIncome * 2f, wa.Armies[1].Eco.EnergyIncome, 3);
        EconomyTestUtil.Ticks(a, 60);
        float f0 = Fraction(wa, 0, pgen), f1 = Fraction(wa, 1, Role(wa, 1, FactionRoles.PgenT1));
        Assert.True(f0 > 0 && f1 > f0 * 2f, $"{f0} {f1}");
    }

    private static float Fraction(SimWorld w, int army, int bp)
    {
        var l = EconomyTestUtil.UnitsOf(w, army, w.Blueprints[bp].Id);
        return l.Count == 0 ? 0 : w.Units.BuildFraction[l[0]];
    }

    // ------------------------------------------------------------------ no-rush

    [Fact]
    public void NoRushHoldsUnitsInTheirZoneUntilTheTimerEnds()
    {
        var sim = Make(new GameOptions { NoRushMinutes = 1, NoRushRadius = 30 });
        var w = sim.World;
        var start = w.Armies[0].StartPos;
        Assert.Equal(EconomyTestUtil.CommanderPos(w, 0), start);
        var tank = Spawn(w, 0, FactionRoles.TankT1, 5);
        var far = w.Armies[1].StartPos;
        sim.Step([new IssueOrderCommand(0, [tank], Order.MoveTo(far), false)]);
        Assert.Equal(600 - 1, Snap(w).NoRushTicksLeft);
        EconomyTestUtil.Ticks(sim, 300);
        Assert.True(DMath.Distance(w.Units.Pos[tank.Index], start) <= 30.01f);
        Assert.True(Testing.SimCoverage.Of(w).Events[(int)Testing.CoverageEvent.NoRushHeld] > 0);
        // Targets inside the enemy zone are dropped; own zone is fine.
        Assert.True(NoRush.InForeignZone(w, 0, far, 30 * 30));
        Assert.False(NoRush.InForeignZone(w, 0, start, 30 * 30));
        EconomyTestUtil.Ticks(sim, 400); // timer over at tick 600: the tank leaves
        Assert.Equal(0, NoRush.TicksLeft(w.Options, w.Tick));
        sim.Step([new IssueOrderCommand(0, [tank], Order.MoveTo(far), false)]);
        EconomyTestUtil.Ticks(sim, 200);
        Assert.True(DMath.Distance(w.Units.Pos[tank.Index], start) > 31f);
    }

    [Fact]
    public void NoRushDropsWeaponTargetsInForeignZones()
    {
        var sim = Make(new GameOptions { NoRushMinutes = 5, NoRushRadius = 40 });
        var w = sim.World;
        var enemy = w.Armies[1].Commander;
        var tank = Spawn(w, 0, FactionRoles.TankT1, 5);
        sim.Step(); // the new unit joins the alive list
        w.Units.WeaponsOf(tank.Index)[0].Target = enemy;
        Rules.NoRush.Run(w);
        Assert.False(w.Units.IsActive(w.Units.WeaponsOf(tank.Index)[0].Target));
        Assert.Equal(0, NoRush.TicksLeft(new GameOptions(), 0));
    }
}
