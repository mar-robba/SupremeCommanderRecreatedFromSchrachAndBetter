using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.World;
using Xunit.Abstractions;

namespace Rts.Sim.Tests;

/// <summary>(A7) A soak test: it runs only with RTS_SOAK=1 (check.py nightly, line "ai seeds"); the sim suite's shards
/// filter it out with <c>Category!=soak</c> and a plain <c>dotnet test</c> skips it.</summary>
public sealed class SoakFactAttribute : FactAttribute
{
    public SoakFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("RTS_SOAK") != "1")
            Skip = "soak: python3 -I tools/test/check.py nightly --only \"ai seeds\" (or RTS_SOAK=1 dotnet test --filter Category=soak)";
    }
}

/// <summary>(A7) The skirmish AI checks over seeds (AI_TUNING "Method: many games, never one"): each test plays two
/// Normal AIs on a 256 map for seeds 1-8 and asserts how many games (or armies) pass, a threshold measured on main with
/// a margin (the numbers are in each test). One line per game goes to the test output, and one "SEEDS" line per check
/// that check.py prints. The single-seed tests these extend stay in the sim suite as smoke tests:
/// AiTechTests.AiReachesTech2OnFixedSeed, AiTests.AiVersusAiReachesCombat, AiNavyTests.*,
/// AiTransportTests.IslandAiDropsLandUnitsOnEnemyIsland.</summary>
[Trait("Category", "soak")]
public class AiSeedMatrixTests(ITestOutputHelper output)
{
    private const int Minute = 60 * SimWorld.TicksPerSecond;
    private static readonly int[] Seeds = [1, 2, 3, 4, 5, 6, 7, 8];

    private static TestWorld Game(int seed, MapPreset preset) =>
        TestWorld.Skirmish(new SkirmishSettings { Seed = seed, MapSize = 256, Players = 2, AiPlayers = [true, true], MapPreset = preset },
            AiDifficulty.Normal);

    private void Check(string check, int passed, int of, int min, List<string> games)
    {
        foreach (var g in games) output.WriteLine(g);
        output.WriteLine($"SEEDS {check}: {passed}/{of} (need >= {min})");
        Assert.True(passed >= min, $"{check}: {passed} of {of} pass, need >= {min}\n{string.Join("\n", games)}");
    }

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

    /// <summary>The armies (of 16) that own a complete T2 land factory and a complete T2 mass extractor by minute 22
    /// (AiTechTests.AiReachesTech2OnFixedSeed's check, per army over seeds; a defeated army counts as failed).</summary>
    [SoakFact]
    public void AiReachesTech2OverSeeds()
    {
        // Measured 2026-11-30 (main 080fa2c): 9 of 16 (seeds 1 and 4 both armies; 2, 3, 6 one army, the other defeated;
        // 7 army 0 mex T2 after 22; 8 army 0 no land T2; 5 army 0 defeated at 14.2) -> at least 6.
        const int LimitMinute = 22, MinArmies = 6;
        var games = new List<string>();
        int passed = 0;
        foreach (int seed in Seeds)
        {
            var tw = Game(seed, MapPreset.Plains);
            var w = tw.W;
            var fac = new float[] { -1, -1 };
            var mex = new float[] { -1, -1 };
            while (w.Tick < LimitMinute * Minute && (fac[0] < 0 || fac[1] < 0 || mex[0] < 0 || mex[1] < 0)
                   && !w.Armies[0].Defeated && !w.Armies[1].Defeated)
            {
                tw.RunTo(w.Tick + 10 * SimWorld.TicksPerSecond);
                for (int a = 0; a < 2; a++)
                {
                    if (fac[a] < 0 && HasComplete(w, a, UnitCategory.Factory, UnitCategory.Land, 2)) fac[a] = w.Tick / (float)Minute;
                    if (mex[a] < 0 && HasComplete(w, a, UnitCategory.MassExtractor, UnitCategory.Structure, 2)) mex[a] = w.Tick / (float)Minute;
                }
            }
            int ok = 0;
            for (int a = 0; a < 2; a++)
                if (!w.Armies[a].Defeated && fac[a] >= 0 && mex[a] >= 0) ok++;
            passed += ok;
            games.Add($"seed {seed}: land T2 {fac[0]:F1} / {fac[1]:F1}, mex T2 {mex[0]:F1} / {mex[1]:F1} min, defeated " +
                      $"{w.Armies[0].Defeated} / {w.Armies[1].Defeated}, minute {w.Tick / (float)Minute:F1}: {ok}/2");
        }
        Check($"tech2 by minute {LimitMinute} (armies)", passed, 2 * Seeds.Length, MinArmies, games);
    }

    /// <summary>The games with 10 unit deaths within 8 minutes, both commanders alive at that point and a wave launched
    /// (AiTests.AiVersusAiReachesCombat over seeds, map props kept); the same games must stay dry: nothing naval and no
    /// island mode on plains at minute 8 in every game (AiNavyTests.PlainsAiBuildsNothingNaval over seeds).</summary>
    [SoakFact]
    public void AiReachesCombatOverSeeds()
    {
        // Measured 2026-11-30 (main 080fa2c): combat 6 of 8 (10th death at minute 5.0-6.3 in all 8; seeds 3 and 6 no wave
        // launched by minute 8) -> at least 4; dry 8 of 8 -> all (an AI never goes naval on a dry map).
        const int MinGames = 4, MinDry = 8;
        var games = new List<string>();
        int passed = 0, dry = 0;
        foreach (int seed in Seeds)
        {
            var tw = Game(seed, MapPreset.Plains);
            var w = tw.W;
            var deaths = new int[2];
            int tenth = -1;
            bool acus = false;
            while (w.Tick < 8 * Minute)
            {
                tw.Sim.Step();
                foreach (var e in w.Events.Effects)
                    if (e.Kind == EffectKind.UnitDeath && (uint)e.Army < 2u) deaths[e.Army]++;
                w.Events.Effects.Clear();
                if (tenth < 0 && deaths[0] + deaths[1] >= 10)
                {
                    tenth = w.Tick;
                    acus = w.Units.IsActive(w.Armies[0].Commander) && w.Units.IsActive(w.Armies[1].Commander);
                }
            }
            var st = AiSystem.StateOf(w)!;
            int waves = st.Brain(0).Military.WavesLaunched + st.Brain(1).Military.WavesLaunched;
            bool ok = tenth >= 0 && acus && waves > 0;
            bool isDry = true;
            for (int a = 0; a < 2; a++)
            {
                var b = st.Brain(a);
                if (b.Navy.Active || b.Navy.FactoriesOrdered + b.Stats.Naval > 0 || b.Transport.Island || b.Transport.TransportsOrdered > 0)
                    isDry = false;
            }
            if (ok) passed++;
            if (isDry) dry++;
            games.Add($"seed {seed}: deaths {deaths[0]}+{deaths[1]}, 10th at minute {(tenth < 0 ? -1 : tenth / (float)Minute):F1}, " +
                      $"ACUs alive {acus}, waves {waves}, dry {isDry}: {(ok ? "pass" : "fail")}");
        }
        Check("combat by minute 8 (games)", passed, Seeds.Length, MinGames, games);
        Check("dry plains at minute 8 (games)", dry, Seeds.Length, MinDry, []);
    }

    /// <summary>Archipelago: the armies (of 16) with an active navy, a naval factory ordered and ships queued by minute 6
    /// (AiNavyTests.ArchipelagoAiBuildsNavalFactoryAndShips over seeds), then the games where land units were dropped
    /// by minute 9 with both armies in island mode and transports ordered
    /// (AiTransportTests.IslandAiDropsLandUnitsOnEnemyIsland over seeds).</summary>
    [SoakFact]
    public void IslandAiNavyAndDropsOverSeeds()
    {
        // Measured 2026-11-30 (main 080fa2c): navy 9 of 16 armies by minute 6 (seeds 1, 2, 6, 7 both, 8 one; 3, 4, 5 none
        // yet, they drop instead: 5-9 drops), drops 8 of 8 games -> at least 6 armies, at least 6 games.
        const int MinNavyArmies = 6, MinDropGames = 6;
        var games = new List<string>();
        int navy = 0, drops = 0;
        foreach (int seed in Seeds)
        {
            var tw = Game(seed, MapPreset.Archipelago);
            var w = tw.W;
            tw.RunTo(6 * Minute);
            var st = AiSystem.StateOf(w)!;
            int navyOk = 0;
            for (int a = 0; a < 2; a++)
            {
                var b = st.Brain(a);
                if (b.Navy.Active && b.Navy.Priority && b.Navy.FactoriesOrdered > 0 && b.Stats.Naval > 0) navyOk++;
            }
            tw.RunTo(9 * Minute);
            int dropped = 0, landed = 0;
            bool island = true;
            for (int a = 0; a < 2; a++)
            {
                var b = st.Brain(a);
                if (!b.Transport.Island || b.Transport.TransportsOrdered == 0) island = false;
                dropped += b.Stats.Drops;
                landed += b.Transport.UnitsLanded;
            }
            bool dropOk = island && dropped > 0 && landed > 0;
            navy += navyOk;
            if (dropOk) drops++;
            games.Add($"seed {seed}: navy {navyOk}/2 at minute 6; island {island}, drops {dropped}, landed {landed} at minute 9: " +
                      $"{(dropOk ? "pass" : "fail")}");
        }
        Check("navy on islands by minute 6 (armies)", navy, 2 * Seeds.Length, MinNavyArmies, games);
        Check("drops on islands by minute 9 (games)", drops, Seeds.Length, MinDropGames, []);
    }
}
