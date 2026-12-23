using System.Numerics;
using Raylib_cs;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// Camera matrices of the current frame, frustum planes for culling and world-to-screen projection for icons/labels.
/// OpenGL captures them inside Draw3D.Begin / End from rlgl, so they always match raylib; Vulkan makes the same ones from the camera
/// (<see cref="Of"/>), and what its shaders read is <see cref="ShaderData.View"/>, not these.
/// Matrices are in System.Numerics row-vector convention (v * M); use <see cref="ViewProjGl"/> for shader uniforms.
/// </summary>
public sealed class FrameView
{
    public Matrix4x4 View, Proj, ViewProj, InvViewProj;
    /// <summary>Column-vector matrix ready for Rlgl.SetUniformMatrix / SetShaderValueMatrix.</summary>
    public Matrix4x4 ViewProjGl, InvViewProjGl;
    public Vector3 CamPos, CamRight, CamUp, CamForward;
    public float ScreenW, ScreenH;
    private readonly Vector4[] _planes = new Vector4[6];

    /// <summary>Last captured view (valid after the 3D pass; used by 2D passes such as icons).</summary>
    public static readonly FrameView Current = new();

    /// <summary>Call inside Draw3D.Begin / End.</summary>
    public static FrameView Capture()
    {
        var f = Current;
        // rlgl matrices are column-vector math matrices; transpose to row-vector.
        f.View = Matrix4x4.Transpose(Rlgl.GetMatrixModelview());
        f.Proj = Matrix4x4.Transpose(Rlgl.GetMatrixProjection());
        return f.Derive(GameWindow.Width(), GameWindow.Height());
    }

    /// <summary>(VK5) The same view from the camera itself, without raylib: once, at the start of a frame of Vulkan. Depth as OpenGL
    /// has it, -1 to 1: only the planes and the unprojection of today's code read it.</summary>
    public static FrameView Of(in Camera3 camera, float near, float far, float width, float height)
    {
        var f = Current;
        float scale = 1f / MathF.Tan(camera.FovY * MathF.PI / 360f);
        f.View = Matrix4x4.CreateLookAt(camera.Position, camera.Target, camera.Up);
        f.Proj = new Matrix4x4(scale * height / width, 0, 0, 0, 0, scale, 0, 0, 0, 0, -(far + near) / (far - near), -1, 0, 0, -2 * far * near / (far - near), 0);
        return f.Derive(width, height);
    }

    /// <summary>The direction, length 1, from the camera through a point of the screen: x and y from -1 to 1, y up. It needs no
    /// depth, so it also holds where the far plane is at infinity.</summary>
    public Vector3 Ray(float x, float y) => Vector3.Normalize(CamForward + CamRight * (x / Proj.M11) + CamUp * (y / Proj.M22));

    /// <summary>The rays through the four corners of the screen, into <paramref name="four"/>.</summary>
    public ReadOnlySpan<Vector3> CornerRays(Span<Vector3> four)
    {
        (four[0], four[1], four[2], four[3]) = (Ray(-1, -1), Ray(1, -1), Ray(1, 1), Ray(-1, 1));
        return four;
    }

    private FrameView Derive(float width, float height)
    {
        var f = this;
        f.ViewProj = f.View * f.Proj;
        Matrix4x4.Invert(f.ViewProj, out f.InvViewProj);
        f.ViewProjGl = Matrix4x4.Transpose(f.ViewProj);
        f.InvViewProjGl = Matrix4x4.Transpose(f.InvViewProj);
        Matrix4x4.Invert(f.View, out var inv);
        f.CamRight = Vector3.Normalize(new Vector3(inv.M11, inv.M12, inv.M13));
        f.CamUp = Vector3.Normalize(new Vector3(inv.M21, inv.M22, inv.M23));
        f.CamForward = -Vector3.Normalize(new Vector3(inv.M31, inv.M32, inv.M33));
        f.CamPos = new Vector3(inv.M41, inv.M42, inv.M43);
        f.ScreenW = width;
        f.ScreenH = height;

        var m = f.ViewProj;
        var c1 = new Vector4(m.M11, m.M21, m.M31, m.M41);
        var c2 = new Vector4(m.M12, m.M22, m.M32, m.M42);
        var c3 = new Vector4(m.M13, m.M23, m.M33, m.M43);
        var c4 = new Vector4(m.M14, m.M24, m.M34, m.M44);
        f._planes[0] = Norm(c4 + c1);
        f._planes[1] = Norm(c4 - c1);
        f._planes[2] = Norm(c4 + c2);
        f._planes[3] = Norm(c4 - c2);
        f._planes[4] = Norm(c4 + c3);
        f._planes[5] = Norm(c4 - c3);
        return f;
    }

    private static Vector4 Norm(Vector4 p)
    {
        float l = new Vector3(p.X, p.Y, p.Z).Length();
        return l > 0 ? p / l : p;
    }

    public bool SphereVisible(Vector3 c, float r)
    {
        for (int i = 0; i < 6; i++)
        {
            var p = _planes[i];
            if (p.X * c.X + p.Y * c.Y + p.Z * c.Z + p.W < -r) return false;
        }
        return true;
    }

    /// <summary>Projects a world point to screen pixels. False if behind the camera.</summary>
    public bool WorldToScreen(Vector3 p, out Vector2 s)
    {
        var c = Vector4.Transform(new Vector4(p, 1f), ViewProj);
        if (c.W <= 1e-4f) { s = default; return false; }
        float ix = c.X / c.W, iy = c.Y / c.W;
        s = new Vector2((ix * 0.5f + 0.5f) * ScreenW, (0.5f - iy * 0.5f) * ScreenH);
        return true;
    }
}
