using System.Numerics;

namespace Rts.Client.Tests;

/// <summary>(V11) The wheel zoom recentres on the point under the cursor (owner, 2026-12-01): CameraZoomMath.</summary>
public class CameraZoomMathTests
{
    private const float Dt = 1f / 60f;

    private static void Frames(ref Vector2 focus, ref float dist, float target, ref Vector2? rec, int n)
    {
        for (int i = 0; i < n; i++) CameraZoomMath.Step(ref focus, ref dist, target, ref rec, Dt);
    }

    [Fact]
    public void WheelInStepsOnASidePointEndWithTheFocusOnIt()
    {
        var focus = new Vector2(100, 100);
        float dist = 200, target = 200;
        var point = new Vector2(160, 130); // a ground point at the side of the screen
        Vector2? rec = null;
        for (int step = 0; step < 5; step++)
        {
            target *= 0.82f;
            rec ??= point; // same spot: the target is kept
            Frames(ref focus, ref dist, target, ref rec, 6); // wheel steps arrive faster than the easing ends
        }
        Frames(ref focus, ref dist, target, ref rec, 120);
        Assert.True(Vector2.Distance(focus, point) < 0.05f, $"focus {focus}");
        Assert.True(dist < 200 * 0.4f);
        Assert.Null(rec);
    }

    [Fact]
    public void FocusAndDistanceEaseTogetherWithoutAJump()
    {
        var focus = Vector2.Zero;
        float dist = 100;
        Vector2? rec = new Vector2(50, 0);
        float lastX = 0;
        for (int i = 0; i < 30; i++)
        {
            CameraZoomMath.Step(ref focus, ref dist, 50, ref rec, Dt);
            Assert.True(focus.X - lastX < 10f); // no jump in one frame
            lastX = focus.X;
            float fracFocus = focus.X / 50f, fracDist = (100 - dist) / 50f;
            Assert.Equal(fracDist, fracFocus, 3);
        }
    }

    [Fact]
    public void WheelOutLeavesTheFocus()
    {
        var focus = new Vector2(100, 100);
        float dist = 50;
        Vector2? rec = null; // wheel out clears the recentre
        Frames(ref focus, ref dist, 50 / 0.82f, ref rec, 120);
        Assert.Equal(new Vector2(100, 100), focus);
        Assert.Equal(50 / 0.82f, dist, 3);
    }

    [Fact]
    public void APanDuringTheZoomCancelsTheRecentre()
    {
        var focus = new Vector2(100, 100);
        float dist = 200;
        Vector2? rec = new Vector2(200, 100);
        Frames(ref focus, ref dist, 100, ref rec, 5);
        rec = null; // what RtsCamera does on a pan (CancelRecentre)
        var after = focus;
        Frames(ref focus, ref dist, 100, ref rec, 120);
        Assert.Equal(after, focus);
        Assert.Equal(100, dist, 3);
    }
}
