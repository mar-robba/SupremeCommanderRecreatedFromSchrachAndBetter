using System.Globalization;
using Rts.Sim.Data;
using Xunit.Abstractions;

namespace Rts.Sim.Tests;

/// <summary>
/// The balance sheet (docs/balance/README.md): blueprints against the FAF 3810 reference (docs/balance/reference-faf3810.csv).
/// Ids, descriptions, cost bands and dominated units fail; drift from FAF is printed, never a failure. Known outliers are
/// the README "Exceptions" table (a listed outlier that is fixed must leave the table too).
/// </summary>
public sealed class BalanceSheetTests
{
    /// <summary>Band half-width: mass / (HP x DPS)^0.5 within x/÷ this of the FAF centre of its class and tech.</summary>
    private const double Band = 1.35;
    private static readonly string[] Armed = ["land_direct", "land_indirect", "land_aa", "air_fighter", "air_ground",
        "naval_surface", "naval_sub", "defense_direct", "defense_aa", "defense_naval", "experimental"];

    private readonly ITestOutputHelper _out;
    public BalanceSheetTests(ITestOutputHelper output) => _out = output;

    private sealed record Unit(UnitBlueprint Bp, string Faction, string Role, string Class, Dictionary<string, string>? Faf)
    {
        public double Mass => Bp.Economy.BuildCostMass;
        public double Hp => Bp.MaxHealth;
        public double Speed => Bp.Movement.MaxSpeed;
        public double Range => Bp.Weapons.Where(w => w.Damage > 0).Select(w => (double)w.Range).DefaultIfEmpty(0).Max();
        public double Dps => Bp.Weapons.Where(w => w.Damage > 0 && w.RateOfFire > 0).Sum(WeaponDps);
        /// <summary>(M4) a DoT hit repeats Pulses times; (U4) a trigger pull fires the Salvo Count or the Beam pulses, and the
        /// cycle is 1 / RateOfFire + RackReload (Combat/CombatCatalog Reload, SalvoCount).</summary>
        private static double WeaponDps(WeaponBlueprint w)
        {
            int shots = w.Beam is { } bm ? Math.Max(1, (int)MathF.Round(bm.Duration / bm.TickInterval)) : Math.Max(1, w.Salvo?.Count ?? 1);
            return (double)w.Damage * w.ProjectilesPerShot * shots * (w.DoT?.Pulses ?? 1) / (1.0 / w.RateOfFire + w.RackReload);
        }
        public string Layer => Bp.IsStructure ? "Structure" : Bp.Movement.Layer.ToString();
    }

    private static string BalanceDir => Path.Combine(Path.GetDirectoryName(DataPaths.FindDataRoot())!, "docs", "balance");

    private static List<Dictionary<string, string>> ReadCsv(string file)
    {
        var lines = File.ReadAllLines(Path.Combine(BalanceDir, file)).Where(l => l.Length > 0 && l[0] != '#').ToList();
        string[] head = lines[0].Split(',');
        // The reference has no quoted cells with commas in the numeric columns; names are read but never used here.
        return lines.Skip(1).Select(l => SplitCsv(l)).Select(c => head.Select((h, i) => (h, v: i < c.Count ? c[i] : ""))
            .ToDictionary(p => p.h, p => p.v)).ToList();
    }

    private static List<string> SplitCsv(string line)
    {
        var cells = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted) { if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else if (c == '"') quoted = false; else cur.Append(c); }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(c);
        }
        cells.Add(cur.ToString());
        return cells;
    }

    private static double Num(Dictionary<string, string>? row, string col) =>
        row != null && double.TryParse(row.GetValueOrDefault(col, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

    private static List<Unit> Units()
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var faf = ReadCsv("reference-faf3810.csv").ToDictionary(r => r["id"]);
        var classes = ReadCsv("role-classes.csv").ToDictionary(r => r["role"], r => r["class"]);
        var units = new List<Unit>();
        foreach (var fac in db.Factions.All)
        {
            var roles = fac.RoleIndices.Select(kv => (role: kv.Key, index: kv.Value)).ToList();
            if (fac.CommanderIndex >= 0) roles.Add(("commander", fac.CommanderIndex));
            foreach (var (role, index) in roles.OrderBy(r => r.role, StringComparer.Ordinal))
            {
                var bp = db.All[index];
                units.Add(new Unit(bp, fac.Id, role, classes.GetValueOrDefault(role, ""),
                    bp.SupComId != null ? faf.GetValueOrDefault(bp.SupComId) : null));
            }
        }
        return units;
    }

    /// <summary>(unit id, check) pairs of the README "Exceptions" table.</summary>
    private static HashSet<(string, string)> Exceptions()
    {
        var set = new HashSet<(string, string)>();
        bool inSection = false;
        foreach (string line in File.ReadAllLines(Path.Combine(BalanceDir, "README.md")))
        {
            if (line.StartsWith("## ")) inSection = line.StartsWith("## Exceptions");
            if (!inSection || !line.StartsWith("| `")) continue;
            string[] c = line.Split('|', StringSplitOptions.TrimEntries);
            set.Add((c[1].Trim('`'), c[2]));
        }
        return set;
    }

    [Fact]
    public void EveryBlueprintHasAKnownUniqueSupComIdAndADescription()
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var faf = ReadCsv("reference-faf3810.csv").ToDictionary(r => r["id"]);
        var errors = new List<string>();
        foreach (var bp in db.All)
        {
            if (string.IsNullOrWhiteSpace(bp.Description)) errors.Add($"{bp.Id}: no Description");
            if (bp.SupComId == null) continue;
            if (!faf.TryGetValue(bp.SupComId, out var row)) errors.Add($"{bp.Id}: SupComId {bp.SupComId} is not in the reference");
            else if (row["faction"] != bp.Faction) errors.Add($"{bp.Id}: SupComId {bp.SupComId} is a {row["faction"]} unit");
        }
        // Enhancement variants ("cybran_commander+T3Engineering", built at load) share their base unit's id.
        foreach (var g in db.All.Where(b => b.SupComId != null && !b.Id.Contains('+')).GroupBy(b => (b.Faction, b.SupComId)).Where(g => g.Count() > 1))
            errors.Add($"{g.Key.SupComId} used by {string.Join(", ", g.Select(b => b.Id))}");
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void CostBandsAndDominatedUnitsMatchTheExceptionsList()
    {
        var units = Units().Where(u => Array.IndexOf(Armed, u.Class) >= 0).ToList();
        var found = new List<(string unit, string check, string row)>();
        // (a) cost band: mass per Lanchester strength (HP x DPS)^0.5 against the FAF median of its class and tech.
        static double Eff(double mass, double hp, double dps) => dps > 0 && hp > 0 ? mass / Math.Sqrt(hp * dps) : 0;
        foreach (var g in units.GroupBy(u => (u.Class, u.Bp.Tech)))
        {
            var reference = g.Select(u => Eff(Num(u.Faf, "mass"), Num(u.Faf, "health"), Num(u.Faf, "dps"))).Where(e => e > 0).Order().ToList();
            if (reference.Count == 0) continue;
            double centre = reference.Count % 2 == 1 ? reference[reference.Count / 2]
                : (reference[reference.Count / 2 - 1] + reference[reference.Count / 2]) / 2;
            foreach (var u in g)
            {
                double e = Eff(u.Mass, u.Hp, u.Dps);
                if (e <= 0 || (e <= centre * Band && e >= centre / Band)) continue;
                double fafE = Eff(Num(u.Faf, "mass"), Num(u.Faf, "health"), Num(u.Faf, "dps"));
                found.Add((u.Bp.Id, "band", $"| `{u.Bp.Id}` | band | mass/strength {e:0.00} (x{e / centre:0.00} of {g.Key.Class} T{g.Key.Tech} {centre:0.00}) | " +
                    $"{fafE:0.00} | U3 / U4 will fix |"));
            }
        }
        // (b) dominated: another unit of the same faction, class and layer costs no more and is no worse at anything.
        foreach (var a in units)
            foreach (var b in units)
            {
                if (a == b || a.Faction != b.Faction || a.Class != b.Class || a.Layer != b.Layer) continue;
                bool noWorse = b.Mass <= a.Mass && b.Hp >= a.Hp && b.Dps >= a.Dps && b.Range >= a.Range && b.Speed >= a.Speed;
                bool better = b.Mass < a.Mass || b.Hp > a.Hp || b.Dps > a.Dps || b.Range > a.Range || b.Speed > a.Speed;
                if (noWorse && better && !found.Any(f => f.unit == a.Bp.Id && f.check == "dominated"))
                    found.Add((a.Bp.Id, "dominated", $"| `{a.Bp.Id}` | dominated | by {b.Bp.Id}: mass {a.Mass}/{b.Mass}, hp {a.Hp}/{b.Hp}, " +
                        $"dps {a.Dps:0.#}/{b.Dps:0.#}, range {a.Range}/{b.Range}, speed {a.Speed}/{b.Speed} | - | U3 / U4 will fix |"));
            }
        var listed = Exceptions();
        var unlisted = found.Where(f => !listed.Contains((f.unit, f.check))).Select(f => f.row).ToList();
        var stale = listed.Where(l => !found.Any(f => (f.unit, f.check) == l)).Select(l => $"{l.Item1} {l.Item2}").ToList();
        _out.WriteLine($"{found.Count} outliers, {listed.Count} listed exceptions");
        Assert.True(unlisted.Count == 0, "New outliers (fix the unit or add the row to docs/balance/README.md \"Exceptions\"):\n" + string.Join("\n", unlisted));
        Assert.True(stale.Count == 0, "Fixed, remove from docs/balance/README.md \"Exceptions\": " + string.Join(", ", stale));
    }

    [Fact]
    public void DriftFromFafIsPrinted()
    {
        int n = 0;
        foreach (var u in Units().Where(u => u.Faf != null))
            foreach (var (field, ours, faf) in new[] { ("mass", u.Mass, Num(u.Faf, "mass")), ("health", u.Hp, Num(u.Faf, "health")),
                         ("max_range", u.Range, Num(u.Faf, "max_range")) })
                if (ours > 0 && faf > 0 && Math.Abs(ours / faf - 1) > 0.5 && ++n <= 400)
                    _out.WriteLine($"warning: {u.Bp.Id} ({u.Bp.SupComId}) {field} {ours} vs FAF {faf} ({(ours / faf - 1) * 100:+0;-0} %)");
        _out.WriteLine($"{n} fields drift over 50 % from FAF 3810 (warning only; python3 -I tools/balance/fidelity.py)");
    }
}
