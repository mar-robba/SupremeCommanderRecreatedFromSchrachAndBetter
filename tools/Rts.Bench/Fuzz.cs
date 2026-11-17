using Rts.Sim.Testing;

/// <summary>
/// (A3) Fuzz tools of the bench (docs/architecture/tools.md):
///   <c>ai ... --invariants</c>: <see cref="SimInvariants"/> every <see cref="SimInvariants.DefaultInterval"/> ticks of an AI match.
/// </summary>
public static class Fuzz
{
    /// <summary>Removes <c>--invariants</c> from the arguments.</summary>
    public static string[] StripInvariants(string[] args, out SimInvariants? inv)
    {
        inv = args.Contains("--invariants") ? new SimInvariants(0) : null;
        return inv == null ? args : args.Where(a => a != "--invariants").ToArray();
    }

    /// <summary><c>fuzz &lt;seed&gt; &lt;ticks&gt; [players] [map] [threads]</c>: one Mixed <see cref="FuzzPlayer"/> per army, no AI,
    /// invariants every 50 ticks. FIRST CUT (agent 1): no replay file, no save/load hash checks yet.</summary>
    public static int Run(string[] args)
    {
        int seed = args.Length > 0 ? int.Parse(args[0]) : 1;
        int ticks = args.Length > 1 ? int.Parse(args[1]) : 3000;
        int players = args.Length > 2 ? int.Parse(args[2]) : 2;
        int map = args.Length > 3 ? int.Parse(args[3]) : 256;
        if (args.Length > 4 && int.Parse(args[4]) > 0) Rts.Sim.Core.Par.MaxThreads = int.Parse(args[4]);
        var db = Rts.Sim.Data.BlueprintDb.LoadDirectory(Rts.Sim.Data.DataPaths.UnitBlueprintDir);
        var sim = Rts.Sim.GameSetup.CreateSkirmish(db, new Rts.Sim.SkirmishSettings
        {
            MapSize = map, Seed = seed, Players = players, AiPlayers = new bool[players],
        });
        var w = sim.World;
        var fuzz = Enumerable.Range(0, players).Select(a => new FuzzPlayer(a, (ulong)seed * 7919UL + (ulong)a, FuzzMode.Mixed)).ToArray();
        var inv = new SimInvariants(0);
        var cmds = new List<Rts.Sim.Orders.Command>();
        for (int t = 0; t < ticks; t++)
        {
            cmds.Clear();
            foreach (var f in fuzz) f.Generate(w, 2, cmds);
            try { sim.Step(cmds); }
            catch (Exception e)
            {
                Console.WriteLine($"CRASH at tick {w.Tick}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                foreach (var c in cmds) Console.WriteLine($"  cmd {c}");
                return 1;
            }
            w.Events.Effects.Clear();
            if (w.Tick % SimInvariants.DefaultInterval == 0) Report(inv.Check(w));
        }
        PrintSummary();
        Console.WriteLine($"fuzz seed {seed}: {w.Tick} ticks, units {w.Units.AliveCount}, hash {sim.StateHash():X16}");
        return FailedChecks > 0 ? 1 : 0;
    }

    public static int Checks, FailedChecks;
    public static readonly HashSet<string> FailedNames = new();
    public static readonly HashSet<string> ExpectedNames = new();

    /// <summary>Prints a failing report (the first time each invariant fails) and counts it.</summary>
    public static void Report(InvariantReport r)
    {
        Checks++;
        foreach (var e in r.Expected) ExpectedNames.Add(e.Name);
        if (r.Ok) return;
        FailedChecks++;
        foreach (var f in r.Failures)
            if (FailedNames.Add(f.Name)) Console.WriteLine($"  INVARIANT {f.Name} broken at tick {r.Tick} (x{f.Count}): {f.Detail}");
    }

    public static void PrintSummary() =>
        Console.WriteLine($"invariants: {Checks} checks, {FailedChecks} failed{(FailedNames.Count > 0 ? $" ({string.Join(", ", FailedNames)})" : "")}" +
                          $"{(ExpectedNames.Count > 0 ? $"; expected failures: {string.Join(", ", ExpectedNames)}" : "")}");
}
