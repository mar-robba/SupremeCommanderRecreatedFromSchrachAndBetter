using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G1) The stage's camera: a direction and the bounds to fill the picture with, whatever their size.</summary>
public readonly record struct StageCamera(Vector3 Eye, Vector3 Target, float Fov, float Aspect, float Near, float Far)
{
    public const float FovDegrees = 30, Margin = 0.88f, FrontDegrees = 38, UpDegrees = 20;

    /// <summary>The unit vector from the model toward the eye: <paramref name="turn"/> degrees from its front (+z) toward its left (+x).</summary>
    public static Vector3 Toward(float turn = FrontDegrees, float up = UpDegrees)
    {
        var (st, ct) = MathF.SinCos(turn * MathF.PI / 180);
        var (su, cu) = MathF.SinCos(up * MathF.PI / 180);
        return new Vector3(st * cu, su, ct * cu);
    }

    /// <summary>As near as it can be with every corner of the box inside <see cref="Margin"/> of the picture; <paramref name="zoom"/> = times that distance.</summary>
    public static StageCamera Fit(Vector3 lo, Vector3 hi, Vector3 toward, float aspect, float zoom = 1)
    {
        var mid = (lo + hi) / 2;
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toward));
        var up = Vector3.Cross(toward, right);
        float fov = FovDegrees * MathF.PI / 180, ty = MathF.Tan(fov / 2) * Margin, tx = ty * aspect, dist = 1e-3f;
        for (int c = 0; c < 8; c++)
        {
            var p = new Vector3((c & 1) == 0 ? lo.X : hi.X, (c & 2) == 0 ? lo.Y : hi.Y, (c & 4) == 0 ? lo.Z : hi.Z) - mid;
            dist = MathF.Max(dist, Vector3.Dot(p, toward) + MathF.Max(MathF.Abs(Vector3.Dot(p, right)) / tx, MathF.Abs(Vector3.Dot(p, up)) / ty));
        }
        dist *= zoom;
        return new StageCamera(mid + toward * dist, mid, fov, aspect, dist * 0.02f, dist * 40);
    }

    /// <summary>View × projection, row vectors, OpenGL depth (−1..1).</summary>
    public Matrix4x4 ViewProjection
    {
        get
        {
            float f = 1 / MathF.Tan(Fov / 2);
            var p = new Matrix4x4(f / Aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, (Far + Near) / (Near - Far), -1, 0, 0, 2 * Far * Near / (Near - Far), 0);
            return Matrix4x4.CreateLookAt(Eye, Target, Vector3.UnitY) * p;
        }
    }

    /// <summary>The grid's step in metres: 1, 2 or 5 × a power of ten, about a sixth of <paramref name="length"/>.</summary>
    public static float GridStep(float length)
    {
        float p = MathF.Pow(10, MathF.Floor(MathF.Log10(length / 6))), r = length / 6 / p;
        return p * (r < 1.5f ? 1 : r < 3.5f ? 2 : r < 7.5f ? 5 : 10);
    }
}
