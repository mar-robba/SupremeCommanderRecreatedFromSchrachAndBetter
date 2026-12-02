using System.Diagnostics;
using System.Globalization;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Testing;
using Rts.Sim.World;

/// <summary>
/// (A8) <c>aimatrix &lt;name&gt; [--minutes M] [--seeds LIST] [--par N] [--log DIR] [--games] | --list</c>: a named matrix of
/// headless AI-vs-AI matches (AI_TUNING "Standard matrices") in parallel child processes, then a fixed 10-line summary
/// that the later AI modules (A9-A13) read as their acceptance numbers (architecture/tools.md "AI matrix").
/// Each game is exactly one <c>ai</c> match (<see cref="AiMatch.Run"/>, 1 sim thread, same settings, same state hash),
/// run by <c>aimatrix --worker MINUTES SPEC</c> in its own process (the bench keeps static per-match state);
/// AI_CFG / AI_CFG_&lt;Difficulty&gt; / AI_CFG&lt;army&gt; pass through the environment. Same seeds = same summary lines
/// except the last (timing) one.
/// </summary>
public static class AiMatrix
{
    /// <summary>One match: preset, seed, difficulties per slot, players, map size, factions ("" = all UEF), teams per slot
    /// ("" = free for all), game options spec ("" = classic).</summary>
    public sealed record Game(string Preset, int Seed, string Diffs, int Players, int Map, string Factions = "", string Teams = "", string Options = "")
    {
        public string Name => $"{Preset}_{Seed}_{Diffs.Replace(',', 'v')}_{Players}p_{Map}" + (Factions.Length > 0 ? "_" + Factions.Replace(',', 'v') : "")
                              + (Teams.Length > 0 ? "_t" + Teams.Replace(",", "") : "") + (Options.Length > 0 ? "_" + Options.Replace(',', '_').Replace('=', '-') : "");
        public string Spec => string.Join(':', Preset, Seed, Diffs, Players, Map, Factions, Teams, Options);
        public static Game Parse(string s)
        {
            var p = s.Split(':');
            return new Game(p[0], int.Parse(p[1]), p[2], int.Parse(p[3]), int.Parse(p[4]), p.Length > 5 ? p[5] : "", p.Length > 6 ? p[6] : "", p.Length > 7 ? p[7] : "");
        }
        /// <summary>The arguments of the equivalent <c>ai</c> line (1 sim thread).</summary>
        public string[] AiArgs(float minutes)
        {
            var a = new List<string> { minutes.ToString(CultureInfo.InvariantCulture), Map.ToString(), Seed.ToString(), Diffs, "1", Players.ToString(), Preset };
            if (Factions.Length > 0 || Options.Length > 0) a.Add(Factions.Length > 0 ? Factions : "uef");
            if (Options.Length > 0) a.Add(Options);
            if (Teams.Length > 0) a.Add("teams=" + Teams);
            return a.ToArray();
        }
        public string Side(int slot, string mode) => mode switch
        {
            "team" => "team " + Teams.Split(',')[slot],
            "difficulty" => Cap(Diffs.Split(',')[Math.Min(slot, Diffs.Split(',').Length - 1)]),
            "faction" => Factions.Split(',')[Math.Min(slot, Factions.Split(',').Length - 1)],
            _ => "seat " + slot,
        };
    }

    /// <summary>A named matrix: its games for a seed list (default <see cref="Seeds"/>), the time cap, one line saying what it is.</summary>
    public sealed record Def(string Name, string Seeds, float Minutes, string What, Func<string, List<Game>> Make);

    private static readonly string[] Land = ["plains", "lakes", "highlands", "canyon"];

    private static List<Game> Grid(string diffs, string seeds, bool bothSides = false, string[]? presets = null, int players = 2, int map = 256,
                                   string[]? factions = null, string teams = "", string options = "")
    {
        var list = new List<Game>();
        var dl = new List<string> { diffs };
        string rev = string.Join(',', diffs.Split(',').Reverse());
        if (bothSides && rev != diffs) dl.Add(rev);
        foreach (var preset in presets ?? Land)
            foreach (int seed in SeedList(seeds))
                foreach (var f in factions ?? [""])
                    foreach (var d in dl)
                        list.Add(new Game(preset, seed, d, players, map, f, teams, options));
        return list;
    }

    /// <summary>The named matrices (AI_TUNING "Standard matrices"; changing one changes every later module's baseline).</summary>
    public static readonly IReadOnlyList<Def> Matrices =
    [
        new("quick", "7,42", 45, "normal v normal, 4 land presets x seeds {0}, map 256", s => Grid("normal,normal", s)),
        new("nvn", "1-23,42", 45, "normal v normal, 4 land presets x seeds {0}, map 256", s => Grid("normal,normal", s)),
        new("hvn", "1-24", 45, "hard v normal both seats, 4 land presets x seeds {0}, map 256", s => Grid("hard,normal", s, bothSides: true)),
        new("hvh", "1-24", 45, "hard v hard, 4 land presets x seeds {0}, map 256", s => Grid("hard,hard", s)),
        new("evn", "3,5,7,9,11,42", 45, "easy v normal both seats, 4 land presets x seeds {0}, map 256", s => Grid("easy,normal", s, bothSides: true)),
        new("cvu", "1-12", 45, "cybran v uef normal both seats, 4 land presets x seeds {0}, map 256", s => Grid("normal,normal", s, factions: ["cybran,uef", "uef,cybran"])),
        new("ffa", "42,7,3", 60, "4 normal AIs free for all, plains 512 x seeds {0}", s => Grid("normal,normal,normal,normal", s, presets: ["plains"], players: 4, map: 512)),
        new("archipelago", "1-12", 45, "normal v normal uef/cybran both seats, archipelago 256 x seeds {0}",
            s => Grid("normal,normal", s, presets: ["archipelago"], factions: ["uef,cybran", "cybran,uef"])),
        new("2v2", "3,7,42", 60, "normal 2v2 (teams 1,1,2,2; uef+cybran each), 4 land presets x seeds {0}, map 512",
            s => Grid("normal,normal,normal,normal", s, players: 4, map: 512, factions: ["uef,cybran,cybran,uef"], teams: "1,1,2,2")),
    ];

    public static int Run(string[] args)
    {
        if (args.Length >= 3 && args[0] == "--worker") return Worker(float.Parse(args[1], CultureInfo.InvariantCulture), Game.Parse(args[2]));
        string? name = null, seeds = null, logDir = null;
        float? minutes = null;
        int par = Environment.ProcessorCount;
        bool games = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--minutes": minutes = float.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seeds": seeds = args[++i]; break;
                case "--par": par = Math.Max(1, int.Parse(args[++i])); break;
                case "--log": logDir = args[++i]; break;
                case "--games": games = true; break;
                case "--list":
                    foreach (var m in Matrices) Console.WriteLine($"{m.Name,-12} {m.Make(m.Seeds).Count,4} games, {m.Minutes} min: {string.Format(m.What, m.Seeds)}");
                    return 0;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal) || name != null) throw new ArgumentException("aimatrix: unknown argument " + args[i]);
                    name = args[i];
                    break;
            }
        }
        var def = Matrices.FirstOrDefault(m => m.Name == name)
                  ?? throw new ArgumentException($"aimatrix: unknown matrix '{name}' (--list: {string.Join(' ', Matrices.Select(m => m.Name))})");
        seeds ??= def.Seeds;
        float cap = minutes ?? def.Minutes;
        var list = def.Make(seeds);
        if (logDir != null) Directory.CreateDirectory(logDir);
        Console.WriteLine($"aimatrix {def.Name}: {list.Count} games of `ai` in child processes" + (logDir != null ? $", logs in {logDir}" : ""));
        var results = new Result[list.Count];
        var wall = Stopwatch.StartNew();
        Parallel.For(0, list.Count, new ParallelOptions { MaxDegreeOfParallelism = par }, k =>
        {
            results[k] = Launch(list[k], cap, out string log);
            if (logDir != null) File.WriteAllText(Path.Combine(logDir, list[k].Name + ".txt"), log);
        });
        if (games)
            for (int k = 0; k < list.Count; k++)
            {
                var r = results[k];
                string what = r.Error != null ? "ERROR " + r.Error : r.Winners.Length == 0 ? "no winner" : "won by " + string.Join("+", r.Winners.Select(s => list[k].Side(s, SideMode(list))));
                Console.WriteLine($"  {list[k].Name,-44} {what} at {Clock(r.EndTicks)}{(r.Lopsided != "none" ? " lopsided:" + r.Lopsided : "")}  (ai {string.Join(' ', list[k].AiArgs(cap))})");
            }
        foreach (var line in Summary(def, seeds, cap, list, results, wall.Elapsed.TotalSeconds, par)) Console.WriteLine(line);
        return results.Any(r => r.Error != null) ? 1 : 0;
    }

    /// <summary>What one game reports (the worker's AIMATRIX line).</summary>
    public sealed class Result
    {
        public string? Error;
        public int EndTicks;
        public int[] Winners = [];
        public string Hash = "";
        public string Lopsided = "none";
        public int RolesBuilt, RolesTotal;
        public string[] Missing = [];
        public int[] Tier = [], Experimentals = [], T3Tick = [], AttackTick = [], Waves = [];
        public double AiP95, AiAvg;
        public bool Finished => Winners.Length > 0;

        public string Format() => string.Join(' ', "AIMATRIX", $"end={EndTicks}", $"win={(Winners.Length == 0 ? "-" : string.Join(',', Winners))}", $"hash={Hash}",
            $"lop={Lopsided}", $"roster={RolesBuilt}/{RolesTotal}", $"miss={(Missing.Length == 0 ? "-" : string.Join(',', Missing))}", $"tier={Join(Tier)}",
            $"exp={Join(Experimentals)}", $"t3={Join(T3Tick)}", $"atk={Join(AttackTick)}", $"waves={Join(Waves)}",
            $"aip95={AiP95.ToString("F4", CultureInfo.InvariantCulture)}", $"aiavg={AiAvg.ToString("F4", CultureInfo.InvariantCulture)}");

        public static Result Parse(string line)
        {
            var r = new Result();
            foreach (var kv in line.Split(' ').Skip(1))
            {
                int e = kv.IndexOf('=');
                string k = kv[..e], v = kv[(e + 1)..];
                switch (k)
                {
                    case "end": r.EndTicks = int.Parse(v); break;
                    case "win": r.Winners = v == "-" ? [] : Ints(v); break;
                    case "hash": r.Hash = v; break;
                    case "lop": r.Lopsided = v; break;
                    case "roster": r.RolesBuilt = int.Parse(v.Split('/')[0]); r.RolesTotal = int.Parse(v.Split('/')[1]); break;
                    case "miss": r.Missing = v == "-" ? [] : v.Split(','); break;
                    case "tier": r.Tier = Ints(v); break;
                    case "exp": r.Experimentals = Ints(v); break;
                    case "t3": r.T3Tick = Ints(v); break;
                    case "atk": r.AttackTick = Ints(v); break;
                    case "waves": r.Waves = Ints(v); break;
                    case "aip95": r.AiP95 = double.Parse(v, CultureInfo.InvariantCulture); break;
                    case "aiavg": r.AiAvg = double.Parse(v, CultureInfo.InvariantCulture); break;
                }
            }
            return r;
        }

        private static string Join(int[] a) => a.Length == 0 ? "-" : string.Join(',', a);
        private static int[] Ints(string v) => v == "-" ? [] : v.Split(',').Select(int.Parse).ToArray();
    }

    // ---- parent: child processes ----

    private static Result Launch(Game g, float minutes, out string log)
    {
        string exe = Environment.ProcessPath ?? "dotnet";
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(exe) == "dotnet") psi.ArgumentList.Add(typeof(AiMatrix).Assembly.Location);
        foreach (var a in new[] { "aimatrix", "--worker", minutes.ToString(CultureInfo.InvariantCulture), g.Spec }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        // A 60-minute 4-player game on 512 takes a few minutes on one thread; 90 minutes = hung.
        if (!p.WaitForExit(TimeSpan.FromMinutes(90))) { p.Kill(entireProcessTree: true); p.WaitForExit(); }
        log = stdout.Result + stderr.Result;
        var line = log.Split('\n').LastOrDefault(l => l.StartsWith("AIMATRIX ", StringComparison.Ordinal));
        if (line != null) return Result.Parse(line.TrimEnd('\r'));
        string tail = log.Length > 120 ? log[^120..] : log;
        return new Result { Error = p.HasExited && p.ExitCode != 0 ? $"exit {p.ExitCode}: " + tail.Replace('\n', ' ').Trim() : "no result (timeout?) " + tail.Replace('\n', ' ').Trim() };
    }

    // ---- worker: one `ai` match plus its result line ----

    private static int Worker(float minutes, Game g)
    {
        int players = g.Players;
        var t3 = Enumerable.Repeat(-1, players).ToArray();
        var atk = Enumerable.Repeat(-1, players).ToArray();
        var land = new List<float[]>(); // land value per army at each game minute (lopsided metric)
        double aiSum = 0;
        int aiTicks = 0;
        AiMatch.AfterTick = sim =>
        {
            var w = sim.World;
            if (w.Tick > 1) { aiSum += sim.Profile.LastMs[(int)SimProfile.Stage.Ai]; aiTicks++; } // as StageStats: without the first tick
            if (w.Tick % 100 == 0 && AiSystem.StateOf(w) is { } st)
                for (int a = 0; a < players; a++)
                    if (st.BrainOrNull(a) is { } b)
                    {
                        if (t3[a] < 0 && b.Stats.MaxTier >= 3) t3[a] = w.Tick;
                        if (atk[a] < 0 && b.Military.WavesLaunched > 0) atk[a] = w.Tick;
                    }
            if (w.Tick % 600 == 0) land.Add(Enumerable.Range(0, players).Select(a => w.Armies[a].Defeated ? 0f : LandValue(w, a)).ToArray());
        };
        Result? res = null;
        AiMatch.AtEnd = (sim, stages) =>
        {
            var w = sim.World;
            var st = AiSystem.StateOf(w);
            var r = new Result
            {
                EndTicks = w.Tick,
                Winners = w.WinningTeam < 0 ? [] : Enumerable.Range(0, players).Where(a => w.Armies[a].Team == w.WinningTeam).ToArray(),
                Hash = sim.StateHash().ToString("X16"),
                Lopsided = players == 2 ? Lopsided(land, w.WinningTeam >= 0 ? w.GameTime / 60f : (float?)null) : "none",
                Tier = Enumerable.Range(0, players).Select(a => st?.BrainOrNull(a)?.Stats.MaxTier ?? 0).ToArray(),
                Experimentals = Enumerable.Range(0, players).Select(a => st?.BrainOrNull(a)?.Stats.Experimentals ?? 0).ToArray(),
                Waves = Enumerable.Range(0, players).Select(a => st?.BrainOrNull(a)?.Military.WavesLaunched ?? 0).ToArray(),
                T3Tick = t3, AttackTick = atk,
                AiP95 = stages.Percentile((int)SimProfile.Stage.Ai, 0.95),
                AiAvg = aiTicks > 0 ? aiSum / aiTicks : 0,
            };
            Roster(w, r);
            res = r;
        };
        AiMatch.Run(g.AiArgs(minutes), passive: false);
        Console.WriteLine(res!.Format());
        return 0;
    }

    /// <summary>Mass value of an army's complete mobile land combat units (the status lines' <c>lv=</c>).</summary>
    private static float LandValue(SimWorld w, int army)
    {
        var u = w.Units;
        float m = 0;
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            if (!u.IsActive(i) || u.Army[i] != army || !u.IsComplete(i)) continue;
            var bp = w.BpOf(i);
            if (bp.IsMobile && bp.Movement.Layer == MotionLayer.Land && !bp.Has(UnitCategory.Engineer) && !bp.Has(UnitCategory.Commander))
                m += bp.Economy.BuildCostMass;
        }
        return m;
    }

    /// <summary>AI_TUNING "lopsided metric" (2 players): the first game minute where one army's land value has been
    /// &gt;= 2x the other's and &gt;= 2000 mass for 5 minutes in a row; "ended" if the game ended within 10 minutes of it,
    /// "stalled" if it still ran 10 minutes later, "none" if never lopsided or the cap came first.</summary>
    public static string Lopsided(IReadOnlyList<float[]> minutes, float? endMinute)
    {
        int streak = 0, side = -1, evt = -1, last = 0;
        for (int m = 0; m < minutes.Count; m++)
        {
            var v = minutes[m];
            last = m + 1; // samples are taken at the end of each game minute
            float hi = Math.Max(v[0], v[1]), lo = Math.Min(v[0], v[1]);
            int sd = v[0] >= v[1] ? 0 : 1;
            if (hi >= 2000f && hi >= 2f * lo) { streak = sd == side ? streak + 1 : 1; side = sd; }
            else { streak = 0; side = -1; }
            if (streak == 5 && evt < 0) evt = last;
        }
        if (evt < 0) return "none";
        if (endMinute is { } end) return end <= evt + 10 ? "ended" : "stalled";
        return last >= evt + 10 ? "stalled" : "none";
    }

    /// <summary>Roster use (A1 coverage): the distinct non-commander blueprints of the faction roles in play, and how many
    /// of them were ever built (finished or upgraded to) in this game.</summary>
    private static void Roster(SimWorld w, Result r)
    {
        var built = SimCoverage.Of(w).Built;
        var seen = new SortedDictionary<int, string>();
        foreach (var f in w.Armies.Select(a => a.Faction).Distinct().OrderBy(f => f, StringComparer.Ordinal))
            if (w.Blueprints.Factions.Get(f) is { } fb)
                foreach (var kv in fb.RoleIndices.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                    if (kv.Value >= 0 && !w.Blueprints[kv.Value].Has(UnitCategory.Commander) && !seen.ContainsKey(kv.Value))
                        seen[kv.Value] = f + ":" + kv.Key;
        r.RolesTotal = seen.Count;
        r.RolesBuilt = seen.Count(kv => built[kv.Key] > 0);
        r.Missing = seen.Where(kv => built[kv.Key] == 0).Select(kv => kv.Value).OrderBy(s => s, StringComparer.Ordinal).ToArray();
    }

    // ---- the summary ----

    /// <summary>Who a win is credited to: teams, else the difficulty when the seats differ in it, else the faction, else the seat.</summary>
    private static string SideMode(List<Game> list)
    {
        if (list.Any(g => g.Teams.Length > 0)) return "team";
        if (list.Any(g => g.Diffs.Split(',').Distinct().Count() > 1)) return "difficulty";
        if (list.Any(g => g.Factions.Split(',').Distinct().Count() > 1)) return "faction";
        return "seat";
    }

    /// <summary>The fixed 10 lines (only the last one depends on the machine).</summary>
    public static List<string> Summary(Def def, string seeds, float cap, List<Game> list, Result[] res, double wallSeconds, int par)
    {
        var ok = Enumerable.Range(0, list.Count).Where(k => res[k].Error == null).ToList();
        var fin = ok.Where(k => res[k].Finished).ToList();
        var lines = new List<string>(10);
        // 1. what
        lines.Add($"matrix {def.Name}: {list.Count} games, {string.Format(def.What, seeds)}, cap {cap:0.#} min");
        // 2. finished
        var presets = list.Select(g => g.Preset).Distinct().ToList();
        int by30 = fin.Count(k => res[k].EndTicks <= 30 * 600);
        var errs = Enumerable.Range(0, list.Count).Where(k => res[k].Error != null).ToList();
        lines.Add($"finished {fin.Count}/{list.Count}" + (presets.Count > 1 ? " (" + string.Join(", ", presets.Select(p => $"{p} {fin.Count(k => list[k].Preset == p)}/{list.Count(g => g.Preset == p)}")) + ")" : "")
                  + $", by 30 min {by30}, no winner {ok.Count - fin.Count}, errors {errs.Count}" + (errs.Count > 0 ? $" (first: {list[errs[0]].Name})" : ""));
        // 3. end time
        var ends = fin.Select(k => res[k].EndTicks / 600.0).OrderBy(x => x).ToList();
        lines.Add(ends.Count == 0 ? "end time: no finished game"
            : $"end time of finished games: mean {ends.Average():F1} min, median {ends[ends.Count / 2]:F1}, min {ends[0]:F1}, max {ends[^1]:F1}");
        // 4. wins
        string mode = SideMode(list);
        var wins = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var k in ok)
            for (int s = 0; s < list[k].Players; s++) wins.TryAdd(list[k].Side(s, mode), 0);
        foreach (var k in fin)
            foreach (var side in res[k].Winners.Select(s => list[k].Side(s, mode)).Distinct()) wins[side]++;
        lines.Add(fin.Count == 0 ? $"wins by {mode}: no decided game"
            : $"wins by {mode} ({fin.Count} decided): " + string.Join(", ", wins.Select(kv =>
            {
                double p = (double)kv.Value / fin.Count;
                return $"{kv.Key} {kv.Value} = {100 * p:F0} % ± {100 * Math.Sqrt(p * (1 - p) / fin.Count):F0}";
            })));
        // 5. lopsided
        var two = ok.Where(k => list[k].Players == 2).ToList();
        int stalled = two.Count(k => res[k].Lopsided == "stalled"), ended = two.Count(k => res[k].Lopsided == "ended");
        lines.Add(two.Count == 0 ? "lopsided: - (2-player games only)"
            : $"lopsided stalled {stalled}/{stalled + ended} (ended {ended}; of {two.Count} 2-player games)");
        // 6. roster
        var share = ok.Where(k => res[k].RolesTotal > 0).Select(k => (double)res[k].RolesBuilt / res[k].RolesTotal).ToList();
        var never = ok.Count == 0 ? [] : ok.Select(k => (IEnumerable<string>)res[k].Missing).Aggregate((a, b) => a.Intersect(b)).OrderBy(s => s, StringComparer.Ordinal).ToList();
        lines.Add(share.Count == 0 ? "roster: -"
            : $"roster: {100 * share.Average():F0} % of the faction roles built per game (min {100 * share.Min():F0}, max {100 * share.Max():F0}); never built: {never.Count}"
              + (never.Count > 0 ? " (" + string.Join(' ', never.Take(8)) + (never.Count > 8 ? " ..." : "") + ")" : ""));
        // 7. tech per AI
        var ais = ok.SelectMany(k => Enumerable.Range(0, res[k].Tier.Length).Select(a => (k, a))).ToList();
        var t3 = ais.Where(x => res[x.k].T3Tick[x.a] >= 0).Select(x => res[x.k].T3Tick[x.a] / 600.0).ToList();
        lines.Add(ais.Count == 0 ? "tech: -"
            : $"tech per AI: max tier mean {ais.Average(x => res[x.k].Tier[x.a]):F2}, T3 reached {100.0 * t3.Count / ais.Count:F0} %" + (t3.Count > 0 ? $" (mean at {t3.Average():F1} min)" : "")
              + $", experimentals {ais.Average(x => res[x.k].Experimentals[x.a]):F2}");
        // 8. army per AI
        var atk = ais.Where(x => res[x.k].AttackTick[x.a] >= 0).Select(x => res[x.k].AttackTick[x.a] / 600.0).ToList();
        lines.Add(ais.Count == 0 ? "army: -"
            : $"army per AI: first attack " + (atk.Count > 0 ? $"mean {atk.Average():F1} min" : "never") + $" (never {100.0 * (ais.Count - atk.Count) / ais.Count:F0} %), waves {ais.Average(x => res[x.k].Waves[x.a]):F1}");
        // 9. fingerprint of the games (equal = the same games, in order)
        ulong h = 14695981039346656037UL;
        foreach (var k in ok)
            foreach (char c in list[k].Name + res[k].Hash + res[k].EndTicks) { h ^= c; h *= 1099511628211UL; }
        lines.Add($"games fingerprint {h:X16} (FNV of name + end hash + end tick of the {ok.Count} games run)");
        // 10. timing (the only machine-dependent line)
        var p95 = ok.Select(k => res[k].AiP95).OrderBy(x => x).ToList();
        lines.Add(p95.Count == 0 ? $"timing: wall {wallSeconds:F0} s, {par} in parallel"
            : $"timing: AI stage p95 {p95[p95.Count / 2]:F3} ms/tick (median of games, max {p95[^1]:F3}), avg {ok.Average(k => res[k].AiAvg):F3}; wall {wallSeconds:F0} s, {par} in parallel, 1 sim thread per game");
        return lines;
    }

    private static List<int> SeedList(string text)
    {
        var o = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int d = part.IndexOf('-');
            if (d > 0) for (int s = int.Parse(part[..d]); s <= int.Parse(part[(d + 1)..]); s++) o.Add(s);
            else o.Add(int.Parse(part));
        }
        return o;
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
    private static string Clock(int ticks) => $"{ticks / 600}:{ticks / 10 % 60:D2}";
}
