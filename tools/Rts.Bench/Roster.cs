using System.Diagnostics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Testing;

/// <summary>(A14) <c>roster [faction] [--only ID]</c>: the drill of every buildable unit, and without
/// filters the battle (architecture/testing.md "Roster check"). Exit 1 on a failed battle, a failure that <c>tools/coverage/roster-exceptions.txt</c> does not name, or on an
/// exception that no longer fails.</summary>
public static class RosterBench
{
    public static int Run(string[] args)
    {
        string? faction = null, only = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--only" && i + 1 < args.Length) only = args[++i];
            else if (faction == null && !args[i].StartsWith('-')) faction = args[i];
            else { Console.WriteLine("usage: roster [faction] [--only ID]"); return 2; }
        }
        var watch = Stopwatch.StartNew();
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var list = RosterCheck.List(db).Where(b => (faction == null || db[b].Faction == faction) && (only == null || db[b].Id == only)).ToList();
        if (list.Count == 0) { Console.WriteLine("roster: no buildable unit matches"); return 2; }

        var exceptions = new Dictionary<string, (string Step, string Reason)>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(Path.Combine(Coverage.ListDir, "roster-exceptions.txt")))
        {
            int hash = line.IndexOf('#');
            var f = (hash < 0 ? line : line[..hash]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length == 2) exceptions[f[0]] = (f[1], hash < 0 ? "" : line[(hash + 1)..].Trim());
        }

        int failed = 0, excepted = 0, stale = 0;
        foreach (var r in RosterCheck.RunAll(db, list))
        {
            bool known = exceptions.TryGetValue(r.Id, out var e);
            if (r.Step == null)
            {
                if (!known) continue;
                stale++;
                Console.WriteLine($"STALE {r.Id} {e.Step}: passes now, remove the exception");
            }
            else if (known && e.Step == r.Step)
            {
                excepted++;
                Console.WriteLine($"known {r.Id} {r.Step}: {r.Detail}");
            }
            else
            {
                failed++;
                Console.WriteLine($"FAIL  {r.Id} {r.Step}: {r.Detail}");
            }
        }
        bool ok = failed == 0 && stale == 0;
        Console.WriteLine($"roster: {(ok ? "OK" : "FAILED")} {list.Count} units, {list.Count - failed - excepted} passed, {failed} failed, " +
                          $"{excepted} exceptions, {watch.ElapsedMilliseconds} ms");
        if (faction == null && only == null)
        {
            watch.Restart();
            var battle = RosterCheck.Battle(db);
            Console.WriteLine($"roster battle: {(battle.Failure == null ? "OK" : "FAILED " + battle.Failure)} {battle.Units} units, {battle.Died} died, " +
                              $"hash {battle.Hash:X16}, {watch.ElapsedMilliseconds} ms");
            ok &= battle.Failure == null;
        }
        return ok ? 0 : 1;
    }
}
