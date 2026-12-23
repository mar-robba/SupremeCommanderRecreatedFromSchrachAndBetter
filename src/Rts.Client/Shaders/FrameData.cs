using System.Numerics;
using System.Runtime.InteropServices;

namespace Rts.Client.ShaderData;

/// <summary>
/// The camera as shaders read it (view.glsl). It travels as focus and offset: its own place in one float32 would be almost a
/// pixel off at the closest zoom of an 81 km map (docs/roadmap2/track-R-render-core.md section 5).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct View
{
    public Matrix4x4 ToScreen;
    public Vector3 Focus;
    public float Part;
    public Vector3 Offset;
    public float Unused;

    /// <param name="offset">From the focus to the camera, which looks at the focus.</param>
    /// <param name="fovY">Radians. There is no far plane: with depth reversed it would gain nothing.</param>
    /// <param name="part">Of the tick now running, 0 to 1.</param>
    public static View Of(Vector3 focus, Vector3 offset, Vector3 up, float fovY, float aspect, float near, float part)
    {
        float scale = 1 / MathF.Tan(fovY / 2);
        var project = new Matrix4x4(scale / aspect, 0, 0, 0, 0, -scale, 0, 0, 0, 0, 0, -1, 0, 0, near, 0);
        return new View { ToScreen = Matrix4x4.CreateLookAt(Vector3.Zero, -offset, up) * project, Focus = focus, Part = part, Offset = offset };
    }

    public readonly Vector3 FromCamera(Vector3 onMap) => (onMap - Focus) - Offset;
}
