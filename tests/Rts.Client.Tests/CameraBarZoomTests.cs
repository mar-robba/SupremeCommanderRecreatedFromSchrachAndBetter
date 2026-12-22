using System.Numerics;

namespace Rts.Client.Tests;

/// <summary>(V11) BAR-style wheel zoom (owner, 2026-12-01): CameraZoomMath.BarBegin / BarEase / ClampTilt.
/// The camera is focus + back * distance with a fixed orientation; a ground point stays under the cursor
/// when the direction from the camera to it does not change.</summary>
public class CameraBarZoomTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3 Back = Vector3.Normalize(new Vector3(0, MathF.Sin(1.09f), MathF.Cos(1.09f)));

    private static Vector3 Cam(Vector3 focus, float dist) => focus + Back * dist;

    private static void Frames(ref Vector3 focus, ref float dist, float target, Vector3 tf, Vector3 anchor, ref bool active, int n)
    {
        for (int i = 0; i < n && active; i++)
        {
            CameraZoomMath.BarEase(ref focus, ref dist, target, tf, anchor, Dt, ref active);
            Assert.True(Vector3.Distance(focus, anchor + (tf - anchor) * (dist / target)) < 1e-3f);
        }
    }

    [Fact]
    public void WheelInStepsKeepTheGroundPointUnderTheCursor()
    {
        var focus = new Vector3(100, 0, 100);
        float dist = 200, target = 200;
        var point = new Vector3(160, 0, 130); // a ground point at the side of the screen
        var dir0 = Vector3.Normalize(point - Cam(focus, dist));
        bool active = false;
        for (int step = 0; step < 6; step++)
        {
            var tf = CameraZoomMath.BarBegin(focus, dist, ref target, point, 0.82f, 8f, 1000f);
            active = true;
            Frames(ref focus, ref dist, target, tf, point, ref active, 5); // steps arrive before the easing ends
            var dir = Vector3.Normalize(point - Cam(focus, dist));
            Assert.True(Vector3.Distance(dir, dir0) < 1e-4f, $"step {step}: {dir} vs {dir0}");
        }
        var tfEnd = focus; // finish the last step
        Assert.True(dist > target);
        for (int i = 0; i < 200 && active; i++)
            CameraZoomMath.BarEase(ref focus, ref dist, target, CameraZoomMath.BarBegin(focus, dist, ref target, point, 1f, 8f, 1000f), point, Dt, ref active);
        Assert.False(active);
        Assert.True(Vector3.Distance(Vector3.Normalize(point - Cam(focus, dist)), dir0) < 1e-4f);
        Assert.Equal(200 * MathF.Pow(0.82f, 6), dist, 0.05f);
        Assert.True(Vector3.Distance(focus, point) < Vector3.Distance(tfEnd, point) + 1e-3f);
    }

    [Fact]
    public void WheelOutKeepsTheCentreAndStopsAtMaxDistance()
    {
        var focus = new Vector3(100, 5, 100);
        float dist = 300, target = 300;
        bool active = false;
        for (int step = 0; step < 20; step++)
        {
            var tf = CameraZoomMath.BarBegin(focus, dist, ref target, focus, 1f / 0.82f, 8f, 640f);
            active = true;
            Frames(ref focus, ref dist, target, tf, focus, ref active, 8);
            Assert.Equal(new Vector3(100, 5, 100), focus);
        }
        Frames(ref focus, ref dist, target, focus, focus, ref active, 300);
        Assert.Equal(640f, target);
        Assert.Equal(640f, dist);
        Assert.False(active);
    }

    [Fact]
    public void WheelInStopsCleanlyAtMinDistance()
    {
        var focus = new Vector3(50, 0, 50);
        float dist = 10, target = 10;
        var point = new Vector3(60, 0, 52);
        var tf = CameraZoomMath.BarBegin(focus, dist, ref target, point, 0.5f, 8f, 1000f);
        Assert.Equal(8f, target);
        Assert.Equal(point + (focus - point) * 0.8f, tf);
        // Already at the minimum: a further step moves nothing.
        focus = tf; dist = 8f;
        var tf2 = CameraZoomMath.BarBegin(focus, dist, ref target, point, 0.5f, 8f, 1000f);
        Assert.Equal(focus, tf2);
    }

    [Fact]
    public void TiltIsClampedFromNearGroundToTopDown()
    {
        Assert.Equal(CameraZoomMath.MinTilt, CameraZoomMath.ClampTilt(-1f));
        Assert.Equal(CameraZoomMath.MaxTilt, CameraZoomMath.ClampTilt(2f));
        Assert.Equal(1.0f, CameraZoomMath.ClampTilt(1.0f));
        Assert.Equal(5f, CameraZoomMath.MinTilt * 180f / MathF.PI, 0.01f);
        Assert.Equal(89f, CameraZoomMath.MaxTilt * 180f / MathF.PI, 0.01f);
        float t = CameraZoomMath.DefaultTilt;
        for (int i = 0; i < 40; i++) t = CameraZoomMath.ClampTilt(t - CameraZoomMath.TiltStep);
        Assert.Equal(CameraZoomMath.MinTilt, t);
    }

    /// <summary>(Owner session 2026-12-01) Free look, Supreme Commander's Space + mouse (here W): right rotates as
    /// Alt + middle drag, up lowers the camera to ground level, down to top-down, clamped; without tilt (Recentre /
    /// KeepUnderCursor) it only rotates.</summary>
    [Fact]
    public void FreeLookRotatesAndTiltsDownToGroundLevel()
    {
        float yaw = 1f, tilt = CameraZoomMath.DefaultTilt;
        CameraZoomMath.FreeLook(ref yaw, ref tilt, new System.Numerics.Vector2(100, 0), tilt: true);
        Assert.Equal(1f + 100 * CameraZoomMath.FreeLookYawPerPixel, yaw, 1e-5f);
        Assert.Equal(CameraZoomMath.DefaultTilt, tilt, 1e-6f);

        CameraZoomMath.FreeLook(ref yaw, ref tilt, new System.Numerics.Vector2(0, -40), tilt: true); // mouse up
        Assert.True(tilt < CameraZoomMath.DefaultTilt);
        for (int i = 0; i < 50; i++) CameraZoomMath.FreeLook(ref yaw, ref tilt, new System.Numerics.Vector2(0, -40), tilt: true);
        Assert.Equal(CameraZoomMath.MinTilt, tilt); // ground level, no further
        for (int i = 0; i < 100; i++) CameraZoomMath.FreeLook(ref yaw, ref tilt, new System.Numerics.Vector2(0, 40), tilt: true);
        Assert.Equal(CameraZoomMath.MaxTilt, tilt); // top-down

        float y2 = 0f, t2 = 0.8f;
        CameraZoomMath.FreeLook(ref y2, ref t2, new System.Numerics.Vector2(-50, -300), tilt: false);
        Assert.Equal(-50 * CameraZoomMath.FreeLookYawPerPixel, y2, 1e-5f);
        Assert.Equal(0.8f, t2);

        Assert.False(CameraZoomMath.NearEdge(new(640, 360), 1280, 720));
        Assert.True(CameraZoomMath.NearEdge(new(10, 360), 1280, 720));
        Assert.True(CameraZoomMath.NearEdge(new(640, 700), 1280, 720));
    }

    /// <summary>(Owner session 2026-12-17) Extreme close-up: the wheel zooms down to 0.2 u and eases there without a
    /// snap; the near plane and the ground clearance shrink with the distance and stay as before from 2.5 / 8 u up.</summary>
    [Fact]
    public void WheelZoomsDownToTheExtremeCloseUp()
    {
        var focus = new Vector3(50, 0, 50);
        float dist = 80, target = 80;
        bool active = false;
        for (int step = 0; step < 60; step++)
        {
            var tf = CameraZoomMath.BarBegin(focus, dist, ref target, focus, 0.82f, CameraZoomMath.MinZoomDistance, 1000f);
            active = true;
            Frames(ref focus, ref dist, target, tf, focus, ref active, 400);
        }
        Assert.Equal(CameraZoomMath.MinZoomDistance, target);
        Assert.Equal(CameraZoomMath.MinZoomDistance, dist);
        Assert.False(active);
        // The arrival snap is relative under 1 u: 0.005 short of 0.2 has not arrived, 0.001 has.
        Assert.False(CameraZoomMath.Arrived(0.205f, 0.2f));
        Assert.True(CameraZoomMath.Arrived(0.201f, 0.2f));
        Assert.True(CameraZoomMath.Arrived(80.009f, 80f));

        Assert.Equal(CameraZoomMath.DefaultNear, CameraZoomMath.NearPlane(2.5f));
        Assert.Equal(CameraZoomMath.DefaultNear, CameraZoomMath.NearPlane(500f));
        Assert.True(CameraZoomMath.NearPlane(CameraZoomMath.MinZoomDistance) <= CameraZoomMath.MinZoomDistance * 0.2f + 1e-6f);
        Assert.Equal(2f, CameraZoomMath.GroundClearance(8f));
        Assert.Equal(2f, CameraZoomMath.GroundClearance(300f));
        float c = CameraZoomMath.GroundClearance(CameraZoomMath.MinZoomDistance);
        Assert.True(c < CameraZoomMath.MinZoomDistance && c > CameraZoomMath.NearPlane(CameraZoomMath.MinZoomDistance));
    }
}
