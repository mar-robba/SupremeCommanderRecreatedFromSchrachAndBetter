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
}
