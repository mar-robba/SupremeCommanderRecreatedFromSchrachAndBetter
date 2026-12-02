using System.Numerics;
using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V7) Ribbon trails (<see cref="RibbonRules"/>, <see cref="RibbonTrail"/>): contrails only high and fast,
/// segments fade and widen with age, the point ring follows the head, expires and restarts on a jump.</summary>
public class RibbonTests
{
    [Fact]
    public void ContrailsOnlyHighAndFast()
    {
        Assert.Equal(0f, RibbonRules.ContrailStrength(12f, 20f));      // gunship / transport height
        Assert.Equal(0f, RibbonRules.ContrailStrength(30f, 1f));       // hovering
        Assert.Equal(1f, RibbonRules.ContrailStrength(24f, 12f), 4);   // fighter at cruise
        float mid = RibbonRules.ContrailStrength(18f, 12f);
        Assert.InRange(mid, 0.1f, 0.9f);
        Assert.True(RibbonRules.ContrailStrength(19f, 12f) > mid);
    }

    [Fact]
    public void SegmentsFadeAndWiden()
    {
        Assert.Equal(1f, RibbonRules.Fade(0f, 2f));
        Assert.Equal(0f, RibbonRules.Fade(2f, 2f));
        Assert.Equal(0f, RibbonRules.Fade(1f, 0f));
        Assert.True(RibbonRules.Fade(0.5f, 2f) > RibbonRules.Fade(1f, 2f));
        Assert.Equal(0.2f, RibbonRules.Width(0.2f, 0f, 2f), 5);
        Assert.Equal(0.7f, RibbonRules.Width(0.2f, 2f, 2f), 5);
        Assert.Equal(0.7f, RibbonRules.Width(0.2f, 9f, 2f), 5);
    }

    [Fact]
    public void HeadFollowsUntilSpacingThenAppends()
    {
        var t = new RibbonTrail();
        t.Push(new Vector3(0, 0, 0), 0f, 2f);
        t.Push(new Vector3(0.5f, 0, 0), 0.1f, 2f);
        Assert.Equal(2, t.Count);
        t.Push(new Vector3(1f, 0, 0), 0.2f, 2f); // within spacing of point 0: the head moves
        Assert.Equal(2, t.Count);
        Assert.Equal(new Vector3(1f, 0, 0), t.Point(1));
        Assert.Equal(0.2f, t.Time(1));
        t.Push(new Vector3(2.5f, 0, 0), 0.3f, 2f); // past the spacing: a new point
        Assert.Equal(3, t.Count);
        Assert.Equal(new Vector3(0, 0, 0), t.Point(0));
    }

    [Fact]
    public void RingKeepsTheNewestAndExpiresTheOldest()
    {
        var t = new RibbonTrail();
        for (int i = 0; i < RibbonTrail.Capacity + 5; i++) t.Push(new Vector3(i * 3f, 0, 0), i * 0.1f, 1f);
        Assert.Equal(RibbonTrail.Capacity, t.Count);
        Assert.Equal((RibbonTrail.Capacity + 4) * 3f, t.Point(t.Count - 1).X);
        Assert.Equal(5 * 3f, t.Point(0).X);
        float now = (RibbonTrail.Capacity + 4) * 0.1f;
        t.Expire(now, 1.05f); // keeps points at most 1.05 s old: the last 11
        Assert.Equal(11, t.Count);
        t.Expire(now + 5f, 1f);
        Assert.Equal(0, t.Count);
    }

    [Fact]
    public void AJumpRestartsTheRibbon()
    {
        var t = new RibbonTrail();
        t.Push(Vector3.Zero, 0f, 1f);
        t.Push(new Vector3(5, 0, 0), 0.1f, 1f);
        t.Push(new Vector3(500, 0, 0), 0.2f, 1f);
        Assert.Equal(1, t.Count);
        Assert.Equal(new Vector3(500, 0, 0), t.Point(0));
    }
}
