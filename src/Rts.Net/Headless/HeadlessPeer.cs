using System.Diagnostics;
using System.Numerics;
using Rts.Net.Lockstep;
using Rts.Net.Session;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;

namespace Rts.Net.Headless;

/// <summary>
/// A multiplayer peer without a client (tests, <c>Rts.Bench -- mp</c>): builds the game's simulation, records a replay,
/// runs the lockstep on its own thread as fast as the turns allow and issues random commands for its army (the shared
/// <see cref="FuzzPlayer"/>, A3). <see cref="Hashes"/> = its StateHash every 10 ticks.
/// </summary>
public sealed class HeadlessPeer : IDisposable
{
    public readonly NetSession Session;
    public readonly NetGame Game;
    public readonly Simulation Sim;
    public readonly SimRunner Runner;
    public readonly ReplayRecorder Recorder;
    /// <summary>The game's header (as a replay or save of this peer would carry it).</summary>
    public readonly GameInfo Info;
    public readonly LockstepHooks Hooks;
    /// <summary>(tick, StateHash) every <see cref="LockstepHooks.HashInterval"/> ticks (sim thread writes; read after <see cref="Wait"/>).</summary>
    public readonly List<(int tick, ulong hash)> Hashes = new();
    public long CommandsIssued;
    /// <summary>Wall-clock ms spent waiting for turns.</summary>
    public double HeldMs;
    /// <summary>(E12 soak) Waits for turns: how many separate waits, the longest one (ms), and how many lasted at least
    /// <see cref="StallMs"/> (a stall a player would see); the input delay range seen (ticks, host Delay messages).</summary>
    public int HoldEpisodes, Stalls, DelayMin = int.MaxValue, DelayMax;
    public double LongestHoldMs;
    public const double StallMs = 100;
    public Exception? Fault { get; private set; }
    private Thread? _thread;
    private volatile bool _stop;
    private readonly Random _rng;

    /// <summary>Builds the simulation of <paramref name="session"/>'s started game and reports it loaded.</summary>
    public HeadlessPeer(NetSession session, BlueprintDb db, int seed)
    {
        Session = session;
        Game = session.Game ?? throw new InvalidOperationException("no game started");
        GameInfo info;
        if (Game.Rejoin != null) // (12a-1) joined the running game: the host's captured state
        {
            if (!Game.WaitRejoinState(120_000)) throw new InvalidOperationException("the game state did not arrive");
            var g = Game.LoadRejoin(db, session.MapDir);
            Sim = g.Sim;
            info = g.Info;
            Recorder = new ReplayRecorder(g.Replay);
        }
        else if (Game.Start.Lobby.IsLoad) // (10a-3) a loaded multiplayer save: this peer's copy (found or downloaded)
        {
            var g = NetSession.LoadSavedGame(db, Game.Start, session.SavePath ?? throw new InvalidOperationException("the save is not here"), session.MapDir);
            Sim = g.Sim;
            info = g.Info;
            Recorder = new ReplayRecorder(g.Replay);
        }
        else
        {
            var map = NetGameSetup.LoadMap(Game.Start, session.MapDir); // (8b-3) data/maps or the session folder
            Sim = NetGameSetup.CreateSimulation(db, Game.Start, map);
            info = GameInfo.ForSkirmish(NetGameSetup.ToSkirmish(Game.Start, map), Sim, Math.Max(0, Game.LocalArmy), false);
            Recorder = new ReplayRecorder();
        }
        info.Multiplayer = null;
        Info = info;
        Game.CaptureSave = (sim, name) => SaveGame.Capture(sim, info, Recorder.Started ? Recorder : null, name); // (10a-3)
        ulong hash = Sim.StateHash();
        Runner = new SimRunner(Sim);
        Hooks = Game.CreateHooks(Recorder);
        Hooks.HashComputed = (t, h) => Hashes.Add((t, h));
        Runner.Hooks = Hooks;
        _rng = new Random(seed);
        Game.ReportLoaded(hash);
    }

    /// <summary>Runs until the sim reaches <paramref name="ticks"/> (on a new thread; <see cref="Wait"/> for it).</summary>
    public void Run(int ticks, double commandsPerTick, Action<HeadlessPeer, int>? perTick = null)
    {
        _thread = new Thread(() =>
        {
            var held = new Stopwatch();
            var episode = new Stopwatch();
            try
            {
                while (!_stop && Sim.World.Tick < ticks)
                {
                    if (Hooks.Hold(Sim) || Game.HoldForPause) // (10a-3) a pending save runs a paused game up to its tick
                    {
                        if (!episode.IsRunning) { HoldEpisodes++; episode.Restart(); }
                        held.Start();
                        Thread.Sleep(1);
                        held.Stop();
                        continue;
                    }
                    if (episode.IsRunning) EndHold(episode);
                    int delay = Hooks.Delay;
                    if (delay < DelayMin) DelayMin = delay;
                    if (delay > DelayMax) DelayMax = delay;
                    if (Game.LocalArmy >= 0 && _rng.NextDouble() < commandsPerTick) IssueRandom();
                    Runner.RunOneTick();
                    perTick?.Invoke(this, Sim.World.Tick);
                }
            }
            catch (Exception e) { Fault = e; }
            if (episode.IsRunning) EndHold(episode);
            HeldMs = held.Elapsed.TotalMilliseconds;
        }) { Name = "Peer " + Session.LocalName, IsBackground = true };
        _thread.Start();
    }

    private void EndHold(Stopwatch episode)
    {
        episode.Stop();
        double ms = episode.Elapsed.TotalMilliseconds;
        if (ms > LongestHoldMs) LongestHoldMs = ms;
        if (ms >= StallMs) Stalls++;
    }

    public bool Wait(int timeoutMs) => _thread == null || _thread.Join(timeoutMs);

    /// <summary>(A3) What <see cref="IssueRandom"/> sends: <see cref="FuzzMode.Plausible"/> by default; Mixed / Invalid
    /// also send broken commands (commands of other armies are dropped by the lockstep).</summary>
    public FuzzMode FuzzMode = FuzzMode.Plausible;
    private FuzzPlayer? _fuzz;

    /// <summary>One random command of the shared <see cref="FuzzPlayer"/> (sim thread = this peer's thread).</summary>
    private void IssueRandom()
    {
        _fuzz ??= new FuzzPlayer(Game.LocalArmy, (ulong)_rng.Next(), FuzzMode) { ForeignArmy = true };
        if (_fuzz.Next(Sim.World) is not { } c) return;
        Runner.Enqueue(c);
        CommandsIssued++;
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(5000);
    }

    /// <summary>The replay recorded by this peer so far (call after <see cref="Wait"/>).</summary>
    public ReplayLog Replay() => Recorder.Snapshot();
}
