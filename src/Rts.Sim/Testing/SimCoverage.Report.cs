using System.Text;
using Rts.Sim.Data;
using Rts.Sim.Orders;

namespace Rts.Sim.Testing;

/// <summary>
/// Coverage summed over one or more matches (architecture/testing.md "Report and gate"): every counter by its key
/// (<c>event:X</c>, <c>order:X</c> issued, <c>order:X:finished</c>, <c>command:X</c> applied) plus per-blueprint
/// built / killed-something / died by blueprint id. The bench prints it (<see cref="FormatTable"/>), writes it as JSON
/// and checks it against the gate lists of <c>tools/coverage/</c>.
/// </summary>
public sealed class CoverageTotals
{
    public readonly SortedDictionary<string, long> Counts = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, long> Refused = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, (long Built, long Kills, long Died)> Blueprints = new(StringComparer.Ordinal);
    /// <summary>Faction id → ids of the blueprints of that faction that some other blueprint can build.</summary>
    public readonly SortedDictionary<string, SortedSet<string>> Buildable = new(StringComparer.Ordinal);
    public int Matches;

    /// <summary>Every key the gate knows, sorted: all events, all order types (issued and finished, not None), every
    /// concrete <see cref="Orders.Command"/> type of the sim assembly. A new enum value or command type appears here by
    /// itself, so the list test asks for its classification.</summary>
    public static IReadOnlyList<string> AllKeys()
    {
        var keys = new List<string>();
        foreach (var e in Enum.GetValues<CoverageEvent>()) keys.Add("event:" + e);
        foreach (var t in Enum.GetValues<OrderType>())
        {
            if (t == OrderType.None) continue;
            keys.Add("order:" + t);
            keys.Add("order:" + t + ":finished");
        }
        foreach (var t in typeof(Command).Assembly.GetTypes())
            if (!t.IsAbstract && typeof(Command).IsAssignableFrom(t)) keys.Add("command:" + t.Name);
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    /// <summary>Adds the counters of one finished world.</summary>
    public void Add(SimCoverage c, BlueprintDb db)
    {
        Matches++;
        for (int i = 0; i < c.Events.Length; i++) Bump(Counts, "event:" + (CoverageEvent)i, c.Events[i]);
        for (int t = 1; t < c.OrdersIssued.Length; t++)
        {
            Bump(Counts, "order:" + (OrderType)t, c.OrdersIssued[t]);
            Bump(Counts, "order:" + (OrderType)t + ":finished", c.OrdersFinished[t]);
        }
        foreach (var (k, v) in c.CommandsApplied) Bump(Counts, "command:" + k, v);
        foreach (var (k, v) in c.CommandsRefused) Bump(Refused, "command:" + k, v);
        var buildable = new bool[db.Count];
        for (int b = 0; b < db.Count; b++)
            foreach (int x in db[b].BuildIndices) if ((uint)x < (uint)db.Count && x != b) buildable[x] = true;
        for (int b = 0; b < db.Count && b < c.Built.Length; b++)
        {
            var bp = db[b];
            var cur = Blueprints.GetValueOrDefault(bp.Id);
            Blueprints[bp.Id] = (cur.Built + c.Built[b], cur.Kills + c.Kills[b], cur.Died + c.Died[b]);
            if (!buildable[b] || bp.Faction.Length == 0) continue;
            if (!Buildable.TryGetValue(bp.Faction, out var set)) Buildable[bp.Faction] = set = new SortedSet<string>(StringComparer.Ordinal);
            set.Add(bp.Id);
        }
    }

    private static void Bump(SortedDictionary<string, long> d, string k, long v) => d[k] = d.GetValueOrDefault(k) + v;

    public long Count(string key) => Counts.GetValueOrDefault(key);

    /// <summary>The group of a key, for the table: the CoverageEvent groups, then orders, commands.</summary>
    public static string GroupOf(string key)
    {
        if (key.StartsWith("order:", StringComparison.Ordinal)) return key.EndsWith(":finished", StringComparison.Ordinal) ? "orders done" : "orders";
        if (key.StartsWith("command:", StringComparison.Ordinal)) return "commands";
        if (!Enum.TryParse<CoverageEvent>(key.AsSpan(6), out var e)) return "other";
        if (e is CoverageEvent.JammerActive or CoverageEvent.ContactIdentified or CoverageEvent.PropRemembered) return "intel"; // (M7)
        return e switch
        {
            <= CoverageEvent.AssistedBuild => "construction",
            <= CoverageEvent.UnitDied => "combat",
            <= CoverageEvent.ShieldCollapsed => "strategic",
            <= CoverageEvent.CarrierLaunched => "transport",
            <= CoverageEvent.WalkingShipOnLand => "naval",
            <= CoverageEvent.CloakActive => "intel",
            <= CoverageEvent.TeleportJump => "commander",
            <= CoverageEvent.ArmyDefeated => "game options",
            <= CoverageEvent.PingPlaced => "pings",
            <= CoverageEvent.NovaxShot => "stations",
            _ => "new mechanics",
        };
    }

    /// <summary>The short table: per group "fired/total" and the keys that never fired; then "never built" per faction.</summary>
    public string FormatTable()
    {
        var sb = new StringBuilder();
        sb.Append("COVERAGE (").Append(Matches).Append(Matches == 1 ? " match" : " matches").Append(")\n");
        var groups = new SortedDictionary<string, (int Fired, int Total, List<string> Never)>(StringComparer.Ordinal);
        foreach (var k in AllKeys())
        {
            string g = GroupOf(k);
            var cur = groups.TryGetValue(g, out var have) ? have : (Fired: 0, Total: 0, Never: new List<string>());
            cur.Total++;
            if (Count(k) > 0) cur.Fired++;
            else cur.Never.Add(ShortName(k));
            groups[g] = cur;
        }
        foreach (var (g, v) in groups)
            sb.Append("  ").Append(g.PadRight(13)).Append(' ').Append($"{v.Fired,3}/{v.Total,-3}")
              .Append(v.Never.Count == 0 ? "" : " never: " + string.Join(' ', v.Never)).Append('\n');
        foreach (var (f, ids) in Buildable)
        {
            var never = ids.Where(id => Blueprints.GetValueOrDefault(id).Built == 0).ToList();
            sb.Append("  never built ").Append(f).Append(" (").Append(never.Count).Append('/').Append(ids.Count).Append("): ")
              .Append(string.Join(' ', never)).Append('\n');
        }
        return sb.ToString();
    }

    private static string ShortName(string key)
    {
        int c = key.IndexOf(':');
        string s = key[(c + 1)..];
        return s.EndsWith(":finished", StringComparison.Ordinal) ? s[..^9] : s.EndsWith("Command", StringComparison.Ordinal) ? s[..^7] : s;
    }

    /// <summary>The totals as JSON (keys sorted): counts, refused commands, per-blueprint numbers, never built.</summary>
    public string ToJson()
    {
        var sb = new StringBuilder("{\n  \"matches\": ").Append(Matches).Append(",\n  \"counts\": {");
        AppendMap(sb, AllKeys().Select(k => (k, Count(k))));
        sb.Append("},\n  \"refused\": {");
        AppendMap(sb, Refused.Select(p => (p.Key, p.Value)));
        sb.Append("},\n  \"blueprints\": {");
        bool first = true;
        foreach (var (id, v) in Blueprints)
        {
            if (v.Built == 0 && v.Kills == 0 && v.Died == 0) continue;
            sb.Append(first ? "\n" : ",\n").Append($"    \"{id}\": {{\"built\": {v.Built}, \"kills\": {v.Kills}, \"died\": {v.Died}}}");
            first = false;
        }
        sb.Append("\n  },\n  \"neverBuilt\": {");
        first = true;
        foreach (var (f, ids) in Buildable)
        {
            var never = ids.Where(id => Blueprints.GetValueOrDefault(id).Built == 0).Select(id => "\"" + id + "\"");
            sb.Append(first ? "\n" : ",\n").Append($"    \"{f}\": [").Append(string.Join(", ", never)).Append(']');
            first = false;
        }
        return sb.Append("\n  }\n}\n").ToString();
    }

    private static void AppendMap(StringBuilder sb, IEnumerable<(string Key, long Value)> items)
    {
        bool first = true;
        foreach (var (k, v) in items)
        {
            sb.Append(first ? "\n" : ",\n").Append("    \"").Append(k).Append("\": ").Append(v);
            first = false;
        }
        if (!first) sb.Append("\n  ");
    }

    /// <summary>Reads a gate list of <c>tools/coverage/</c>: one key per line, <c># comment</c> after it, blank lines
    /// ignored. Returns key → the comment (the reason).</summary>
    public static SortedDictionary<string, string> ReadList(string path)
    {
        var d = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int h = line.IndexOf('#');
            string key = (h < 0 ? line : line[..h]).Trim();
            d[key] = h < 0 ? "" : line[(h + 1)..].Trim();
        }
        return d;
    }

    /// <summary>The keys of <paramref name="required"/> that never fired (the gate fails when this is not empty).</summary>
    public List<string> MissingRequired(IEnumerable<string> required) => required.Where(k => Count(k) == 0).ToList();
}
