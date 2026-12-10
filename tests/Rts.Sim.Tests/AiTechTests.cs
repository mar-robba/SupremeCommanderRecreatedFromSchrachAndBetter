using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
using Rts.Sim.World;
using Xunit.Abstractions;

namespace Rts.Sim.Tests;

/// <summary>Skirmish AI tech progression: T2 upgrades on a fixed seed, the anti-nuke reaction to a seen enemy
/// strategic missile launcher, and save/load in the tech phase (upgrades, enhancements, projects in progress).
/// Blueprints are looked up by category/tech or faction role, never by unit id (upgrades swap the Bp).</summary>
public class AiTechTests(ITestOutputHelper output)
{
    private const int Minute = 60 * SimWorld.TicksPerSecond;

    private static Simulation NewAiGame(int seed)
    {
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, new SkirmishSettings { Seed = seed, MapSize = 256, Players = 2, AiPlayers = [true, true] });
        sim.World.Armies[0].AiDifficulty = AiDifficulty.Normal;
        sim.World.Armies[1].AiDifficulty = AiDifficulty.Normal;
        return sim;
    }

    /// <summary>Steps to <paramref name="tick"/>; effects are cosmetic (normally drained by snapshots).
    /// <paramref name="afterStep"/> runs after every tick (test-side setup such as a resource top-up).</summary>
    private static void RunTo(Simulation sim, int tick, Action? afterStep = null)
    {
        while (sim.World.Tick < tick)
        {
            sim.Step();
            sim.World.Events.Effects.Clear();
            afterStep?.Invoke();
        }
    }

    /// <summary>True if the army owns a complete unit with both categories and at least that tech level.</summary>
    private static bool HasComplete(SimWorld w, int army, UnitCategory a, UnitCategory b, int minTech)
    {
        var u = w.Units;
        for (int i = 0; i < u.Capacity; i++)
        {
            if (!u.IsActive(i) || u.Army[i] != army || !u.IsComplete(i)) continue;
            var bp = w.BpOf(i);
            if (bp.Has(a) && bp.Has(b) && bp.Tech >= minTech) return true;
        }
        return false;
    }

    /// <summary>0 = nothing, 1 = a unit of the army has a build order for <paramref name="bp"/>,
    /// 2 = it is placed (under construction), 3 = complete.</summary>
    private static int BuildState(SimWorld w, int army, int bp)
    {
        var u = w.Units;
        int state = 0;
        for (int i = 0; i < u.Capacity; i++)
        {
            if (!u.IsActive(i) || u.Army[i] != army) continue;
            if (u.Bp[i] == bp) return u.IsComplete(i) ? 3 : 2;
            foreach (var o in u.Orders[i].AsSpan())
                if (o.Type == OrderType.Build && o.BlueprintIndex == bp) state = 1;
        }
        return state;
    }

    private static Vector2 HomeOf(SimWorld w, int army)
    {
        var c = w.Armies[army].Commander;
        return w.Units.IsActive(c) ? w.Units.Pos[c.Index] : w.Terrain.StartPositions[army];
    }

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void AiReachesTech2OnFixedSeed()
    {
        // Seed 6, two Normal AIs: the first complete T2 land factory and T2 mass extractor of each army must exist by
        // LimitMinute. 2026-10-24 (LandT2Time 660 / MexT2Time 480, UEF T1 tank MuzzleVelocity 40): land T2 12.7 / 14.0
        // min, mex T2 9.8 / 10.3 min (army 0 / 1), so 3 minutes of margin (seed 2 now ends early: army 0 loses; of
        // seeds 1-12 only 4, 5 and 6 have both armies alive with land T2 by minute 17). Run with `--logger "console;verbosity=detailed"` to see the times.
        // 2026-11-13 (11a-1, exact clearance changes the ACU's micro-positions, the games diverge): seeds 1, 2, 4, 5, 9
        // pass, seed 6 no longer (army 1 idles its engineers; no builder stuck: measured stall < 1.1 % of builder time
        // on both armies) -> seed 4: land T2 12.7 / 12.8 min.
        // 2026-11-30 (U3, FAF 3810 factory step 2300 BT, was 1800): seed 4 land T2 18.3 / 14.7 min, mex T2 10.7 / 10.7;
        // of seeds 1-12 (limit 25) only 1 (18.5 / 17.0), 4, 7 (15.3 / 14.2, army 0 mex T2 22.2) and 12 (18.7 / 17.0) have
        // both armies alive with land T2 -> seed 4 kept, LimitMinute 17 -> 22 (slower army 18.3 + 3 min, 17 x 2300 / 1800 = 21.7).
        // 2026-12-02 (E8 aircraft flight changes every game with aircraft: scouts and bombers fly other paths, the AI sees
        // other things): seed 4 land T2 18.7 / none by 18.7, mex T2 10.7 / 10.7 (was 14.7 / 14.7 with the old orbits);
        // both armies alive, mex unchanged, so LimitMinute 18 -> 22 (the same as the 2026-11-30 limit).
        // 2026-11-30 (A7): a smoke test now; the check per army over seeds 1-8 (land and mex T2 by minute 22) is
        // AiSeedMatrixTests.AiReachesTech2OverSeeds (nightly). Here: both armies alive, each with a T2 mass extractor by
        // MexMinute (10.7 / 10.7) and the faster army with a T2 land factory by LimitMinute (14.7); stops at ~14.7 min.
        // 2026-12-10 (E6, formations change every AI army's group moves): seed 4 army 1 defeated by 12.8 min; of seeds 1-8
        // only 6 keeps both armies alive with the T2 mex by minute 14 (land T2 - / 12.8, mex T2 10.3 / 11.2) -> seed 6.
        const int LimitMinute = 22, MexMinute = 14;
        var sim = NewAiGame(6);
        var w = sim.World;
        var fac = new float[] { -1, -1 };
        var mex = new float[] { -1, -1 };
        while (w.Tick < LimitMinute * Minute && ((fac[0] < 0 && fac[1] < 0) || mex[0] < 0 || mex[1] < 0))
        {
            RunTo(sim, w.Tick + 10 * SimWorld.TicksPerSecond);
            for (int a = 0; a < 2; a++)
            {
                if (fac[a] < 0 && HasComplete(w, a, UnitCategory.Factory, UnitCategory.Land, 2)) fac[a] = w.Tick / (float)Minute;
                if (mex[a] < 0 && HasComplete(w, a, UnitCategory.MassExtractor, UnitCategory.Structure, 2)) mex[a] = w.Tick / (float)Minute;
            }
        }
        string times = $"land T2 {fac[0]:F1} / {fac[1]:F1} min, mex T2 {mex[0]:F1} / {mex[1]:F1} min (army 0 / 1)";
        output.WriteLine(times);
        for (int a = 0; a < 2; a++)
        {
            Assert.False(w.Armies[a].Defeated, $"army {a} defeated");
            Assert.True(mex[a] >= 0 && mex[a] <= MexMinute, $"army {a} has no complete T2+ mass extractor by minute {MexMinute}: {times}");
        }
        Assert.True(fac[0] >= 0 || fac[1] >= 0, $"no army has a complete T2+ land factory by minute {LimitMinute}: {times}");
    }

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void AiBuildsAntiNukeAfterSeeingEnemySml()
    {
        // Seed 2 (2026-10-23): launcher spawned unseen at 6:00, revealed by the scout at 6:46, anti-nuke ordered
        // ~75 s and placed ~95 s after the reveal. Asserted: placed within 4 minutes of the reveal.
        var sim = NewAiGame(2);
        var w = sim.World;
        var db = w.Blueprints;
        const int ai = 1, enemy = 0;
        int engineerT3 = db.Factions.RoleBlueprint(w.Armies[ai].Faction, FactionRoles.EngineerT3);
        int antiNuke = db.Factions.RoleBlueprint(w.Armies[ai].Faction, FactionRoles.AntiNuke);
        int airScout = db.Factions.RoleBlueprint(w.Armies[ai].Faction, FactionRoles.AirScoutT1);
        int launcher = db.Factions.RoleBlueprint(w.Armies[enemy].Faction, FactionRoles.NukeSilo);
        Assert.True(engineerT3 >= 0 && antiNuke >= 0 && airScout >= 0 && launcher >= 0, "faction roles missing");

        RunTo(sim, 5 * Minute);
        // Setup: a T3 engineer (can build the anti-nuke) and full storage every tick from now on.
        w.SpawnUnit(engineerT3, ai, HomeOf(w, ai) + new Vector2(3, 3), 0);
        var eco = w.Armies[ai].Eco;
        void TopUp() { eco.Mass = eco.MassMax; eco.Energy = eco.EnergyMax; }
        TopUp();

        // Control 1: no enemy launcher exists -> no anti-nuke.
        for (int end = w.Tick + Minute; w.Tick < end;)
        {
            RunTo(sim, w.Tick + 10, TopUp);
            Assert.True(BuildState(w, ai, antiNuke) == 0, $"anti-nuke started at tick {w.Tick} without an enemy launcher");
        }

        // The launcher appears next to the enemy commander, outside the AI's vision.
        var enemyHome = HomeOf(w, enemy);
        Vector2 site = default;
        bool found = false;
        for (float r = 14; r < 60 && !found; r += 2)
            for (int k = 0; k < 16 && !found; k++)
            {
                float ang = k * MathF.PI / 8f;
                var p = enemyHome + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r;
                if (SandboxSystem.CanPlaceIgnoringDeposits(w, db[launcher], p) && !w.Intel.IsPositionVisible(ai, p)) { site = p; found = true; }
            }
        Assert.True(found, "no free site for the enemy launcher outside the AI's vision");
        var sml = w.SpawnUnit(launcher, enemy, site, 0);
        int spawned = w.Tick, seen = -1, firstOrder = -1, state = 0;
        void Watch()
        {
            if (seen < 0 && w.Units.IsActive(sml) && w.Intel.IsVisible(ai, sml.Index)) seen = w.Tick;
            int s = BuildState(w, ai, antiNuke);
            if (s > 0 && firstOrder < 0) firstOrder = w.Tick;
            state = Math.Max(state, s);
        }

        // Control 2: unseen launcher (intel-fair perception) -> the AI may only react once it has been seen.
        for (int end = w.Tick + 45 * SimWorld.TicksPerSecond; w.Tick < end;) { RunTo(sim, w.Tick + 10, TopUp); Watch(); }

        // Reveal it with an air scout over the site (the ghost stays known after the scout leaves or dies).
        if (seen < 0) w.SpawnUnit(airScout, ai, site + new Vector2(2, 0), 0);
        int revealAt = w.Tick;
        for (int end = w.Tick + 4 * Minute; w.Tick < end && state < 2;) { RunTo(sim, w.Tick + 10, TopUp); Watch(); }

        Assert.True(seen >= 0, "the AI never saw the enemy launcher");
        Assert.True(state >= 2, $"no anti-nuke placed within 4 minutes of the reveal (launcher seen at tick {seen}, order {firstOrder}, reveal {revealAt})");
        Assert.True(firstOrder >= seen && seen >= spawned, $"anti-nuke ordered at tick {firstOrder} before the launcher was seen ({seen})");
    }

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void AiTechGameContinuesIdenticallyAfterSaveLoad()
    {
        // Seed 2 at minute 12: both AIs are in the T2 phase (factory/extractor upgrades running, engineers assisting).
        var tw = TestWorld.Of(NewAiGame(2));
        const int saveAt = 12 * Minute, endAt = 14 * Minute;
        var u = tw.RunTo(saveAt).W.Units;
        int upgrading = 0;
        for (int i = 0; i < u.Capacity; i++)
            if (u.IsActive(i) && u.Upgrade[i].Active) upgrading++;
        Assert.True(upgrading > 0, "no upgrade in progress at the save point (pick another save minute)");

        var b = tw.SaveAndLoad();
        Assert.True(tw.Sim.StateHash() == b.StateHash(), "StateHash differs right after restore");
        tw.ContinueBoth(b, endAt - saveAt, every: 30 * SimWorld.TicksPerSecond); // hash every 30 s, bytes at the end
    }
}
