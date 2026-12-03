using System.Diagnostics;
using System.Globalization;
using Rts.Sim.Data;
using Rts.Sim.Testing;

/// <summary>
/// (E5) `Rts.Bench -- movebench &lt;scenario|all&gt; [--seed N]`: crowd movement scenarios (Rts.Sim.Testing.MoveBench)
/// against their free-flow twins. One fixed-width line per scenario: units, passed, time until 90 % passed (s), the
/// free twin's, throughput ratio (free t90 / t90), overlap-seconds (pair-seconds closer than 0.8 x radii), units
/// stuck > 3 s (no progress to their goal), repaths (stuck / blocked repath requests). Exit 1 when a target fails.
/// </summary>
public static class MoveBenchCmd
{
    /// <summary>Targets: (min throughput ratio, max overlap-seconds, max stuck). Step 2 numbers + the E5 goals.</summary>
    static readonly Dictionary<string, (float Ratio, float Overlap, int Stuck)> Targets = new();

    static string F(float v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);

    public static int Run(string[] args)
    {
        int seed = 1;
        string which = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "all";
        for (int a = 0; a < args.Length - 1; a++) if (args[a] == "--seed") seed = int.Parse(args[a + 1], CultureInfo.InvariantCulture);
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var names = which == "all" ? MoveBench.Names : which.Split(',');
        Console.WriteLine($"movebench seed {seed}");
        Console.WriteLine("scenario     units passed   t90 s  free s  ratio  overlap-s  stuck>3s  repaths  ms     verdict");
        int fails = 0;
        foreach (var name in names)
        {
            var sw = Stopwatch.StartNew();
            var r = MoveBench.Measure(name, MoveBench.Build(db, name, false, seed));
            var f = MoveBench.Measure(name, MoveBench.Build(db, name, true, seed));
            float ratio = r.T90 > 0 ? f.T90 / r.T90 : 0;
            string verdict = "ok";
            if (!r.Finished) verdict = "FAIL: 90 % never passed";
            else if (Targets.TryGetValue(name, out var t))
            {
                if (ratio < t.Ratio) verdict = $"FAIL: ratio < {F(t.Ratio, "0.00")}";
                else if (r.OverlapSeconds > t.Overlap) verdict = $"FAIL: overlap > {F(t.Overlap, "0.0")}";
                else if (r.Stuck3 > t.Stuck) verdict = $"FAIL: stuck > {t.Stuck}";
            }
            if (verdict != "ok") fails++;
            Console.WriteLine($"{name,-12} {r.Units,5} {r.Passed,6} {F(r.T90, "0.0"),7} {F(f.T90, "0.0"),7} {F(ratio, "0.00"),6} {F(r.OverlapSeconds, "0.0"),10} {r.Stuck3,9} {r.Repaths,8}  {sw.ElapsedMilliseconds,-6} {verdict}");
        }
        Console.WriteLine(fails == 0 ? "movebench: all targets met" : $"movebench: {fails} scenario(s) failed");
        return fails == 0 ? 0 : 1;
    }
}
