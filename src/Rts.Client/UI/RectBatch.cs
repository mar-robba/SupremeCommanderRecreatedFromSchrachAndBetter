using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Client.Rendering;

namespace Rts.Client.UI;

/// <summary>
/// (I3) Axis-aligned screen rectangles of one 2D overlay pass, gathered in a managed <see cref="QuadBatch"/> and drawn
/// with one <c>DrawMesh</c> (raylib's default shader, white texel × vertex colour): a native call per pass instead of a
/// <c>DrawRectangle</c> (or four rlgl vertex calls) per rectangle; 500 selected units = 4000 bracket arms and 1500 bar
/// pieces. Usage: <see cref="Begin"/>, any number of <see cref="Rect"/>, <see cref="End"/>; draw order inside one pass
/// is the order of the calls. Created lazily on the render thread.
/// </summary>
public static unsafe class RectBatch
{
    private static QuadBatch? _batch;
    private static readonly Vector4 WhiteUv = new(0, 0, 1, 1);

    public static void Begin()
    {
        if (Gfx.Vulkan) return; // (VK4 b) fills this
        _batch ??= new QuadBatch(new Shader { Id = Rlgl.GetShaderIdDefault(), Locs = Rlgl.GetShaderLocsDefault() });
        _batch.Begin();
    }

    /// <summary>A filled rectangle in window pixels.</summary>
    public static void Rect(float x, float y, float w, float h, Colour c)
    {
        if (w <= 0f || h <= 0f || c.A == 0 || Gfx.Vulkan) return;
        _batch!.Add(new Vector3(x, y, 0), new Vector3(x + w, y, 0), new Vector3(x + w, y + h, 0), new Vector3(x, y + h, 0), c, 0, 0, WhiteUv);
    }

    public static void End()
    {
        if (_batch == null || _batch.Count == 0) return;
        Rlgl.DrawRenderBatchActive(); // earlier rlgl 2D draws stay underneath
        Rlgl.DisableBackfaceCulling();
        _batch.Draw();
        Rlgl.EnableBackfaceCulling();
    }
}
