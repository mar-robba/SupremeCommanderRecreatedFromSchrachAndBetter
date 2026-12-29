using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;

namespace Rts.Sim.Testing;

/// <summary>(A3) A whole fuzz run (docs/architecture/testing.md "Fuzz run"): the bench <c>fuzz</c> mode and the tests use it.</summary>
public sealed partial class FuzzPlayer
{
    /// <summary>Ticks a loaded copy runs beside the original after a save → load check.</summary>
    public const int SaveFollowTicks = 300;

    /// <summary>Outcome of <see cref="Run"/>.</summary>
    public sealed class RunResult
    {
        /// <summary>Last tick reached (the crashing tick for a crash).</summary>
        public int Ticks;
        public ulong Hash;
        /// <summary>Null = clean; else the first crash, broken invariant check or hash mismatch.</summary>
        public string? Failure;
        /// <summary>The replay of the run so far (a crash replay ends at the crashing tick, so re-simulating it crashes there).</summary>
        public byte[] Replay = [];
        public int SaveChecks, ReplayHashes, InvariantChecks, Commands;
        public Simulation Sim = null!;
    }

    /// <summary>
    /// A skirmish of <paramref name="players"/> armies with no AI, one fuzz player per army sending 2 commands a tick,
    /// recorded like a game. Every <see cref="SimInvariants.DefaultInterval"/> ticks the invariants; at two random ticks
    /// save → load → the same hash, and still the same <see cref="SaveFollowTicks"/> ticks later (the copy gets the same
    /// commands); at the end the replay re-simulates the run and must meet every recorded hash and the final one. Stops at
    /// the first failure. Deterministic: the same arguments give the same run.
    /// </summary>
    public static RunResult Run(BlueprintDb db, int seed, int ticks, int players = 2, int map = 256, FuzzMode mode = FuzzMode.Mixed,
                                Action<InvariantReport>? onCheck = null)
    {
        var settings = new SkirmishSettings { MapSize = map, Seed = seed, Players = players, AiPlayers = new bool[players] };
        var sim = GameSetup.CreateSkirmish(db, settings);
        var w = sim.World;
        var info = GameInfo.ForSkirmish(settings, sim, localArmy: 0, sandbox: false);
        info.Name = $"fuzz {seed} {mode}";
        var recorder = new ReplayRecorder();
        var fuzz = new FuzzPlayer[players];
        for (int a = 0; a < players; a++) fuzz[a] = new FuzzPlayer(a, (ulong)seed * 7919UL + (ulong)a, mode);
        var inv = new SimInvariants(0);
        var res = new RunResult { Sim = sim };
        var rng = new DetRandom(DetRandom.Mix((ulong)seed ^ 0xF0221A3UL));
        int hi = Math.Max(2, ticks - SaveFollowTicks);
        var saveTicks = new[] { rng.Range(1, hi), rng.Range(1, hi) };
        Simulation? copy = null;
        int copyUntil = -1;
        var cmds = new List<Command>();
        string? failure = null;
        bool crashed = false;
        for (int t = 0; t < ticks && failure == null; t++)
        {
            cmds.Clear();
            foreach (var f in fuzz) f.Generate(w, 2, cmds);
            res.Commands += cmds.Count;
            var run = recorder.BeforeStep(sim, cmds);
            try { sim.Step(run); }
            catch (Exception e)
            {
                failure = $"crash {e.GetType().Name}: {e.Message}\n{e.StackTrace}\n  commands of the tick:\n  {string.Join("\n  ", run)}";
                crashed = true;
                var log = recorder.Snapshot();
                log.LastTick = w.Tick + 1;
                res.Replay = SaveGame.EncodeReplay(info.Clone(), log);
                res.Ticks = w.Tick + 1;
                break;
            }
            recorder.AfterStep(sim);
            w.Events.Effects.Clear(); // cosmetic, normally drained by the snapshot writer
            if (copy != null)
            {
                copy.Step(run);
                copy.World.Events.Effects.Clear();
                if (copy.World.Tick == copyUntil)
                {
                    if (copy.StateHash() != sim.StateHash()) failure = $"save/load: the loaded copy differs {SaveFollowTicks} ticks after the save";
                    copy = null;
                }
            }
            if (failure == null && copy == null && Array.IndexOf(saveTicks, w.Tick) >= 0)
            {
                var loaded = SaveGame.Decode(SaveGame.Encode(SaveGame.Capture(sim, info, recorder, "fuzz")), db);
                res.SaveChecks++;
                if (loaded.Sim.StateHash() != sim.StateHash()) failure = "save/load: the loaded state has another hash";
                else { copy = loaded.Sim; copyUntil = w.Tick + SaveFollowTicks; }
            }
            if (failure == null && w.Tick % SimInvariants.DefaultInterval == 0)
            {
                var rep = inv.Check(w);
                res.InvariantChecks++;
                onCheck?.Invoke(rep);
                if (!rep.Ok) failure = "invariant " + string.Join("; ", rep.Failures.Select(x => $"{x.Name} x{x.Count}: {x.Detail}"));
            }
        }
        res.Hash = sim.StateHash();
        if (!crashed)
        {
            res.Ticks = w.Tick;
            res.Replay = SaveGame.EncodeReplay(info.Clone(), recorder.Snapshot());
            failure ??= CheckReplay(db, res.Replay, w.Tick, res.Hash, out res.ReplayHashes);
        }
        res.Failure = failure;
        return res;
    }

    /// <summary>Re-simulates a replay: every recorded hash and the final one must match. Null = in sync.</summary>
    internal static string? CheckReplay(BlueprintDb db, byte[] replay, int endTick, ulong endHash, out int hashes)
    {
        var p = SaveGame.OpenReplay(replay, db);
        p.CheckpointInterval = 0;
        while (!p.AtEnd && p.DesyncTick < 0) p.StepOne();
        hashes = p.HashesVerified;
        if (p.DesyncTick >= 0) return $"replay desync at tick {p.DesyncTick}";
        if (p.Tick != endTick || p.Sim.StateHash() != endHash) return $"replay ends at tick {p.Tick} with another hash";
        return null;
    }
}
