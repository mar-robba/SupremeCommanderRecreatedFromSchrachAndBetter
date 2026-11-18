using Rts.Sim.Scenario;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(A2) Scenario players (docs/architecture/scenario.md): every file of <c>data/scenarios</c> runs green
/// headless (expectations, invariants, replay), and the parser reports bad lines with <c>path:line:</c>.</summary>
public class ScenarioTests
{
    public static TheoryData<string> Library()
    {
        var d = new TheoryData<string>();
        foreach (var f in ScenarioFile.LibraryFiles()) d.Add(Path.GetFileNameWithoutExtension(f));
        return d;
    }

    [Theory]
    [MemberData(nameof(Library))]
    [Trait("Category", "slow")] // ~1-3 s per file: not in check.py fast
    public void LibraryScenarioPasses(string name)
    {
        var f = ScenarioFile.Load(name, TestUtil.Db);
        var r = ScenarioRunner.Run(f, TestUtil.Db);
        Assert.True(r.Ok, string.Join("\n", r.Failures));
        Assert.Equal(r.Total, r.Passed);
        Assert.Equal(f.Ticks, r.Ticks);
    }

    [Fact]
    public void LibraryHasAtLeastFourteenScenarios() => Assert.True(ScenarioFile.LibraryFiles().Length >= 14, $"{ScenarioFile.LibraryFiles().Length} files");

    private const string Header = "map: 256\nseed: 1\narmies: 2\nfactions: uef,cybran\n";

    private static ScenarioFile P(string body) => ScenarioFile.Parse(Header + body, "t.txt", TestUtil.Db);

    private static string ErrorOf(string body) => Assert.Throws<ScenarioParseException>(() => P(body)).Message;

    [Fact]
    public void ParsesTimedLinesExpectationsAndSeconds()
    {
        var f = P("at 30s: order army1 sel=uef:tank_t1 attack-move 140,128\nat 5: spawn uef:tank_t1 3 army1 at 100,128\n" +
                  "expect by 600: dead army2 commander\nexpect coverage TeleportJump >= 1\nexpect resources army1 mass >= 0\n" +
                  "expect no unit of army1 outside map\nexpect invariants\n");
        Assert.Equal(2, f.Lines.Count);
        Assert.Equal(300, f.Lines[0].Tick);
        Assert.Equal(ScenarioVerb.Order, f.Lines[0].Step.Verb);
        Assert.Equal(Orders.OrderType.AttackMove, f.Lines[0].Step.Order);
        Assert.IsType<SpawnAction>(f.Lines[1].Step.Console);
        Assert.Equal(5, f.Expectations.Count);
        Assert.Equal(ExpectWhen.By, f.Expectations[0].When);
        Assert.Equal(600, f.Expectations[0].Tick);
        Assert.Equal(SelectKind.Commander, f.Expectations[0].Sel!.Kind);
        Assert.Equal("event:TeleportJump", f.Expectations[1].Key);
        Assert.Equal(ExpectKind.InsideMap, f.Expectations[3].Kind);
        Assert.Equal(0, f.Expectations[3].Army);
        Assert.Equal(ExpectKind.Invariants, f.Expectations[4].Kind);
        Assert.Equal(610, f.Ticks); // the last tick + 10
        Assert.Equal("cybran", f.FactionOf(1, TestUtil.Db));
    }

    [Fact]
    public void SelectorsBindToRolesOfTheArmysFaction()
    {
        var f = P("at 1: order army2 sel=tank_t1 n=2 near=100,128,30 move 10,10\nexpect invariants\n");
        var s = f.Lines[0].Step.Sel!;
        Assert.Equal(SelectKind.Blueprints, s.Kind);
        Assert.Equal(TestUtil.Db.Factions.RoleBlueprint("cybran", "tank_t1"), s.Blueprints[0]);
        Assert.Equal(2, s.Max);
        Assert.Equal(30f, s.Radius);
    }

    [Theory]
    [InlineData("at 5: order army1 sel=tank_t1 fly 1,1\nexpect invariants\n", 5, "order: unknown type")]
    [InlineData("expect invariants\nat x: stop army1\n", 6, "bad tick")]
    [InlineData("at 5: spawn nosuchunit 3 army1 at 1,1\nexpect invariants\n", 5, "")]
    [InlineData("at 5: spawn uef:tank_t1 3 army1\nexpect invariants\n", 5, "needs a position")]
    [InlineData("at 5: wait 30\nexpect invariants\n", 5, "wait")]
    [InlineData("expect coverage NoSuchKey\n", 5, "unknown coverage key")]
    [InlineData("expect dead army9 commander\n", 5, "")]
    [InlineData("at 2: stop army1\nseed: 4\nexpect invariants\n", 6, "header line after the body")]
    public void BadLinesReportFileAndLine(string body, int line, string what)
    {
        string m = ErrorOf(body);
        Assert.StartsWith($"t.txt:{line}:", m);
        Assert.Contains(what, m);
    }

    [Fact]
    public void AScenarioNeedsAnExpectation() => Assert.StartsWith("t.txt:1:", ErrorOf("at 1: stop army1\n"));

    [Fact]
    public void RunIsDeterministicAndStopsAtATick()
    {
        var f = ScenarioFile.Load("tank_skirmish", TestUtil.Db);
        var a = ScenarioRunner.Run(f, TestUtil.Db, stopAt: 40, checkReplay: false);
        var b = ScenarioRunner.Run(f, TestUtil.Db, stopAt: 40, checkReplay: false);
        Assert.Equal(40, a.Ticks);
        Assert.Equal(a.Hash, b.Hash);
        Assert.True(a.Ok, string.Join("\n", a.Failures));
    }

    [Fact]
    public void AFailedExpectationIsReportedWithItsLine()
    {
        var f = P("at 0: spawn uef:tank_t1 2 army1 at 100,128\nexpect by 20: count army1 tank_t1 >= 5\n");
        var r = ScenarioRunner.Run(f, TestUtil.Db, checkReplay: false);
        Assert.False(r.Ok);
        Assert.Equal(0, r.Passed);
        Assert.StartsWith("t.txt:6: expect count army1 tank_t1 >= 5: 2 at tick 20", r.Failures[0]);
    }
}
