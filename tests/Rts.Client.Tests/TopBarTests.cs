using Rts.Client.UI;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>(I1) Pure parts of the top bar, players strip, control-group bar, avatars and stall panel.</summary>
public class TopBarTests
{
    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(9, "00:00")]
    [InlineData(10, "00:01")]
    [InlineData(599, "00:59")]
    [InlineData(600, "01:00")]
    [InlineData(35990, "59:59")]
    [InlineData(36000, "1:00:00")]
    [InlineData(36000 + 6010, "1:10:01")]
    [InlineData(10 * 3600 * 12 + 50, "12:00:05")]
    [InlineData(-5, "00:00")]
    public void ClockIsMinutesSecondsThenHours(int tick, string expected) => Assert.Equal(expected, TopBar.Clock(tick));

    [Theory]
    [InlineData(1f, "x1")]
    [InlineData(0.5f, "x0.5")]
    [InlineData(2f, "x2")]
    [InlineData(0.25f, "x0.25")]
    public void SpeedLabelIsInvariant(float speed, string expected) => Assert.Equal(expected, TopBar.SpeedLabel(speed));

    [Fact]
    public void MainTypeIsTheMostFrequentBlueprintTiesToTheLowerIndex()
    {
        var scratch = new Dictionary<int, int>();
        Assert.Equal(-1, ControlGroupBar.MainType([], scratch));
        Assert.Equal(7, ControlGroupBar.MainType([7], scratch));
        Assert.Equal(5, ControlGroupBar.MainType([3, 5, 5, 9], scratch));
        Assert.Equal(3, ControlGroupBar.MainType([5, 3], scratch));
        Assert.Equal(3, ControlGroupBar.MainType([3, 5, 5, 3], scratch));
        Assert.Equal(2, ControlGroupBar.MainType([9, 9, 2, 2, 4], scratch));
    }

    [Fact]
    public void ChipOfAnEmptyGroupIsNullOtherwiseCountAndMainType()
    {
        var scratch = new Dictionary<int, int>();
        Assert.Null(ControlGroupBar.ChipOf(4, [], scratch));
        Assert.Equal(new GroupChip(4, 3, 8), ControlGroupBar.ChipOf(4, [8, 1, 8], scratch));
        Assert.Equal(new GroupChip(0, 1, 2), ControlGroupBar.ChipOf(0, [2], scratch));
    }

    [Fact]
    public void ChipsFollowTheKeyboardOrderOneToNineThenZero() =>
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 0], ControlGroupBar.Order);

    [Fact]
    public void AvatarsArePackedCommanderThenEngineersThenFactories()
    {
        var dst = new List<AvatarSlot>();
        Avatars.Build(dst, HudHide.None, (10, 1), (3, 4), (6, 2));
        Assert.Equal([new AvatarSlot(AvatarKind.Commander, 1, 10), new AvatarSlot(AvatarKind.IdleEngineers, 4, 3),
            new AvatarSlot(AvatarKind.IdleFactories, 2, 6)], dst);
        // No idle engineer: the factories move up under the commander.
        Avatars.Build(dst, HudHide.None, (10, 1), (-1, 0), (6, 2));
        Assert.Equal([new AvatarSlot(AvatarKind.Commander, 1, 10), new AvatarSlot(AvatarKind.IdleFactories, 2, 6)], dst);
        // Dead commander: the idle squares start at the top.
        Avatars.Build(dst, HudHide.None, (-1, 0), (3, 4), (-1, 0));
        Assert.Equal([new AvatarSlot(AvatarKind.IdleEngineers, 4, 3)], dst);
    }

    [Fact]
    public void HiddenAvatarKindsTakeNoSquare()
    {
        var dst = new List<AvatarSlot>();
        Avatars.Build(dst, HudHide.Commander, (10, 1), (3, 4), (6, 2));
        Assert.Equal([AvatarKind.IdleEngineers, AvatarKind.IdleFactories], dst.Select(a => a.Kind));
        Avatars.Build(dst, HudHide.Idle, (10, 1), (3, 4), (6, 2));
        Assert.Equal([AvatarKind.Commander], dst.Select(a => a.Kind));
        Avatars.Build(dst, HudHide.Idle | HudHide.Commander, (10, 1), (3, 4), (6, 2));
        Assert.Empty(dst);
        // The layout gives the column one square per shown kind (at most three).
        Assert.Equal(3, UiLayout.AvatarCount(HudHide.None));
        Assert.Equal(1, UiLayout.AvatarCount(HudHide.Idle));
        Assert.Equal(0, UiLayout.AvatarCount(HudHide.Idle | HudHide.Commander));
    }

    [Fact]
    public void CommanderFlashFadesOutAndHealthColourSteps()
    {
        Assert.Equal(0, Avatars.FlashAlpha(-0.1));
        Assert.True(Avatars.FlashAlpha(0) > 0.9f);
        Assert.True(Avatars.FlashAlpha(Avatars.FlashSeconds * 0.9) < Avatars.FlashAlpha(0));
        Assert.Equal(0, Avatars.FlashAlpha(Avatars.FlashSeconds));
        Assert.Equal(Ui.Good, Avatars.HealthColor(1f));
        Assert.Equal(Ui.Warn, Avatars.HealthColor(0.5f));
        Assert.Equal(Ui.Bad, Avatars.HealthColor(0.2f));
    }

    private static ArmyView Army(int index, int team, int score, int units, bool defeated = false, string name = "") =>
        new() { Index = index, Team = team, Score = score, UnitCount = units, Defeated = defeated, Name = name };

    [Fact]
    public void PlayerRowsPutMyTeamFirstThenTeamsLivingBeforeDefeatedByScore()
    {
        ArmyView[] armies = [Army(0, 2, 500, 40, name: "Blue"), Army(1, 1, 900, 30), Army(2, 2, 700, 20), Army(3, 1, 100, 0, defeated: true), Army(4, 1, 300, 10)];
        var rows = TopBarPlayers.BuildRows(armies, local: 3, seeAll: false);
        Assert.Equal([1, 4, 3, 2, 0], rows.Select(r => r.Army)); // my team 1 first (score order, defeated last), then team 2
        Assert.Equal("Blue", rows[4].Name);
        Assert.Equal("Player 3", rows[3].Name);
        Assert.True(rows[2].Self && rows[2].Defeated);
        Assert.True(rows[0].Ally && !rows[0].Self);
        Assert.All(rows, r => Assert.True(r.TeamShared));
        // Unit counts: mine and my allies', enemies hidden; scores for everybody.
        Assert.Equal([30, 10, 0, -1, -1], rows.Select(r => r.Units));
        Assert.Equal([900, 300, 100, 700, 500], rows.Select(r => r.Score));
    }

    [Fact]
    public void ObserversAndReplaysSeeEveryArmy()
    {
        ArmyView[] armies = [Army(0, 1, 50, 5), Army(1, 2, 80, 7), Army(2, 3, 80, 9)];
        var rows = TopBarPlayers.BuildRows(armies, local: -1, seeAll: true);
        Assert.Equal([0, 1, 2], rows.Select(r => r.Army)); // by team number, nobody is "me"
        Assert.Equal([5, 7, 9], rows.Select(r => r.Units));
        Assert.DoesNotContain(rows, r => r.Self || r.Ally || r.TeamShared); // free-for-all: no team tags
        Assert.True(TopBarPlayers.HeightFor(3, collapsed: true) < TopBarPlayers.HeightFor(3, collapsed: false));
    }

    [Fact]
    public void StallRowsAreTheCategoriesWithDemandLargestFirstWithTheirShare()
    {
        var b = new EconBreakdown();
        b.MassByCategory[(int)EconCategory.Engineers] = 6;
        b.MassByCategory[(int)EconCategory.Factories] = 12;
        b.MassByCategory[(int)EconCategory.Shields] = 6;
        b.EnergyByCategory[(int)EconCategory.Intel] = 20;
        var rows = new List<StallRow>();
        StallPanel.Rows(rows, b, mass: true);
        Assert.Equal([EconCategory.Factories, EconCategory.Engineers, EconCategory.Shields], rows.Select(r => r.Category)); // ties in enum order
        Assert.Equal(0.5f, rows[0].Share, 3);
        Assert.Equal(0.25f, rows[2].Share, 3);
        StallPanel.Rows(rows, b, mass: false);
        Assert.Equal([new StallRow(EconCategory.Intel, 20, 1)], rows);
        StallPanel.Rows(rows, null, mass: true); // no breakdown (not the local army's): the totals only
        Assert.Empty(rows);
    }

    [Fact]
    public void ObjectiveLineSaysWhatWinsThenTheOptions()
    {
        var o = new Rts.Sim.GameOptions();
        string line = TopBar.ObjectiveLine(o);
        Assert.StartsWith("Objective: destroy every enemy commander", line);
        Assert.EndsWith($"({o.Describe()})", line);
        Assert.Contains("every enemy unit", TopBar.ObjectiveLine(new Rts.Sim.GameOptions { Victory = Rts.Sim.VictoryCondition.Annihilation }));
    }
}
