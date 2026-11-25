using System.Numerics;
using System.Text.Json.Nodes;
using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;
using Rts.Sim.World;
using Xunit.Abstractions;

namespace Rts.Sim.Tests;

/// <summary>
/// (10a-1) Cross-OS determinism. The sim's math is pure IEEE float arithmetic (<see cref="DMath"/>), so a fixed-seed
/// game must give the same state hash on every OS and CPU. <see cref="GoldenGameHashIsTheSameOnEveryMachine"/> is the
/// CROSS-OS CHECK: it is green on Linux x64 where the values were written; whoever runs the tests on Windows/macOS/ARM
/// and sees it fail has found a cross-OS desync (not a stale literal), unless the sim's behaviour was changed on
/// purpose: then update the literals (the failure message prints the new values) and say why in the commit.
/// Also: files from before the deterministic math (<see cref="GameInfo.MathVersion"/> 0) are refused clearly.
/// </summary>
public class CrossOsDeterminismTests
{
    private readonly ITestOutputHelper _out;
    public CrossOsDeterminismTests(ITestOutputHelper output) => _out = output;

    // The golden values and the golden game live in Rts.Sim.Testing.CrossOsCheck (E12: the packaged build runs the
    // same check with --verify-golden).
    private const ulong GoldenTerrainHash = CrossOsCheck.GoldenTerrainHash;
    private const ulong GoldenStateHash = CrossOsCheck.GoldenStateHash;

    [Fact]
    public void GoldenGameHashIsTheSameOnEveryMachine()
    {
        // A fixed thread count, so a failure on a machine with another core count can only be the math
        // (thread-count independence has its own test, CoreTests.SimulationIsDeterministicAcrossThreadCounts).
        int oldThreads = Par.MaxThreads;
        Par.MaxThreads = CrossOsCheck.GoldenThreads;
        Simulation sim;
        List<UnitHandle>[] brawlers;
        try { (sim, brawlers) = CrossOsCheck.GoldenGame(TestUtil.Db); }
        finally { Par.MaxThreads = oldThreads; }
        int[] lost = brawlers.Select(b => b.Count(h => !sim.World.Units.IsActive(h))).ToArray();
        ulong terrain = GameInfo.TerrainHashOf(sim.World.Terrain), state = sim.StateHash();
        _out.WriteLine($"terrain 0x{terrain:X16}UL, state 0x{state:X16}UL at tick {sim.World.Tick}, brawl losses {lost[0]}/{brawlers[0].Count} and {lost[1]}/{brawlers[1].Count}");
        Assert.Equal(600, sim.World.Tick);
        Assert.All(lost, n => Assert.True(n > 0)); // the brawl fought (weapons and ballistics ran)
        Assert.True(terrain == GoldenTerrainHash,
            $"CROSS-OS CHECK: the generated terrain differs: 0x{terrain:X16}UL, expected 0x{GoldenTerrainHash:X16}UL (map generator math)");
        Assert.True(state == GoldenStateHash,
            $"CROSS-OS CHECK: the game state differs after 600 ticks: 0x{state:X16}UL, expected 0x{GoldenStateHash:X16}UL");
    }

    // ------------------------------------------------------------------ files from before the deterministic math

    private static (Simulation sim, GameInfo info) SmallGame(bool generatedMap)
    {
        var s = new SkirmishSettings { Seed = 5, MapSize = 256, Players = 2, AiPlayers = [false, false] };
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, s);
        var info = GameInfo.ForSkirmish(s, sim, 0, false);
        if (!generatedMap) info.Map = null; // "custom map": the terrain is embedded in the file
        return (sim, info);
    }

    /// <summary>The file with its header as an old build wrote it: no MathVersion field (and optionally another
    /// terrain hash, as the old MathF generator made a slightly different terrain).</summary>
    private static byte[] AsOldFile(byte[] file, SaveFileKind kind, ulong? terrainHash = null)
    {
        var (info, payload) = SaveContainer.Decode(file, kind);
        var json = JsonNode.Parse(info.ToJson())!.AsObject();
        Assert.True(json.Remove(nameof(GameInfo.MathVersion)));
        if (terrainHash is ulong h) json[nameof(GameInfo.TerrainHash)] = h;
        return SaveContainer.EncodeRaw(kind, 2, json.ToJsonString(), SaveMigrationTests.V2Payload(payload, kind, info)); // a v2 build
    }

    [Fact]
    public void FilesRecordTheMathVersionAndOldHeadersReadAsZero()
    {
        var (sim, info) = SmallGame(generatedMap: true);
        Assert.Equal(DMath.Version, info.MathVersion);
        Assert.True(DMath.Version >= 1);
        var file = SaveGame.Encode(SaveGame.Capture(sim, info, null, "now"));
        Assert.Equal(DMath.Version, SaveContainer.Decode(file, SaveFileKind.Save).info.MathVersion);
        Assert.Equal(0, SaveContainer.Decode(AsOldFile(file, SaveFileKind.Save), SaveFileKind.Save).info.MathVersion);
    }

    [Fact]
    public void ReplaysFromBeforeTheDeterministicMathAreRefusedWithAClearMessage()
    {
        var (sim, info) = SmallGame(generatedMap: true);
        var rec = new ReplayRecorder();
        var runner = new SimRunner(sim) { Hooks = rec };
        for (int t = 0; t < 40; t++) runner.RunOneTick();
        var file = SaveGame.EncodeReplay(info, rec.Snapshot());
        Assert.True(SaveGame.OpenReplay(file, TestUtil.Db).RunToEnd()); // a current replay plays

        var old = AsOldFile(file, SaveFileKind.Replay);
        Assert.False(SaveGame.ReplayMathMatches(SaveContainer.Decode(old, SaveFileKind.Replay).info));
        var e = Assert.Throws<IncompatibleSaveException>(() => SaveGame.OpenReplay(old, TestUtil.Db));
        Assert.Contains("older game version", e.Message);

        // A future math version is refused too.
        var (head, payload) = SaveContainer.Decode(file, SaveFileKind.Replay);
        head.MathVersion = DMath.Version + 1;
        var future = SaveContainer.EncodeRaw(SaveFileKind.Replay, SaveContainer.Version, head.ToJson(), payload);
        e = Assert.Throws<IncompatibleSaveException>(() => SaveGame.OpenReplay(future, TestUtil.Db));
        Assert.Contains($"math version {DMath.Version + 1}", e.Message);
    }

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void OldSavesOnGeneratedMapsAreRefusedClearlyAndOthersLoadWithoutTheirReplay()
    {
        // Generated map: the old generator's terrain hash no longer matches = a clear message, not a crash or a desync.
        var (sim, info) = SmallGame(generatedMap: true);
        var file = SaveGame.Encode(SaveGame.Capture(sim, info, null, "gen"));
        var oldGen = AsOldFile(file, SaveFileKind.Save, terrainHash: info.TerrainHash ^ 0x5A5A5A5A);
        var e = Assert.Throws<IncompatibleSaveException>(() => SaveGame.Decode(oldGen, TestUtil.Db));
        Assert.Contains("generated map by an older game version", e.Message);

        // Embedded terrain (same for map files): the old save loads and plays on; its replay log (recorded with the
        // old math) is dropped, so the recording restarts with this build's math.
        var (sim2, info2) = SmallGame(generatedMap: false);
        var rec = new ReplayRecorder();
        var runner = new SimRunner(sim2) { Hooks = rec };
        for (int t = 0; t < 30; t++) runner.RunOneTick();
        var withReplay = SaveGame.Encode(SaveGame.Capture(sim2, info2, rec, "custom"));
        Assert.NotNull(SaveGame.Decode(withReplay, TestUtil.Db).Replay);
        var loaded = SaveGame.Decode(AsOldFile(withReplay, SaveFileKind.Save), TestUtil.Db);
        Assert.Null(loaded.Replay);
        Assert.Equal(DMath.Version, loaded.Info.MathVersion);
        Assert.Equal(sim2.StateHash(), loaded.Sim.StateHash());
    }
}
