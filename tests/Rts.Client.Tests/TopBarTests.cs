using Rts.Client.UI;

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
}
