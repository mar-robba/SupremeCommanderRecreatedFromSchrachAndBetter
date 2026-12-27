using System.Numerics;
using Rts.Client.Rendering.Scene;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// A list of the effects' quads, filled anew each frame: the door through which particles, projectiles, beams, ribbons and
/// decals reach the card. The rules of the effects write here and know nothing of what lies behind: <see cref="QuadBatch"/>
/// (OpenGL: four finished corners a quad) or <see cref="EffectRows"/> (Vulkan: one row a quad, the vertex shader makes the corners).
/// </summary>
public abstract class EffectQuads : IDisposable
{
    /// <summary>The list for the running path. <paramref name="addsLight"/> = the list is drawn as light added to the picture
    /// (glow, fire, beams), else it covers what lies behind it (smoke, decals).</summary>
    public static EffectQuads Make(bool addsLight) => Gfx.Vulkan ? new EffectRows(addsLight) : new QuadBatch(Shaders.Particle.Shader);

    public abstract int Count { get; }

    public abstract void Begin();

    /// <summary>Square facing the camera. <paramref name="right"/> and <paramref name="up"/> are always the camera's own
    /// (<see cref="FrameView.CamRight"/>, <see cref="FrameView.CamUp"/>): a row does not keep them, its shader has the camera.</summary>
    public abstract void Billboard(Vector3 c, float size, float rot, Vector3 right, Vector3 up, Colour col, float shape, float seed);

    /// <summary>Quad stretched along a world axis (v along the axis, head at +v), facing the camera at <paramref name="camPos"/>
    /// (always <see cref="FrameView.CamPos"/>).</summary>
    public abstract void Streak(Vector3 head, Vector3 dir, float length, float width, Vector3 camPos, Colour col, float shape, float seed);

    /// <summary>Horizontal (ground-aligned) quad.</summary>
    public abstract void Flat(Vector3 c, float size, float rot, Colour col, float shape, float seed);

    public abstract void Dispose();
}
