using System.Numerics;
using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.World;

namespace Rts.Sim.Testing;

/// <summary>
/// (E12) The cross-OS proof without a test runner: the golden game of <c>CrossOsDeterminismTests</c> and a replay
/// re-simulation, both callable from a packaged build (client flags <c>--verify-golden</c> / <c>--verify-replay FILE</c>,
/// docs/DEV_GUIDE.md "Multiplayer checks"). Same code as the test, so a packaged Windows build that prints "in sync"
/// computes what the Linux test computes. Exit codes: 0 = in sync, 1 = differs, 2 = cannot run (file, data).
/// </summary>
public static class CrossOsCheck
{
    // Written on Linux x64 (2026-11-12, DMath.Version 1). See CrossOsDeterminismTests' summary before changing them.
    public const ulong GoldenTerrainHash = 0xC870F62B6FC7C28DUL;
    // State: 2026-12-16 (owner session: hitboxes from the 3D models: shots hit 1-3 turned boxes, shells stop on
    // walls and on units in front, ground hits damage nobody; was 0x2A70F77301252F56 since M5); 2026-12-08 (M5 FAF veterancy (damage shares, level health and regen), overkill avoidance of artillery and
    // missiles, target presets, auto-Overcharge; was 0xA248DFABFC5CF0A4 since E5); 2026-12-08 (E5 crowd movement: anticipatory steering, same-way waiting, congestion detours, ships circling
    // a crowded goal arrive; was 0xE261002A4463246A since U4); 2026-12-03 (U4 fidelity pass B: every mobile unit and experimental at FAF 3810 numbers (land, air, naval,
    // experimentals: health, speed, turn rates, costs, weapons with salvos and beams); was 0x66D745C49DD96E86 since E8);
    // 2026-12-02 (E8 aircraft flight: bomber runs, fighter passes, gunship circles, air groups and layers move
    // every aircraft; was 0x1699CEDB9C2144A7 since U3);
    // 2026-11-29 (M4: weapon rules at FA values: full area damage inside the radius, DamageFriendly = false
    // splash, target priorities, ship arcs, DoT, missile fuel; was 0xD644503640BAC645 since M3 (2026-11-28: death
    // weapons from data, air crash impacts, wreck health and cover, rebuild credit), 0x30904554394B084B since 12b-2 (seven blueprints shift the blueprint
    // indices), 0x96B4BCB79ECBD74E since 12b-1 (six FA blueprints), 0xED3AD081E0A9502E before that,
    // 0xD273E007297C55F1 until 11a-1 pathing).
    public const ulong GoldenStateHash = 0x77FB99B7DE261291UL;
    /// <summary>The golden game runs on this many threads (a failure elsewhere can then only be the math).</summary>
    public const int GoldenThreads = 2;

    /// <summary>AI (Hard, UEF) vs AI (Normal, Cybran) on a generated 256 map (the generator uses DMath trig and
    /// noise), plus a mixed brawl in the middle (tanks, artillery arcs, bombers, interceptors) so weapons, ballistics
    /// and flight math all run; 600 ticks = one minute of game time. Fixed blueprint ids on purpose (not faction
    /// roles): the golden scenario must not move when a faction's role table changes.</summary>
    public static (Simulation sim, List<UnitHandle>[] brawlers) GoldenGame(BlueprintDb db)
    {
        var sim = GameSetup.CreateSkirmish(db, new SkirmishSettings
        {
            Seed = 20261112, MapSize = 256, Players = 2, MapPreset = MapPreset.Plains,
            AiPlayers = [true, true], AiDifficulties = [AiDifficulty.Hard, AiDifficulty.Normal], Factions = ["uef", "cybran"],
        });
        var w = sim.World;
        string[][] brawl =
        [
            ["uef_t1_tank", "uef_t1_artillery", "uef_t1_bomber", "uef_t1_interceptor", "uef_t1_mobile_aa"],
            ["cybran_t1_assault_bot", "cybran_t1_artillery", "cybran_t1_bomber", "cybran_t1_interceptor", "cybran_t1_mobile_aa"],
        ];
        var cmds = new List<Command>();
        var brawlers = new List<UnitHandle>[2];
        for (int a = 0; a < 2; a++)
        {
            var units = brawlers[a] = new List<UnitHandle>();
            float side = a == 0 ? -1 : 1;
            for (int kind = 0; kind < brawl[a].Length; kind++)
                for (int k = 0; k < 6; k++)
                    units.Add(w.SpawnUnit(db.IndexOf(brawl[a][kind]), a, new Vector2(128 + side * (14 + kind * 3), 116 + k * 4),
                        a == 0 ? 0 : MathF.PI, complete: true));
            cmds.Add(new IssueOrderCommand(a, units.ToArray(), Order.AttackMoveTo(new Vector2(128 - side * 30, 128)), false));
        }
        sim.Step(cmds.ToArray());
        w.Events.Effects.Clear();
        for (int t = 1; t < 600; t++)
        {
            sim.Step();
            w.Events.Effects.Clear();
        }
        return (sim, brawlers);
    }

    /// <summary>Runs <see cref="GoldenGame"/> on <see cref="GoldenThreads"/> threads and prints the terrain and state
    /// hashes against the golden values. 0 = both match ("in sync" with the Linux x64 build that wrote them).</summary>
    public static int RunGolden(BlueprintDb db, TextWriter o)
    {
        int oldThreads = Par.MaxThreads;
        Par.MaxThreads = GoldenThreads;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Simulation sim;
        try { (sim, _) = GoldenGame(db); }
        finally { Par.MaxThreads = oldThreads; }
        ulong terrain = GameInfo.TerrainHashOf(sim.World.Terrain), state = sim.StateHash();
        bool ok = terrain == GoldenTerrainHash && state == GoldenStateHash && sim.World.Tick == 600;
        o.WriteLine($"golden game: {Platform()}, DMath.Version {DMath.Version}, {sim.World.Tick} ticks in {sw.ElapsedMilliseconds} ms");
        o.WriteLine($"  terrain {terrain:X16} (expected {GoldenTerrainHash:X16}) {(terrain == GoldenTerrainHash ? "ok" : "DIFFERS")}");
        o.WriteLine($"  state   {state:X16} (expected {GoldenStateHash:X16}) {(state == GoldenStateHash ? "ok" : "DIFFERS")}");
        o.WriteLine(ok ? "GOLDEN: in sync" : "GOLDEN: DIFFERS (a cross-OS desync, unless this build changed the sim on purpose)");
        return ok ? 0 : 1;
    }

    /// <summary>Re-simulates a replay (a path, or a name in <see cref="SaveStore.ReplaysDir"/>) and checks every
    /// recorded state hash. 0 = every hash matched to the end, 1 = desync (tick printed), 2 = cannot open.</summary>
    public static int VerifyReplay(string file, BlueprintDb db, TextWriter o)
    {
        if (!File.Exists(file))
        {
            string named = Path.Combine(SaveStore.ReplaysDir, file.EndsWith(SaveStore.ReplayExt) ? file : file + SaveStore.ReplayExt);
            if (File.Exists(named)) file = named;
        }
        ReplayPlayer player;
        try { player = SaveGame.OpenReplay(file, db); }
        catch (Exception e) when (e is SaveFormatException or IOException or UnauthorizedAccessException)
        {
            o.WriteLine($"REPLAY: cannot open {file}: {e.Message}");
            return 2;
        }
        o.WriteLine($"replay {Path.GetFileName(file)}: {Platform()}, ticks {player.StartTick}..{player.EndTick}, " +
                    $"{player.Log.CommandCount} commands, {player.Log.Hashes.Count} hashes, threads {Par.MaxThreads}");
        if (player.DifferentBuild)
            o.WriteLine($"WARNING: recorded by a different build ({player.Info.SimBuild}, this is {GameInfo.CurrentSimBuild}): a desync is expected if the sim code changed");
        player.CheckpointInterval = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!player.AtEnd && player.DesyncTick < 0) player.StepOne();
        o.WriteLine($"  re-simulated {player.Tick - player.StartTick} ticks in {sw.Elapsed.TotalSeconds:F1} s, " +
                    $"{player.HashesVerified}/{player.Log.Hashes.Count} hashes verified, final hash {player.Sim.StateHash():X16}");
        if (player.DesyncTick >= 0)
        {
            o.WriteLine($"REPLAY: DESYNC at tick {player.DesyncTick}");
            return 1;
        }
        if (player.HashesVerified == 0)
        {
            o.WriteLine("REPLAY: no recorded hash was reached: nothing proven");
            return 2;
        }
        o.WriteLine("REPLAY: in sync");
        return 0;
    }

    private static string Platform() =>
        $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()} " +
        $"{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}, .NET {Environment.Version}";
}
