using Rts.Sim.Data;
using Rts.Sim.Testing;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The gate lists of <c>tools/coverage/</c> (architecture/testing.md "Report and gate"): every coverage key
/// (<see cref="CoverageTotals.AllKeys"/>: each <see cref="CoverageEvent"/>, each order type issued / finished, each
/// command type) is in exactly one of required.txt, scenario-only.txt, ignored.txt; no list names an unknown key; every
/// ignored key says why. A new mechanic that appends an event, an order type or a command must classify it here.
/// </summary>
public class CoverageListsTests
{
    private static readonly string[] ListNames = ["required.txt", "scenario-only.txt", "ignored.txt"];

    private static string ListPath(string name) => Path.Combine(DataPaths.FindDataRoot(), "..", "tools", "coverage", name);

    [Fact]
    public void EveryKeyIsInExactlyOneList()
    {
        var where = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var name in ListNames)
            foreach (var key in CoverageTotals.ReadList(ListPath(name)).Keys)
            {
                if (!where.TryGetValue(key, out var lists)) where[key] = lists = [];
                lists.Add(name);
            }
        var all = CoverageTotals.AllKeys();
        var unlisted = all.Where(k => !where.ContainsKey(k)).ToList();
        var twice = where.Where(p => p.Value.Count > 1).Select(p => p.Key + " (" + string.Join(", ", p.Value) + ")").ToList();
        var known = new HashSet<string>(all, StringComparer.Ordinal);
        var unknown = where.Keys.Where(k => !known.Contains(k)).Order(StringComparer.Ordinal).ToList();
        Assert.True(unlisted.Count == 0, "coverage keys in no list of tools/coverage/ (add each to required.txt, scenario-only.txt or ignored.txt): " + string.Join(' ', unlisted));
        Assert.True(twice.Count == 0, "coverage keys in more than one list: " + string.Join(' ', twice));
        Assert.True(unknown.Count == 0, "unknown keys in tools/coverage/ (renamed or removed?): " + string.Join(' ', unknown));
    }

    [Fact]
    public void IgnoredAndScenarioOnlyKeysSayWhy()
    {
        foreach (var name in new[] { "scenario-only.txt", "ignored.txt" })
        {
            var noReason = CoverageTotals.ReadList(ListPath(name)).Where(p => p.Value.Length == 0).Select(p => p.Key).ToList();
            Assert.True(noReason.Count == 0, name + ": keys without a reason (key  # reason): " + string.Join(' ', noReason));
        }
    }

    [Fact]
    public void RequiredListIsNotEmpty() => Assert.NotEmpty(CoverageTotals.ReadList(ListPath("required.txt")));
}
