using System.Diagnostics;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Systems;
using Rts.Sim.Testing;
using Rts.Sim.World;
using Rts.Sim.Core;

namespace Rts.Sim.Scenario;

/// <summary>Outcome of <see cref="ScenarioRunner.Run"/>.</summary>
public sealed class ScenarioResult
{
    public string Name = "";
    public int Ticks, Passed, Total;
    public long WallMs;
    public ulong Hash;
    /// <summary>One line per failed expectation (<c>path:line: text: why</c>), a replay desync or a crash.</summary>
    public readonly List<string> Failures = new();
    /// <summary>Lines that found no units / did nothing (not failures).</summary>
    public readonly List<string> Notes = new();
    public bool Ok => Failures.Count == 0;
    public Simulation Sim = null!;
    public GameInfo Info = null!;
    public ReplayLog Log = null!;
    /// <summary>The run's state (the next line, the selection, the open expectations): the client scene continues it
    /// live through <see cref="ScenarioHooks"/>.</summary>
    public ScenarioRunner.RunState State = null!;
}

/// <summary>Tick hooks that keep playing a scenario in a live session (the client <c>--scenario</c> scene): before each
/// step the due lines add their commands, after it the expectations are judged; the runner holds at
/// <see cref="HoldAt"/> (-1 = never). Runs on the sim thread, like every tick hook.</summary>
public sealed class ScenarioHooks(ScenarioRunner.RunState run, ITickHooks inner, int holdAt) : ITickHooks
{
    public int HoldAt = holdAt;

    public IReadOnlyList<Command> BeforeStep(Simulation sim, List<Command> incoming)
    {
        var cmds = new List<Command>(incoming);
        run.Due(cmds);
        return inner.BeforeStep(sim, cmds);
    }

    public void AfterStep(Simulation sim)
    {
        inner.AfterStep(sim);
        run.Check(final: false);
    }

    public bool Hold(Simulation sim) => (HoldAt >= 0 && sim.World.Tick >= HoldAt) || inner.Hold(sim);
}

/// <summary>
/// Plays a <see cref="ScenarioFile"/> headless (docs/architecture/scenario.md "Runner"): sets up the skirmish in
/// sandbox mode, sends each line's commands in the step from its tick, checks the expectations and records the run
/// like a game (replay). Deterministic: the same file gives the same run and hash. It only drives the sim through
/// commands and reads it.
/// </summary>
public static partial class ScenarioRunner
{
    /// <param name="stopAt">Stop after this tick (the client scene), -1 = the scenario's length; expectations still
    /// open then are not judged.</param>
    /// <param name="checkReplay">Re-simulate the recorded replay at the end (it must reach the same hash).</param>
    public static ScenarioResult Run(ScenarioFile f, BlueprintDb db, int stopAt = -1, bool checkReplay = true)
    {
        var watch = Stopwatch.StartNew();
        var settings = f.Settings;
        var sim = GameSetup.CreateSkirmish(db, settings);
        var w = sim.World;
        SandboxSystem.Enable(w).Victory = f.Victory;
        var info = GameInfo.ForSkirmish(settings, sim, localArmy: 0, sandbox: true);
        info.Name = "scenario " + f.Name;
        var res = new ScenarioResult { Name = f.Name, Sim = sim, Info = info, Total = f.Expectations.Count };
        var run = new RunState(f, db, w, res);
        res.State = run;
        var recorder = new ReplayRecorder();
        var cmds = new List<Command>();
        int end = stopAt >= 0 ? Math.Min(stopAt, f.Ticks) : f.Ticks;
        try
        {
            run.Check(final: false);
            while (w.Tick < end)
            {
                cmds.Clear();
                run.Due(cmds);
                var sent = recorder.BeforeStep(sim, cmds);
                sim.Step(sent);
                recorder.AfterStep(sim);
                w.Events.Effects.Clear(); // cosmetic, normally drained by the snapshot writer
                run.Check(final: false);
            }
            if (stopAt < 0 || stopAt >= f.Ticks) run.Check(final: true);
        }
        catch (Exception e)
        {
            res.Failures.Add($"{f.Path}: crash at tick {w.Tick}: {e.GetType().Name}: {e.Message}");
        }
        res.Ticks = w.Tick;
        res.Hash = sim.StateHash();
        res.Log = recorder.Snapshot();
        res.Passed = run.Passed;
        if (checkReplay && res.Failures.Count == 0)
        {
            var p = SaveGame.OpenReplay(SaveGame.EncodeReplay(info.Clone(), res.Log), db);
            p.CheckpointInterval = 0;
            while (!p.AtEnd && p.DesyncTick < 0) p.StepOne();
            if (p.DesyncTick >= 0 || p.Sim.StateHash() != res.Hash) res.Failures.Add($"{f.Path}: replay desync at tick {p.DesyncTick}");
        }
        res.WallMs = watch.ElapsedMilliseconds;
        return res;
    }

    /// <summary>The state of one run: the next line, the selection, the expectation verdicts, the invariant checker.</summary>
    public sealed partial class RunState(ScenarioFile f, BlueprintDb db, SimWorld w, ScenarioResult res)
    {
        private readonly List<ScenarioLine> _lines = f.Lines.OrderBy(l => l.Tick).ThenBy(l => l.Line).ToList();
        private int _next;
        private UnitHandle[] _selection = [];
        private readonly bool?[] _verdict = new bool?[f.Expectations.Count];
        private readonly bool[] _existed = new bool[f.Expectations.Count]; // (A7) a Dead selection matched a unit once
        private readonly SimInvariants _inv = new(0);
        public int Passed;

        /// <summary>Adds the commands of the lines due at the current tick.</summary>
        public void Due(List<Command> cmds)
        {
            while (_next < _lines.Count && _lines[_next].Tick <= w.Tick) Execute(_lines[_next++], cmds);
        }

        /// <summary>Judges the expectations due at the current tick (final = the end of the run).</summary>
        public void Check(bool final)
        {
            int t = w.Tick;
            InvariantReport? inv = null;
            for (int k = 0; k < f.Expectations.Count; k++)
            {
                if (_verdict[k] != null) continue;
                var e = f.Expectations[k];
                bool? v = null;
                if (e.Kind == ExpectKind.Dead && !_existed[k] && Pick(e.Sel!).Count > 0) _existed[k] = true; // every tick, any When
                switch (e.When)
                {
                    case ExpectWhen.End when e.Kind == ExpectKind.Invariants:
                        if (t % SimInvariants.DefaultInterval == 0 || final)
                        {
                            inv ??= _inv.Check(w);
                            if (!inv.Ok) { v = false; Fail(e, string.Join("; ", inv.Failures.Select(x => $"{x.Name} x{x.Count}: {x.Detail}"))); }
                            else if (final) v = true;
                        }
                        break;
                    case ExpectWhen.End: if (final) v = Holds(e, out _) ? true : Fail(e); break;
                    case ExpectWhen.At: if (t == e.Tick) v = Holds(e, out _) ? true : Fail(e); break;
                    case ExpectWhen.By: if (Holds(e, out _)) v = true; else if (t >= e.Tick || final) v = Fail(e); break;
                    case ExpectWhen.From: if (t >= e.Tick && !Holds(e, out _)) v = Fail(e); else if (final) v = true; break;
                }
                if (v == true) Passed++;
                _verdict[k] = v;
            }
        }

        private bool Fail(Expectation e, string? why = null)
        {
            Holds(e, out string seen);
            res.Failures.Add($"{f.Path}:{e.Line}: expect {e.Text}: {why ?? seen} at tick {w.Tick}");
            return false;
        }
    }
}
