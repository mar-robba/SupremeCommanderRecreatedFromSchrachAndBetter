using Rts.Sim;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Scenario;
using Rts.Sim.Testing;

/// <summary>
/// (A2) Scenario players in the bench (docs/architecture/tools.md "Scenario"):
///   <c>scenario &lt;file|name|all&gt; [threads] [--notes]</c>: runs each scenario headless with <see cref="ScenarioRunner"/>
///   (expectations, invariants, replay re-simulation) and prints one line per file: name, ticks, expectations passed /
///   total, wall ms, hash; then each failure (<c>path:line: ...</c>) and, with <c>--notes</c>, the lines that sent
///   nothing. <c>all</c> = every file of <c>data/scenarios</c>, plus which keys of
///   <c>tools/coverage/scenario-only.txt</c> the library fired. Exit 1 on a parse error, a failed expectation, or (all) a
///   scenario-only key that never fires.
/// </summary>
public static class ScenarioBench
{
    public static int Run(string[] args)
    {
        bool notes = args.Contains("--notes");
        args = args.Where(a => a != "--notes").ToArray();
        if (args.Length == 0) { Console.WriteLine("usage: scenario <file|name|all> [threads] [--notes]"); return 2; }
        if (args.Length > 1 && int.Parse(args[1]) > 0) Par.MaxThreads = int.Parse(args[1]);
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var files = args[0] == "all" ? ScenarioFile.LibraryFiles() : [ScenarioFile.Resolve(args[0])];
        var totals = new CoverageTotals();
        int failed = 0;
        long wall = 0;
        bool unfired = false;
        foreach (var path in files)
        {
            ScenarioFile f;
            try { f = ScenarioFile.Load(path, db); }
            catch (ScenarioParseException e) { Console.WriteLine($"PARSE ERROR {e.Message}"); failed++; continue; }
            var r = ScenarioRunner.Run(f, db);
            wall += r.WallMs;
            totals.Add(SimCoverage.Of(r.Sim.World), db);
            Console.WriteLine($"{(r.Ok ? "ok  " : "FAIL")} {r.Name,-28} ticks {r.Ticks,5}  expect {r.Passed,2}/{r.Total,-2}  {r.WallMs,6} ms  hash {r.Hash:X16}");
            foreach (var x in r.Failures) Console.WriteLine("     " + x);
            if (notes) foreach (var x in r.Notes) Console.WriteLine("     note " + x);
            if (notes)
            {
                var sp = GameSetup.TerrainFor(f.Settings).StartPositions;
                Console.WriteLine("     starts " + string.Join(' ', Enumerable.Range(0, f.Settings.Players)
                    .Select(a => $"army{a + 1}={sp[a % sp.Length].X:0},{sp[a % sp.Length].Y:0}")));
                // Densest 16x16 prop cells left at the end (trees / rocks to reclaim): where a reclaim line can go.
                var props = r.Sim.World.Props;
                var cells = new Dictionary<(int, int), int>();
                for (int p = 0; p < props.Capacity; p++)
                    if (props.Alive[p]) { var k = ((int)(props.Pos[p].X / 16), (int)(props.Pos[p].Y / 16)); cells[k] = cells.GetValueOrDefault(k) + 1; }
                Console.WriteLine($"     props {props.Count}, densest cells: " + string.Join(' ', cells.OrderByDescending(c => c.Value)
                    .ThenBy(c => c.Key).Take(5).Select(c => $"{c.Key.Item1 * 16 + 8},{c.Key.Item2 * 16 + 8}={c.Value}")));
            }
            if (!r.Ok) failed++;
        }
        if (files.Length > 1)
        {
            var only = ReadKeys(Path.Combine(Coverage.ListDir, "scenario-only.txt"));
            var hit = only.Where(k => totals.Count(k) > 0).ToList();
            Console.WriteLine($"scenario-only coverage keys fired: {hit.Count}/{only.Count}");
            var miss = only.Except(hit).ToList();
            if (miss.Count > 0) Console.WriteLine("  never: " + string.Join(' ', miss));
            unfired = args[0] == "all" && miss.Count > 0; // (A14) the library must fire every scenario-only key
            Console.WriteLine($"{files.Length - failed}/{files.Length} scenarios green, {wall} ms");
        }
        return failed > 0 || unfired ? 1 : 0;
    }

    private static List<string> ReadKeys(string path) =>
        File.Exists(path)
            ? File.ReadAllLines(path).Select(l => (l.IndexOf('#') is int h and >= 0 ? l[..h] : l).Trim()).Where(l => l.Length > 0).ToList()
            : [];
}
