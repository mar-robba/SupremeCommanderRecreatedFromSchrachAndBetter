using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>Which part of the ground the sun's shadow map covers, and the matrix into it. Pure arithmetic (SunShadowTests).</summary>
public static class SunShadowFit
{
    /// <summary>Map units from the depth 0 of the map to 1, the square in the middle.</summary>
    public const float Range = 650;

    /// <summary>The square of ground that the camera sees around its focus: its middle, and half its side. Both paths use it.</summary>
    public static (Vector3 Middle, float Half) LitSquare(FrameView view, Vector3 focus, float cameraDistance)
    {
        float reach = cameraDistance * 2.2f + 20f;
        Span<Vector3> points = stackalloc Vector3[5];
        view.CornerRays(points);
        points[4] = focus;
        for (int i = 0; i < 4; i++)
        {
            Vector3 ray = points[i];
            float along = ray.Y < -1e-3f ? (focus.Y - view.CamPos.Y) / ray.Y : float.MaxValue;
            Vector3 away = view.CamPos + ray * MathF.Min(along, reach * 2) - focus;
            away.Y = 0;
            if (away.Length() > reach) away = Vector3.Normalize(away) * reach;
            points[i] = focus + away;
        }
        Vector3 middle = Vector3.Zero;
        foreach (Vector3 p in points) middle += p;
        middle /= points.Length;
        float half = 0;
        foreach (Vector3 p in points) half = MathF.Max(half, Vector3.Distance(p, middle));
        // In steps, so that the shadows do not shimmer while the camera zooms.
        return (middle, MathF.Ceiling(MathF.Min(half + 6f, 260f) / 8f) * 8f);
    }

    /// <summary>From a place as the camera sees it (view.glsl, FromCamera) into the map: x and y from -1 to 1 (y down, as in a picture: fronts stay
    /// fronts), depth 1 at the sun's side. The
    /// texels lie still on the ground while the camera moves: its place is summed in double, on an 81 km map a float would make them tremble.</summary>
    /// <param name="offset">From the focus to the camera, as in ShaderData.View.</param>
    public static Matrix4x4 ToShadow(Vector3 focus, Vector3 offset, Vector3 middle, float half, Vector3 toSun, int side)
    {
        Vector3 x = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toSun)), y = Vector3.Cross(x, toSun);
        double texel = 2.0 * half / side;
        double Along(Vector3 axis, Vector3 a) => (double)axis.X * a.X + (double)axis.Y * a.Y + (double)axis.Z * a.Z;
        float Moved(Vector3 axis) => (float)((Along(axis, focus) + Along(axis, offset) - Math.Round(Along(axis, middle) / texel) * texel) / half);
        float depth = (float)(0.5 + (Along(toSun, focus) + Along(toSun, offset) - Along(toSun, middle)) / Range);
        return new Matrix4x4(
            x.X / half, y.X / half, toSun.X / Range, 0,
            x.Y / half, y.Y / half, toSun.Y / Range, 0,
            x.Z / half, y.Z / half, toSun.Z / Range, 0,
            Moved(x), Moved(y), depth, 1);
    }
}
