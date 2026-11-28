using System.Diagnostics;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Testing;
using Rts.Sim.World;

/// <summary>
/// Mechanic coverage in the bench (architecture/tools.md "Mechanic coverage", testing.md "Report and gate").
/// <c>ai ... --coverage [file.json]</c>: the coverage table after the match (<see cref="StripFlag"/>, <see cref="Print"/>).
/// <c>coverage [standard|quick] [--require [FILE]] [--json FILE] [--threads N]</c>: runs the fixed <see cref="Matrix"/> of
/// headless AI matches (or only its first one), sums their counters, prints the table and, with <c>--require</c>
/// (default file <c>tools/coverage/required.txt</c>), exits 1 when a required key stayed 0.
/// </summary>
public static class Coverage
{
    /// <summary>One headless AI match of the matrix: the same settings and stepping as <c>ai</c> (AiMatch), so a
    /// match here and the same <c>ai</c> line end with the same state hash. Factions "" = the default (every army UEF).</summary>
    public sealed record MatchSpec(string Name, float MaxMinutes, int MapSize, int Seed, string Difficulties, int Players,
                                   MapPreset Preset, string Factions, string Options);

    /// <summary>The standard coverage matrix (minutes of wall time, not hours; Roadmap 2 A4's soak reuses it). The first
    /// entry is the reference match of the docs (<c>ai 30 256 42 hard,normal</c>). Changing an entry changes what the
    /// gate lists of <c>tools/coverage/</c> describe: re-run <c>coverage</c> and re-sort the lists.</summary>
    public static readonly IReadOnlyList<MatchSpec> Matrix =
    [
        new("reference", 30, 256, 42, "hard,normal", 2, MapPreset.Plains, "", ""),
        new("cybran-uef", 25, 256, 7, "normal,hard", 2, MapPreset.Plains, "cybran,uef", ""),
        // Water maps: navy, torpedoes, a walking ship ashore, AI drops (ferry routes), air staging.
        new("archipelago", 45, 512, 9, "hard,hard", 2, MapPreset.Archipelago, "cybran,uef", ""),
        // High resources and a long game: the only entry where the AIs reach experimentals and a TML.
        new("archipelago-high", 60, 512, 9, "hard,hard", 2, MapPreset.Archipelago, "uef,cybran", "resources=high"),
        // (M3) 40 min: wrecks as cover and death weapons slow the FFA; the first army falls at 32:00 (VictorySupremacy).
        new("ffa-supremacy", 40, 512, 11, "hard,normal,hard,normal", 4, MapPreset.Highlands, "cybran,uef,uef,cybran", "victory=supremacy"),
        new("annihilation", 40, 512, 21, "hard,hard", 2, MapPreset.Lakes, "uef,cybran", "victory=annihilation"),
        new("big-map", 45, 1024, 5, "hard,hard", 2, MapPreset.Plains, "uef,cybran", ""),
    ];

    /// <summary>Removes <c>--coverage [file.json]</c> from the arguments of <c>ai</c> (anywhere; the file only when it
    /// ends in .json, so positional arguments are never taken).</summary>
    public static string[] StripFlag(string[] args, out bool on, out string? file)
    {
        on = false;
        file = null;
        var rest = new List<string>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] != "--coverage") { rest.Add(args[i]); continue; }
            on = true;
            if (i + 1 < args.Length && args[i + 1].EndsWith(".json", StringComparison.OrdinalIgnoreCase)) file = args[++i];
        }
        return rest.ToArray();
    }

    /// <summary>The coverage table of one finished world (and its JSON when a file is given).</summary>
    public static void Print(SimWorld w, BlueprintDb db, string? file)
    {
        var t = new CoverageTotals();
        t.Add(SimCoverage.Of(w), db);
        Console.Write(t.FormatTable());
        if (file != null) { File.WriteAllText(file, t.ToJson()); Console.WriteLine($"coverage JSON written to {file}"); }
    }

    /// <summary>The folder of the gate lists: <c>tools/coverage/</c> of the repository.</summary>
    public static string ListDir => Path.GetFullPath(Path.Combine(DataPaths.FindDataRoot(), "..", "tools", "coverage"));

    /// <summary><c>coverage</c> mode; returns the exit code (1 = a required key never fired).</summary>
    public static int Run(string[] args)
    {
        string matrix = "standard";
        string? require = null, json = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--require":
                    require = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : Path.Combine(ListDir, "required.txt");
                    break;
                case "--json": json = args[++i]; break;
                case "--threads": Par.MaxThreads = int.Parse(args[++i]); break;
                case "standard" or "quick": matrix = args[i]; break;
                default: throw new ArgumentException("coverage: unknown argument " + args[i] + " (standard|quick, --require [FILE], --json FILE, --threads N)");
            }
        }
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var specs = matrix == "quick" ? Matrix.Take(1).ToList() : Matrix.ToList();
        var totals = new CoverageTotals();
        var wall = Stopwatch.StartNew();
        foreach (var spec in specs) RunMatch(db, spec, totals);
        Console.WriteLine($"matrix {matrix}: {specs.Count} matches, wall {wall.Elapsed.TotalSeconds:F0} s, threads {Par.MaxThreads}");
        Console.Write(totals.FormatTable());
        if (json != null) { File.WriteAllText(json, totals.ToJson()); Console.WriteLine($"coverage JSON written to {json}"); }
        if (require == null) return 0;
        var required = CoverageTotals.ReadList(require);
        var missing = totals.MissingRequired(required.Keys);
        if (missing.Count == 0) { Console.WriteLine($"GATE OK: all {required.Count} required keys of {require} fired"); return 0; }
        Console.WriteLine($"GATE FAILED: {missing.Count} of {required.Count} required keys never fired: {string.Join(' ', missing)}");
        return 1;
    }

    /// <summary>Plays one matrix match to its end (or its time limit) and adds its counters to <paramref name="totals"/>.</summary>
    public static SimWorld RunMatch(BlueprintDb db, MatchSpec spec, CoverageTotals totals)
    {
        var diffs = spec.Difficulties.Split(',');
        var factions = spec.Factions.Length == 0 ? null : spec.Factions.Split(',');
        int n = spec.Players;
        var sim = GameSetup.CreateSkirmish(db, new SkirmishSettings
        {
            MapSize = spec.MapSize, Seed = spec.Seed, Players = n, AiPlayers = Enumerable.Repeat(true, n).ToArray(), MapPreset = spec.Preset,
            Factions = factions == null ? null : Enumerable.Range(0, n).Select(a => factions[Math.Min(a, factions.Length - 1)]).ToArray(),
            AiDifficulties = Enumerable.Range(0, n).Select(a => Enum.Parse<AiDifficulty>(diffs[Math.Min(a, diffs.Length - 1)], ignoreCase: true)).ToArray(),
            Options = spec.Options.Length == 0 ? new GameOptions() : GameOptions.Parse(spec.Options),
        });
        var w = sim.World;
        int maxTicks = (int)(spec.MaxMinutes * 60 * SimWorld.TicksPerSecond);
        var watch = Stopwatch.StartNew();
        for (int t = 0; t < maxTicks && w.WinningTeam < 0; t++)
        {
            sim.Step();
            w.Events.Effects.Clear(); // cosmetic, normally drained by the snapshot writer (as AiMatch does)
        }
        string end = w.WinningTeam >= 0
            ? "winner " + string.Join(", ", w.Armies.Where(a => a.Team == w.WinningTeam).Select(a => $"{a.Name} ({a.AiDifficulty} {a.Faction})"))
            : "no winner (limit)";
        Console.WriteLine($"  {spec.Name}: map {spec.MapSize} {MapPresets.Name(spec.Preset)} seed {spec.Seed} {spec.Difficulties} {(spec.Factions.Length == 0 ? "uef" : spec.Factions)}" +
                          $"{(spec.Options.Length == 0 ? "" : " " + spec.Options)}: {end} after {(int)w.GameTime / 60}:{(int)w.GameTime % 60:D2}, " +
                          $"wall {watch.Elapsed.TotalSeconds:F0} s, hash {sim.StateHash():X16}");
        totals.Add(SimCoverage.Of(w), db);
        return w;
    }
}
