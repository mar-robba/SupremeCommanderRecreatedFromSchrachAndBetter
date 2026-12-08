using Rts.Sim.Data;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// (A6) The golden replay corpus (docs/architecture/testing.md "Replay corpus"): every entry of
/// <c>Fixtures/replays/corpus.txt</c> re-simulates to its blessed facts. A failure names the moved systems and facts;
/// after an intended sim change run <c>python3 -I tools/test/rebless.py</c> and name the moved entries in the report.
/// </summary>
public class ReplayCorpusTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
    private static string Dir => ReplayCorpus.DefaultDir;

    public static TheoryData<string> Entries()
    {
        var d = new TheoryData<string>();
        foreach (var e in ReplayCorpus.ReadList(ReplayCorpus.DefaultDir)) d.Add(e.Name);
        return d;
    }

    private static ReplayCorpus.Entry Entry(string name) => ReplayCorpus.ReadList(Dir).Single(e => e.Name == name);

    [Theory]
    [MemberData(nameof(Entries))]
    public void EntryReSimulatesToItsBlessedFacts(string name)
    {
        var v = ReplayCorpus.Check(Entry(name), Dir, Db);
        Assert.False(v.Moved, v.Report() + $"\n  intended? run {ReplayCorpus.ReblessCommand} and name the moved entries in the module report");
    }

    [Fact]
    public void TheCorpusCoversEveryMechanicGroupWithinItsSizeBudget()
    {
        var list = ReplayCorpus.ReadList(Dir);
        Assert.InRange(list.Count, 10, 12);
        Assert.Equal(list.Count, list.Select(e => e.Group).Distinct().Count());
        foreach (var e in list)
        {
            var log = new FileInfo(Path.Combine(Dir, e.Name + ReplayCorpus.LogExt));
            Assert.True(log.Exists, $"{e.Name}: no log");
            Assert.True(log.Length < 200 * 1024, $"{e.Name}: {log.Length} bytes, budget 200 KB");
        }
    }

    [Fact]
    public void ALogOfAnotherMathVersionAsksForAReblessInsteadOfCrashing()
    {
        var e = ReplayCorpus.ReadList(Dir)[0];
        var bytes = File.ReadAllBytes(Path.Combine(Dir, e.Name + ReplayCorpus.LogExt));
        var (info, payload) = SaveContainer.Decode(bytes, SaveFileKind.Replay);
        info.MathVersion += 1;
        var r = ReplayCorpus.Resim(e, SaveContainer.Encode(SaveFileKind.Replay, info, payload), Db);
        Assert.Null(r.Facts);
        Assert.Contains("math version", r.Error);
        Assert.Contains("rebless", r.Error);
    }

    [Fact]
    public void ADamagedLogAsksForAReblessInsteadOfCrashing()
    {
        var e = ReplayCorpus.ReadList(Dir)[0];
        var bytes = File.ReadAllBytes(Path.Combine(Dir, e.Name + ReplayCorpus.LogExt));
        bytes[^3] ^= 0x5A;
        var r = ReplayCorpus.Resim(e, bytes, Db);
        Assert.Null(r.Facts);
        Assert.Contains("rebless", r.Error);
        var v = new ReplayCorpus.Verdict(e, null, null, -1, 0, r.Error);
        Assert.True(v.Moved);
        Assert.Contains("REBLESS NEEDED", v.Report());
    }

    [Fact]
    public void AMovedFactIsNamedWithItsSystemAndNumbers()
    {
        var e = new ReplayCorpus.Entry("tank_skirmish", "land combat", 0);
        var text = File.ReadAllText(Path.Combine(Dir, e.Name + ReplayCorpus.FactsExt));
        var old = ReplayCorpus.Facts.Parse(text);
        Assert.Equal(text, old.ToText());
        var moved = ReplayCorpus.Facts.Parse(text
            .Replace("army1.killed " + old.Get("army1.killed"), "army1.killed 99")
            .Replace("part.units " + old.Get("part.units"), "part.units 0123456789ABCDEF")
            .Replace("hash " + old.Get("hash"), "hash FEDCBA9876543210"));
        var v = new ReplayCorpus.Verdict(e, old, moved, 120, 0, null);
        Assert.True(v.Moved);
        Assert.Equal(["units"], v.Systems);
        Assert.Equal([$"army1.killed {old.Get("army1.killed")} -> 99"], v.Changes);
        var report = v.Report();
        Assert.Contains("MOVED", report);
        Assert.Contains("tick 120", report);
        Assert.False(new ReplayCorpus.Verdict(e, old, ReplayCorpus.Facts.Parse(text), -1, 0, null).Moved);
        Assert.Throws<FormatException>(() => ReplayCorpus.Facts.Parse(text.Replace("version 1", "version 0")));
    }
}
