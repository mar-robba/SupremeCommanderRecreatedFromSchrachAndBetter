using System.Diagnostics;
using System.Globalization;
using Rts.Sim.Data;
using Rts.Sim.Testing;

/// <summary>
/// (E5) `Rts.Bench -- movebench &lt;scenario|all&gt; [--seed N]`: crowd movement scenarios (Rts.Sim.Testing.MoveBench)
/// against their free-flow twins. One fixed-width line per scenario: units, passed, time until 90 % passed (s), the
/// free twin's, throughput ratio (free t90 / t90), overlap-seconds (pair-seconds closer than 0.8 x radii), units
/// stuck > 3 s (no progress to their goal), repaths (stuck / blocked repath requests), alt (units
/// through the second choke of `twogap_200`). Exit 1 when a target fails.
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
        if (args.Contains("--diag")) return Diag(db, names[0], seed);
        Console.WriteLine($"movebench seed {seed}");
        Console.WriteLine("scenario     units passed   t90 s  free s  ratio  overlap-s  stuck>3s  repaths  alt  ms     verdict");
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
            Console.WriteLine($"{name,-12} {r.Units,5} {r.Passed,6} {F(r.T90, "0.0"),7} {F(f.T90, "0.0"),7} {F(ratio, "0.00"),6} {F(r.OverlapSeconds, "0.0"),10} {r.Stuck3,9} {r.Repaths,8} {r.Alt,4}  {sw.ElapsedMilliseconds,-6} {verdict}");
        }
        Console.WriteLine(fails == 0 ? "movebench: all targets met" : $"movebench: {fails} scenario(s) failed");
        return fails == 0 ? 0 : 1;
    }

    /// <summary>`movebench NAME --diag`: where the overlap happens (pair-seconds per 4-cell x band, split by whether
    /// both units move), and where units without progress for 3 s stand.</summary>
    static int Diag(BlueprintDb db, string name, int seed)
    {
        var run = MoveBench.Build(db, name, false, seed);
        var w = run.Sim.World;
        var u = w.Units;
        int n = run.Units.Count;
        var bands = new SortedDictionary<int, (float Both, float One, float Deep)>();
        var best = new float[n];
        var last = new int[n];
        Array.Fill(best, float.MaxValue);
        var stuckAt = new List<string>();
        var stuck = new bool[n];
        for (int tick = 0; tick < Math.Min(run.MaxTicks, 1500); tick++)
        {
            run.Sim.Step();
            var cong = Rts.Sim.Pathfinding.Congestion.Of(w);
            if (tick % 20 == 0)
            {
                int top = 0, topS = -1;
                for (int s = 0; s < cong.SX * cong.SY; s++) if (cong.CountOf(s) > top) { top = cong.CountOf(s); topS = s; }
                Console.WriteLine($"t{tick / 10f:0.0} congestion: packed {cong.PackedSectors}, top sector ({topS % Math.Max(1, cong.SX)},{topS / Math.Max(1, cong.SX)}) = {top}, reroutes {cong.Reroutes}, replans {cong.Replans}");
            }
            for (int a = 0; a < n; a++)
            {
                int i = run.Units[a].Index;
                ref var mv = ref u.Move[i];
                if (mv.HasGoal && !run.Passed(a, u.Pos[i]))
                {
                    float d = Rts.Sim.Core.DMath.Distance(u.Pos[i], mv.Goal);
                    if (d < best[a] - 0.5f) { best[a] = d; last[a] = tick; }
                    else if (tick - last[a] > 30 && !stuck[a])
                    {
                        stuck[a] = true;
                        stuckAt.Add($"t{tick / 10f:0.0} ({u.Pos[i].X:0.0},{u.Pos[i].Y:0.0}) v={mv.Speed:0.00} rep={mv.StuckRepaths}");
                    }
                }
                else last[a] = tick;
                float ri = w.BpOf(i).Radius;
                for (int b = a + 1; b < n; b++)
                {
                    int j = run.Units[b].Index;
                    float r = ri + w.BpOf(j).Radius;
                    float d2 = Rts.Sim.Core.DMath.DistanceSquared(u.Pos[i], u.Pos[j]);
                    if (d2 >= 0.64f * r * r) continue;
                    int band = (int)MathF.Floor((u.Pos[i].X + u.Pos[j].X) * 0.5f / 4f) * 4;
                    bands.TryGetValue(band, out var v);
                    bool both = u.Move[i].HasGoal && u.Move[j].HasGoal;
                    if (both) v.Both += 0.1f; else v.One += 0.1f;
                    if (d2 < 0.36f * r * r) v.Deep += 0.1f;
                    bands[band] = v;
                }
            }
        }
        Console.WriteLine($"{name} overlap pair-seconds by x band (both have goals / one idle / deep < 0.6 r):");
        foreach (var (band, v) in bands)
            if (v.Both + v.One > 5) Console.WriteLine($"  x {band,3}-{band + 4,-3} {F(v.Both, "0.0"),8} {F(v.One, "0.0"),8} {F(v.Deep, "0.0"),8}");
        Console.WriteLine($"stuck (no 0.5 progress in 3 s): {stuckAt.Count}");
        foreach (var s in stuckAt) Console.WriteLine("  " + s);
        return 0;
    }
}
