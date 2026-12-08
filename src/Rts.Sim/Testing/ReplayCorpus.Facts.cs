using System.Globalization;
using System.Text;
using Rts.Sim.Core;

namespace Rts.Sim.Testing;

public static partial class ReplayCorpus
{
    /// <summary>
    /// The facts of one corpus entry (<c>NAME.facts.txt</c>): ordered <c>key value</c> lines. Meta keys (version, entry,
    /// group, math, scenario = the scenario file's text hash) say what the file is; <c>ticks</c>, <c>hash</c> and the
    /// named facts (<c>winner</c>, per army <c>armyN.alive|structures|built|lost|killed|mass_spent|mass_collected</c>,
    /// the nonzero coverage counts <c>event.NAME</c>) say what happened; <c>part.NAME</c> = E12's per-system sub-hashes
    /// (<see cref="StateHashParts"/>: which system's saved state moved).
    /// </summary>
    public sealed class Facts
    {
        public const int FormatVersion = 1;
        public static readonly string[] MetaKeys = ["version", "entry", "group", "math", "scenario"];
        public readonly List<KeyValuePair<string, string>> Lines = new();

        public string? Get(string key) => Lines.FirstOrDefault(l => l.Key == key).Value;
        public ulong Hash => ulong.Parse(Get("hash") ?? "0", NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        private void Add(string k, object v) => Lines.Add(new(k, Convert.ToString(v, CultureInfo.InvariantCulture)!));

        /// <summary>The facts of the end state of a re-simulated entry.</summary>
        public static Facts Of(Simulation sim, Entry e, ulong scenarioHash)
        {
            var w = sim.World;
            var f = new Facts();
            f.Add("version", FormatVersion);
            f.Add("entry", e.Name);
            f.Add("group", e.Group.Replace(' ', '_'));
            f.Add("math", DMath.Version);
            f.Add("scenario", scenarioHash.ToString("X16"));
            f.Add("ticks", w.Tick);
            f.Add("hash", sim.StateHash().ToString("X16"));
            var parts = StateHashParts.Compute(sim);
            for (int i = 0; i < parts.Length; i++) f.Add("part." + StateHashParts.Names[i], parts[i].ToString("X16"));
            f.Add("winner", w.WinningTeam);
            var u = w.Units;
            int n = w.Armies.Length;
            int[] mobile = new int[n], structures = new int[n];
            for (int k = 0; k < u.AliveCount; k++)
            {
                int i = u.AliveList[k], a = u.Army[i];
                if (a < 0 || a >= n) continue;
                if (w.Blueprints[u.Bp[i]].IsStructure) structures[a]++; else mobile[a]++;
            }
            for (int a = 0; a < n; a++)
            {
                var s = w.Armies[a].Stats;
                string p = $"army{a + 1}.";
                f.Add(p + "alive", mobile[a]);
                f.Add(p + "structures", structures[a]);
                f.Add(p + "built", s.UnitsBuilt + s.StructuresBuilt);
                f.Add(p + "lost", s.UnitsLost);
                f.Add(p + "killed", s.UnitsKilled);
                f.Add(p + "mass_spent", (long)Math.Round(s.MassSpent));
                f.Add(p + "mass_collected", (long)Math.Round(s.MassCollected));
            }
            var ev = SimCoverage.Of(w).Events;
            for (int i = 0; i < ev.Length; i++)
                if (ev[i] > 0) f.Add("event." + (CoverageEvent)i, ev[i]);
            return f;
        }

        public string ToText()
        {
            var sb = new StringBuilder("# (A6) replay corpus facts: written by tools/test/rebless.py, checked by ReplayCorpusTests (docs/architecture/testing.md \"Replay corpus\")\n");
            foreach (var l in Lines) sb.Append(l.Key).Append(' ').Append(l.Value).Append('\n');
            return sb.ToString();
        }

        /// <summary>Parses a facts file; <see cref="FormatException"/> for another format version or a bad line.</summary>
        public static Facts Parse(string text)
        {
            var f = new Facts();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int sp = line.IndexOf(' ');
                if (sp <= 0) throw new FormatException($"bad line '{line}'");
                f.Lines.Add(new(line[..sp], line[(sp + 1)..].Trim()));
            }
            if (f.Get("version") != FormatVersion.ToString(CultureInfo.InvariantCulture))
                throw new FormatException($"facts format {f.Get("version") ?? "none"}, this build reads {FormatVersion}");
            return f;
        }
    }

    /// <summary>The check of one entry: the blessed facts against a re-simulation with this build.</summary>
    public sealed record Verdict(Entry Entry, Facts? Old, Facts? New, int FirstDiffTick, long WallMs, string? Error)
    {
        public bool Moved => Error != null || Old!.Hash != New!.Hash || Changes.Count > 0 || Systems.Count > 0;

        /// <summary>The systems whose sub-hash moved (<c>part.NAME</c>).</summary>
        public List<string> Systems => Diff(k => k.StartsWith("part.", StringComparison.Ordinal)).Select(d => d.Key[5..]).ToList();

        /// <summary>The named facts that moved, <c>key old -> new</c> (ticks, winner, army numbers, event counts).</summary>
        public List<string> Changes => Diff(k => !k.StartsWith("part.", StringComparison.Ordinal) && k != "hash" && !Facts.MetaKeys.Contains(k))
            .Select(d => $"{d.Key} {d.Old ?? "-"} -> {d.New ?? "-"}").ToList();

        public bool ScenarioEdited => Old != null && New != null && Old.Get("scenario") != New.Get("scenario");

        private List<(string Key, string? Old, string? New)> Diff(Func<string, bool> keep)
        {
            var r = new List<(string, string?, string?)>();
            if (Old == null || New == null) return r;
            var keys = Old.Lines.Select(l => l.Key).Concat(New.Lines.Select(l => l.Key)).Where(keep).Distinct();
            foreach (var k in keys)
            {
                string? a = Old.Get(k), b = New.Get(k);
                if (a != b) r.Add((k, a, b));
            }
            return r;
        }

        /// <summary>A few lines for a test failure or the rebless table: verdict, hashes, first differing tick, the
        /// moved systems and named facts.</summary>
        public string Report(int maxChanges = 24)
        {
            var e = Entry;
            if (Error != null) return $"{e.Name} ({e.Group}): REBLESS NEEDED: {Error}";
            if (!Moved) return $"{e.Name} ({e.Group}): unchanged, hash {New!.Hash:X16}, {WallMs} ms";
            var sb = new StringBuilder($"{e.Name} ({e.Group}): MOVED, hash {Old!.Hash:X16} -> {New!.Hash:X16}");
            sb.Append(FirstDiffTick >= 0 ? $", first differing replay hash at tick {FirstDiffTick}" : ", every recorded replay hash equal");
            if (ScenarioEdited) sb.Append(" (the scenario file was edited since the blessing)");
            var sys = Systems;
            sb.Append("\n  systems moved: ").Append(sys.Count > 0 ? string.Join(", ", sys) : "none");
            var ch = Changes;
            sb.Append("\n  facts moved: ").Append(ch.Count > 0 ? string.Join("; ", ch.Take(maxChanges)) + (ch.Count > maxChanges ? $"; ... {ch.Count - maxChanges} more" : "") : "none");
            return sb.ToString();
        }
    }
}
