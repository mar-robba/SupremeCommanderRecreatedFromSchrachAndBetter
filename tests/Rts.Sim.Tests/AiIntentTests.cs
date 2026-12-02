using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(A8) The AI intent log: no effect on the game, bounded, and records from every manager that decides.</summary>
public class AiIntentTests
{
    private static Simulation NewGame(int seed, bool[] ai)
    {
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, new SkirmishSettings { Seed = seed, MapSize = 256, Players = ai.Length, AiPlayers = ai });
        foreach (var a in sim.World.Armies) a.AiDifficulty = AiDifficulty.Normal;
        return sim;
    }

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++)
        {
            sim.Step();
            sim.World.Events.Effects.Clear(); // cosmetic, normally drained by the snapshot writer
        }
    }

    [Fact]
    public void RecordingOnAndOffGiveTheSameGame()
    {
        var on = NewGame(7, [true, true]);
        var off = NewGame(7, [true, true]);
        AiSystem.StateFor(off.World).IntentsOff = true;
        Run(on, 3000);
        Run(off, 3000);
        Assert.Equal(on.StateHash(), off.StateHash());
        Assert.True(AiSystem.StateOf(on.World)!.Brain(0).Intents!.Total > 0);
        Assert.Null(AiSystem.StateOf(off.World)!.Brain(0).Intents);
    }

    [Fact]
    public void TheRingIsBounded()
    {
        var log = new AiIntentLog();
        for (int i = 0; i < 200; i++) log.Add(AiBrain.Rec(AiManager.Economy, AiDecision.Build) with { Tick = i });
        Assert.Equal(AiIntentLog.Capacity, log.Count);
        Assert.Equal(200, log.Total);
        Assert.Equal(199, log.Latest(0).Tick);
        Assert.Equal(200 - AiIntentLog.Capacity, log.Latest(AiIntentLog.Capacity - 1).Tick);
        Assert.Equal(200, log.PerManager[(int)AiManager.Economy]);
    }

    [Fact]
    public void AShortMatchRecordsEconomyFactoryAndMilitaryDecisions()
    {
        var sim = NewGame(7, [true, true]);
        Run(sim, 3000);
        for (int a = 0; a < 2; a++)
        {
            var log = AiSystem.StateOf(sim.World)!.Brain(a).Intents!;
            Assert.True(log.Count <= AiIntentLog.Capacity);
            Assert.True(log.PerManager[(int)AiManager.Economy] > 0, "economy: builds and the phase");
            Assert.True(log.PerManager[(int)AiManager.Factory] > 0, "factory queues");
            Assert.True(log.PerManager[(int)AiManager.Military] > 0, "military: objective, army, attacks");
            Assert.True(log.LastQueued >= 0);
            Assert.NotEqual(AiIntentLog.Capacity, 0);
            for (int k = 0; k < log.Count; k++) Assert.False(string.IsNullOrEmpty(AiIntentText.Format(log.Latest(k), TestUtil.Db)));
        }
    }

    [Fact]
    public void ATacticalLaunchIsAStrategicRecord()
    {
        // The setup of AiTests.AiTacticalLauncherFiresAtAVisibleCostlyUnitWhenNoStructureIsInRange.
        var sim = NewGame(42, [false, true]);
        var w = sim.World;
        w.Intel.Enabled = false;
        Run(sim, 1);
        var db = TestUtil.Db;
        var brain = AiSystem.StateOf(w)!.Brain(1);
        var cdr = w.Units.Pos[w.Armies[0].Commander.Index];
        int tml = db.Factions.RoleBlueprint(w.Armies[1].Faction, FactionRoles.Tml);
        var site = cdr + DMath.Normalize(w.Units.Pos[w.Armies[1].Commander.Index] - cdr) * 120f;
        var h = w.SpawnUnit(tml, 1, OccupancyGrid.SnapStructure(db[tml], site), 0, complete: true);
        Rts.Sim.Strategic.SiloSystem.SetStock(w, h.Index, 1);
        for (int t = 0; t < 200 && brain.Stats.Tml == 0; t++) Run(sim, 1);
        var log = brain.Intents!;
        Assert.Equal(1, log.PerManager[(int)AiManager.Strategic]);
        bool found = false;
        for (int k = 0; k < log.Count; k++)
            if (log.Latest(k).Decision == AiDecision.Launch) { found = true; Assert.Equal(h.Index, log.Latest(k).Unit); }
        Assert.True(found);
    }

    [Fact]
    public void IntentViewsGoOnlyToViewersThatMaySeeThem()
    {
        // Two armies, a human (0) and an AI (1), fog on, cheats off: the playing army never gets the AI's intents.
        var sim = GameSetup.CreateSkirmish(TestUtil.Db, new SkirmishSettings
        {
            Seed = 7, MapSize = 256, Players = 2, AiPlayers = [false, true],
            Options = new GameOptions { Cheats = false, Fog = FogMode.Normal },
        });
        var w = sim.World;
        Run(sim, 900);
        Assert.False(w.CheatsEnabled);
        Assert.Null(AiIntentSnapshotWriter.Build(w, 0, AiIntentSnapshotWriter.AllArmies));
        Assert.Null(AiIntentSnapshotWriter.Build(w, 0, 1));
        var cache = new AiIntentViewCache();
        Assert.Null(cache.Get(w, 0, AiIntentSnapshotWriter.AllArmies));
        Assert.Null(cache.Get(w, 0, 1));

        // An observer / replay (no fog filter) sees them: the AI army only, its decisions as text.
        var views = AiIntentSnapshotWriter.Build(w, -1, AiIntentSnapshotWriter.AllArmies)!;
        var v = Assert.Single(views);
        Assert.Equal(1, v.Army);
        Assert.True(v.Total > 0 && v.RecentCount <= AiIntentView.RecentMax);
        for (int k = 0; k < v.RecentCount; k++) Assert.False(string.IsNullOrEmpty(v.Recent[k]));
        Assert.Null(AiIntentSnapshotWriter.Build(w, -1, 0)); // a human army has no intents
        Assert.Null(AiIntentSnapshotWriter.Build(w, -1, AiIntentSnapshotWriter.Off));

        // The cache serves the same views for a second, then rebuilds; a playing army is refused even after a hit.
        var first = cache.Get(w, -1, AiIntentSnapshotWriter.AllArmies);
        Assert.NotNull(first);
        Run(sim, 1);
        Assert.Same(first, cache.Get(w, -1, AiIntentSnapshotWriter.AllArmies));
        Assert.Null(cache.Get(w, 0, AiIntentSnapshotWriter.AllArmies));
        Run(sim, AiIntentSnapshotWriter.RefreshTicks);
        Assert.NotSame(first, cache.Get(w, -1, AiIntentSnapshotWriter.AllArmies));

        // Cheats on, or a sandbox game: the playing army may see them.
        w.CheatsEnabled = true;
        Assert.NotNull(AiIntentSnapshotWriter.Build(w, 0, 1));
        w.CheatsEnabled = false;
        Rts.Sim.Systems.SandboxSystem.Enable(w);
        Assert.NotNull(AiIntentSnapshotWriter.Build(w, 0, 1));
    }
}
