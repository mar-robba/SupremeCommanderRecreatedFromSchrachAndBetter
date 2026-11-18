using System.Numerics;
using Rts.Client.Sandbox;
using Rts.Sim.Data;
using Xunit;
using Rts.Sim.Scenario;

namespace Rts.Client.Tests;

/// <summary>12c-1: the console commands <c>group</c>, <c>groups</c>, <c>panel &lt;tab&gt;</c> and group completion.</summary>
public class SandboxGroupConsoleTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, DataPaths.FactionDir);
    private static readonly ConsoleContext Ctx = new()
    {
        Db = Db, LocalArmy = 0, ArmyCount = 3,
        Groups = SandboxGroupFile.Parse(File.ReadAllText(SandboxGroupFile.DefaultPath)),
    };

    private static ConsoleAction? Ok(string line)
    {
        var r = SandboxConsoleParser.Parse(line, Ctx);
        Assert.Null(r.Error);
        return r.Action;
    }

    [Fact]
    public void GroupParsesEveryPart()
    {
        Assert.Equal(new GroupAction("t2_army", null, 0, null, false), Ok("group t2_army"));
        Assert.Equal(new GroupAction("t2_army", "cybran", 1, new Vector2(100, 120), true), Ok("group T2_ARMY cybran enemy at 100,120 mirror"));
        Assert.Equal(new GroupAction("eco_t1", "uef", 2, new Vector2(5, 6), false), Ok("g eco_t1 5,6 uef p3"));
        Assert.NotNull(SandboxConsoleParser.Parse("group nope", Ctx).Error);
        Assert.NotNull(SandboxConsoleParser.Parse("group", Ctx).Error);
        Assert.NotNull(SandboxConsoleParser.Parse("group t2_army banana", Ctx).Error);
    }

    [Fact]
    public void GroupsAndPanelTabs()
    {
        Assert.IsType<GroupsListAction>(Ok("groups"));
        Assert.Equal(new PanelAction(true, "groups"), Ok("panel groups"));
        Assert.Equal(new PanelAction(true, "units"), Ok("panel units"));
        Assert.Equal(new PanelAction(false), Ok("panel off"));
        Assert.Equal(new PanelAction(null), Ok("panel"));
    }

    [Fact]
    public void GroupIdsComplete()
    {
        Assert.Equal("group exp_assault_army ", SandboxConsoleParser.Complete("group exp_a", Ctx));
        Assert.Equal("group eco_t", SandboxConsoleParser.Complete("group ec", Ctx));
        Assert.Contains(SandboxConsoleParser.HelpLines, h => h.StartsWith("group <id>"));
    }
}
