using Rts.Sim.Data;
using Rts.Sim.Persistence;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>
/// Files of an older container version load through <see cref="SaveMigrations"/>. The old files are written from a
/// current game (current payload, old version number + old header shape), so the test never goes stale when sim
/// layouts change. Add a case here for every new version step.
/// </summary>
public class SaveMigrationTests
{
    private static (Simulation sim, GameInfo info) Game()
    {
        var sim = TestUtil.NewSkirmish(seed: 5);
        TestUtil.Run(sim, 30);
        var info = GameInfo.ForSkirmish(new SkirmishSettings { Seed = 5, MapSize = 256, Players = 2, AiPlayers = [false, false] }, sim, 0, false);
        return (sim, info);
    }

    /// <summary>A version 1 header: players from before factions (Faction "").</summary>
    private static string V1Header(GameInfo info)
    {
        var old = info.Clone();
        foreach (var p in old.Players) p.Faction = "";
        return old.ToJson();
    }

    /// <summary>A current payload as a version 2 (and 1) build wrote it: the terrain block empty for generated maps and
    /// map files (they regenerate / name the file), a serializer graph of the terrain for custom terrain.</summary>
    internal static byte[] V2Payload(byte[] payload, SaveFileKind kind, GameInfo info)
    {
        var r = new ByteReader(payload);
        if (kind == SaveFileKind.Save)
        {
            r.Block();
            if (r.U8() != 0) ReplayLog.Read(r);
        }
        else ReplayLog.Read(r);
        int at = r.Position;
        var block = r.Block();
        var o = new ByteWriter(payload.Length);
        o.Bytes(payload.AsSpan(0, at));
        o.Block(block.Length == 0 || info.Map != null || info.MapFile != null ? [] : SaveGame.TerrainBytes(SaveGame.EmbeddedTerrain(block)));
        o.Bytes(payload.AsSpan(r.Position));
        return o.ToArray();
    }

    /// <summary>The file as a version <paramref name="version"/> build wrote it (header and payload).</summary>
    internal static byte[] AsVersion(byte[] file, SaveFileKind kind, ushort version, string? header = null)
    {
        var (info, payload) = SaveContainer.Decode(file, kind);
        return SaveContainer.EncodeRaw(kind, version, header ?? info.ToJson(), V2Payload(payload, kind, info));
    }

    [Fact]
    public void EveryOlderVersionHasAStep()
    {
        Assert.Equal(SaveContainer.Version - SaveContainer.MinVersion, SaveMigrations.Steps.Length);
        for (int k = 0; k < SaveMigrations.Steps.Length; k++)
            Assert.Equal(SaveContainer.MinVersion + k, SaveMigrations.Steps[k].From);
    }

    [Fact]
    public void Version1SaveLoadsAndContinuesIdentically()
    {
        var (sim, info) = Game();
        var file = SaveGame.Encode(SaveGame.Capture(sim, info, null, "old"));
        var v1 = AsVersion(file, SaveFileKind.Save, 1, V1Header(info));

        var loaded = SaveGame.Decode(v1, TestUtil.Db);
        Assert.Equal(1, loaded.Info.FileVersion);
        Assert.All(loaded.Info.Players, p => Assert.Equal(FactionDb.DefaultFaction, p.Faction));
        Assert.Equal(sim.StateHash(), loaded.Sim.StateHash());
        TestUtil.Run(sim, 40);
        TestUtil.Run(loaded.Sim, 40);
        Assert.Equal(sim.StateHash(), loaded.Sim.StateHash());

        // File lists read (and migrate) only the header.
        string path = Path.Combine(Path.GetTempPath(), $"rts_migration_{Environment.ProcessId}.rtssave");
        try
        {
            File.WriteAllBytes(path, v1);
            var head = SaveContainer.ReadInfo(path, out var kind);
            Assert.Equal(SaveFileKind.Save, kind);
            Assert.Equal(1, head.FileVersion);
            Assert.All(head.Players, p => Assert.Equal(FactionDb.DefaultFaction, p.Faction));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Version1ReplayOpensAndPlays()
    {
        var sim = TestUtil.NewSkirmish(seed: 5);
        var info = GameInfo.ForSkirmish(new SkirmishSettings { Seed = 5, MapSize = 256, Players = 2, AiPlayers = [false, false] }, sim, 0, false);
        var rec = new ReplayRecorder();
        var runner = new SimRunner(sim) { Hooks = rec };
        for (int t = 0; t < 60; t++) runner.RunOneTick();
        var file = SaveGame.EncodeReplay(info, rec.Snapshot());
        var v1 = AsVersion(file, SaveFileKind.Replay, 1, V1Header(info));

        var player = SaveGame.OpenReplay(v1, TestUtil.Db);
        Assert.Equal(1, player.Info.FileVersion);
        Assert.True(player.RunToEnd(), $"desync at tick {player.DesyncTick}");
    }

    [Fact]
    [Trait("Category", "slow")] // (A7) >= 1 s: not in check.py fast
    public void Version2SavesLoadAndContinueIdentically()
    {
        // Generated map: the v2 file has no terrain and regenerates it; custom terrain: the graph block is converted.
        foreach (bool generated in new[] { true, false })
        {
            var (sim, info) = Game();
            if (!generated) info.Map = null;
            var v2 = AsVersion(SaveGame.Encode(SaveGame.Capture(sim, info, null, "v2")), SaveFileKind.Save, 2);
            var loaded = SaveGame.Decode(v2, TestUtil.Db);
            Assert.Equal(2, loaded.Info.FileVersion);
            Assert.Equal(sim.StateHash(), loaded.Sim.StateHash());
            Assert.Equal(SaveGame.TerrainBytes(sim.World.Terrain), SaveGame.TerrainBytes(loaded.Sim.World.Terrain));
            TestUtil.Run(sim, 40);
            TestUtil.Run(loaded.Sim, 40);
            Assert.Equal(sim.StateHash(), loaded.Sim.StateHash());
        }
    }

    [Fact]
    public void SavesOfGeneratedMapsSurviveAGeneratorChange()
    {
        // (E13) A changed generator = the stored settings give another terrain (here: another seed). The save embeds
        // its terrain, so it still loads bit-identical; a version 2 file (no terrain) is refused with a clear message.
        var (sim, info) = Game();
        var file = SaveGame.Encode(SaveGame.Capture(sim, info, null, "gen"));
        var (head, payload) = SaveContainer.Decode(file, SaveFileKind.Save);
        head.Map!.Seed += 1;
        Assert.NotEqual(info.TerrainHash, GameInfo.TerrainHashOf(Rts.Sim.Map.MapGenerator.Generate(head.Map)));
        var changed = SaveContainer.EncodeRaw(SaveFileKind.Save, SaveContainer.Version, head.ToJson(), payload);

        var loaded = SaveGame.Decode(changed, TestUtil.Db);
        Assert.Equal(SaveGame.TerrainBytes(sim.World.Terrain), SaveGame.TerrainBytes(loaded.Sim.World.Terrain));
        Assert.Equal(sim.StateHash(), loaded.Sim.StateHash());
        TestUtil.Run(sim, 40);
        TestUtil.Run(loaded.Sim, 40);
        Assert.Equal(sim.StateHash(), loaded.Sim.StateHash());

        var v2 = SaveContainer.EncodeRaw(SaveFileKind.Save, 2, head.ToJson(), V2Payload(payload, SaveFileKind.Save, head));
        Assert.Throws<IncompatibleSaveException>(() => SaveGame.Decode(v2, TestUtil.Db));
    }

    [Fact]
    public void CurrentFilesAreNotMigratedAndUnknownVersionsAreRejected()
    {
        var (sim, info) = Game();
        var file = SaveGame.Encode(SaveGame.Capture(sim, info, null, "now"));
        var loaded = SaveGame.Decode(file, TestUtil.Db);
        Assert.Equal(SaveContainer.Version, loaded.Info.FileVersion);
        Assert.Equal(info.Players.Select(p => p.Faction), loaded.Info.Players.Select(p => p.Faction));

        var (_, payload) = SaveContainer.Decode(file, SaveFileKind.Save);
        foreach (ushort v in new[] { (ushort)(SaveContainer.MinVersion - 1), (ushort)(SaveContainer.Version + 1) })
        {
            var bad = SaveContainer.EncodeRaw(SaveFileKind.Save, v, info.ToJson(), payload);
            Assert.Throws<IncompatibleSaveException>(() => SaveGame.Decode(bad, TestUtil.Db));
        }
    }
}
