using System.Diagnostics;
using System.Numerics;
using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;

/// <summary>
/// (A3) Fuzz tools of the bench (docs/architecture/tools.md "Fuzz"):
///   <c>fuzz &lt;seed&gt; &lt;ticks&gt; [players] [map] [threads] [mode] [--coverage [file.json]]</c>: one
///       <see cref="FuzzPlayer"/> per army (mode mixed | plausible | invalid, default mixed), no AI; the invariants every
///       <see cref="SimInvariants.DefaultInterval"/> ticks; at two random ticks save → load → same hash, and still the same
///       300 ticks later; at the end the replay of the run reaches the same hashes. Exit 1 on a crash, a broken
///       invariant or a hash mismatch, with the tick, the reason and a replay file (in the temp folder, never the
///       machine's <c>replays/</c>) that reproduces it with <c>fuzz replay FILE</c>.
///   <c>fuzz replay &lt;file.rtsreplay&gt; [threads]</c>: re-simulates a replay with the invariants on (exit 1 = broken / desync / crash).
///   <c>ai ... --invariants</c>: the same checker in an AI match.
/// </summary>
public static class Fuzz
{
    /// <summary>Removes <c>--invariants</c> from the arguments.</summary>
    public static string[] StripInvariants(string[] args, out SimInvariants? inv)
    {
        inv = args.Contains("--invariants") ? new SimInvariants(0) : null;
        return inv == null ? args : args.Where(a => a != "--invariants").ToArray();
    }

    public static int Run(string[] args)
    {
        if (args.Length > 0 && args[0] == "replay") return RunReplay(args[1..]);
        args = Coverage.StripFlag(args, out bool coverage, out string? coverageFile);
        int seed = args.Length > 0 ? int.Parse(args[0]) : 1;
        int ticks = args.Length > 1 ? int.Parse(args[1]) : 3000;
        int players = args.Length > 2 ? int.Parse(args[2]) : 2;
        int map = args.Length > 3 ? int.Parse(args[3]) : 256;
        if (args.Length > 4 && int.Parse(args[4]) > 0) Par.MaxThreads = int.Parse(args[4]);
        var mode = args.Length > 5 ? Enum.Parse<FuzzMode>(args[5], ignoreCase: true) : FuzzMode.Mixed;
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var wall = Stopwatch.StartNew();
        var r = FuzzPlayer.Run(db, seed, ticks, players, map, mode, rep => Report(rep));
        PrintSummary();
        Console.WriteLine($"fuzz seed {seed} ({mode}): {r.Ticks} ticks, units {r.Sim.World.Units.AliveCount}, {r.Commands} commands, {r.SaveChecks} save/load checks, " +
                          $"replay {r.ReplayHashes} hashes, hash {r.Hash:X16}, wall {wall.Elapsed.TotalSeconds:F0} s");
        if (coverage) Coverage.Print(r.Sim.World, db, coverageFile);
        if (r.Failure == null) { Console.WriteLine("OK: no crash, invariant or hash failure"); return 0; }
        string dir = Path.Combine(Path.GetTempPath(), "rts-fuzz");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"fuzz_s{seed}_{mode.ToString().ToLowerInvariant()}_t{r.Ticks}.rtsreplay");
        File.WriteAllBytes(path, r.Replay!);
        Console.WriteLine($"FAILED at tick {r.Ticks}: {r.Failure}");
        Console.WriteLine($"replay: {path}  (reproduce: dotnet run -c Release --project tools/Rts.Bench -- fuzz replay {path})");
        return 1;
    }

    /// <summary><c>--trace UNIT</c>: one line per tick for unit slot UNIT (position, layer cell legal, current order,
    /// flags) and every command of that tick that names the slot (to see how a unit reached a broken state).</summary>
    private static void Trace(ReplayPlayer p, int unit)
    {
        var w = p.Sim.World;
        var u = w.Units;
        foreach (var c in p.CommandsFor(p.Tick))
            foreach (var prop in c.GetType().GetProperties())
                if (prop.GetValue(c) is UnitHandle[] hs && hs.Any(h => h.Index == unit)) { Console.WriteLine($"  t{p.Tick} CMD {c}"); break; }
                else if (prop.GetValue(c) is UnitHandle h1 && h1.Index == unit) { Console.WriteLine($"  t{p.Tick} CMD {c}"); break; }
        if (unit >= u.Capacity || !u.IsActive(unit)) return;
        var bp = w.BpOf(unit);
        var pos = u.Pos[unit];
        int cx = (int)MathF.Floor(pos.X), cz = (int)MathF.Floor(pos.Y);
        bool legal = w.Terrain.CanTraverse(bp.Movement.Layer, cx, cz);
        string ord = u.Orders[unit].IsEmpty ? "-" : $"{u.Orders[unit].Current.Type}->{u.Orders[unit].Current.Pos}";
        Console.WriteLine($"  t{p.Tick} {bp.Id} gen {u.Gen[unit]} pos {pos} cell {(legal ? "ok" : "ILLEGAL")} order {ord} n{u.Orders[unit].Count} flags {u.Flags[unit]} speed {u.Move[unit].Speed:F2}");
        if (_traceGen == u.Gen[unit]) return;
        _traceGen = u.Gen[unit];
        for (int k = 0; k < u.AliveCount; k++) // a new unit in the slot: who is near (its builder)
        {
            int j = u.AliveList[k];
            if (j == unit || Vector2.Distance(u.Pos[j], pos) > 12) continue;
            string o = u.Orders[j].IsEmpty ? "-" : $"{u.Orders[j].Current.Type}->{u.Orders[j].Current.Pos} bp {u.Orders[j].Current.BlueprintIndex}";
            Console.WriteLine($"    near: unit {j} {w.BpOf(j).Id} at {u.Pos[j]} order {o} building {u.Factory[j].Current}");
        }
    }
    private static int _traceGen = -1;

    /// <summary><c>fuzz replay FILE [threads]</c>: a replay re-simulated with the invariants on.</summary>
    private static int RunReplay(string[] args)
    {
        if (args.Length == 0) { Console.WriteLine("usage: Rts.Bench fuzz replay <file.rtsreplay> [threads] [--trace UNIT[@FROMTICK]]"); return 2; }
        int traceUnit = -1, traceFrom = 0;
        int ti = Array.IndexOf(args, "--trace");
        if (ti >= 0 && ti + 1 < args.Length)
        {
            var s = args[ti + 1].Split('@');
            traceUnit = int.Parse(s[0]);
            if (s.Length > 1) traceFrom = int.Parse(s[1]);
            args = args[..ti].Concat(args[(ti + 2)..]).ToArray();
        }
        if (args.Length > 1 && int.Parse(args[1]) > 0) Par.MaxThreads = int.Parse(args[1]);
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var p = SaveGame.OpenReplay(args[0], db);
        p.CheckpointInterval = 0;
        var inv = new SimInvariants(0);
        Console.WriteLine($"fuzz replay {Path.GetFileName(args[0])}: '{p.Info.Name}', ticks {p.StartTick}..{p.EndTick}");
        while (!p.AtEnd && p.DesyncTick < 0)
        {
            try { p.StepOne(); }
            catch (Exception e) { Console.WriteLine($"CRASH at tick {p.Tick + 1}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}"); return 1; }
            p.Sim.World.Events.Effects.Clear();
            if (traceUnit >= 0 && p.Tick >= traceFrom) Trace(p, traceUnit);
            if (p.Tick % SimInvariants.DefaultInterval == 0) Report(inv.Check(p.Sim.World));
        }
        PrintSummary();
        if (p.DesyncTick >= 0) { Console.WriteLine($"DESYNC at tick {p.DesyncTick}"); return 1; }
        return FailedChecks > 0 ? 1 : 0;
    }

    public static int Checks, FailedChecks;
    public static readonly HashSet<string> FailedNames = new();
    public static readonly HashSet<string> ExpectedNames = new();
    public static int MaxStuck;

    /// <summary>Prints a failing report (the first time each invariant fails) and counts it.</summary>
    public static void Report(InvariantReport r)
    {
        Checks++;
        foreach (var e in r.Expected) ExpectedNames.Add(e.Name);
        MaxStuck = Math.Max(MaxStuck, r.Stuck.Count);
        if (r.Ok) return;
        FailedChecks++;
        foreach (var f in r.Failures)
            if (FailedNames.Add(f.Name)) Console.WriteLine($"  INVARIANT {f.Name} broken at tick {r.Tick} (x{f.Count}): {f.Detail}");
    }

    public static void PrintSummary() =>
        Console.WriteLine($"invariants: {Checks} checks, {FailedChecks} failed{(FailedNames.Count > 0 ? $" ({string.Join(", ", FailedNames)})" : "")}" +
                          $"{(ExpectedNames.Count > 0 ? $"; expected failures: {string.Join(", ", ExpectedNames)}" : "")}" +
                          $"{(MaxStuck > 0 ? $"; stuck movers listed (most in one check): {MaxStuck}" : "")}");
}
