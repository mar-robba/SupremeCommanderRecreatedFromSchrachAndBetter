using System.Numerics;
using System.Runtime.CompilerServices;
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

/// <summary>Sun and sky as shaders read them (sun.glsl). The number of the shadow map is not here: a pass asks for it, and pushes it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Sun
{
    /// <summary>From the camera, not from the map.</summary>
    public Matrix4x4 ToShadow;

    /// <summary>The fourth numbers belong to the shadow map: a texel in map units, and 1 / the map units of its depth.</summary>
    public Vector4 Direction, Color;
    public SkyBands Sky;
}

/// <summary>The light of the sky by direction: SH9, irradiance / pi, in the order of SkyLight.ToIrradiance.</summary>
[InlineArray(9)]
public struct SkyBands
{
    Vector4 _first;

    /// <summary>The plain sky of two colors: <paramref name="ground"/> from below, <paramref name="sky"/> from above.</summary>
    public static SkyBands Hemisphere(Vector3 sky, Vector3 ground)
    {
        var bands = new SkyBands();
        bands[0] = new Vector4((sky + ground) / 2 / 0.282095f, 0);
        bands[1] = new Vector4((sky - ground) / 2 / 0.488603f, 0);
        return bands;
    }
}

/// <summary>Haze and fog of war as shaders read them (fog.glsl).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Fog
{
    public Vector3 HazeColor;
    public float HazeFrom, HazeTo, Part;
    public Vector2 GridsPerUnit;
    public uint Before, Now, Smoothing, Unused;
}

/// <summary>Sky, clouds and the light on the sea bed as shaders read them (sky.glsl).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Sky
{
    public Vector3 Horizon;
    public float DiscFrom;
    public Vector3 Top;
    public float DiscGain;
    public Vector3 Abyss;
    public float CloudsFrom;
    public Vector3 CloudThin;
    public float CloudHeight;
    public Vector3 CloudThick;
    public float Shade;
    public Vector2 Drift0, Drift1, ToCloud;
    public uint Noise, Repeating;
    public float Caustics, Time;
    public Vector2 Unused;
}

/// <summary>The grid of the foam that ships leave (wake.glsl).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct WakeGrid
{
    public float CellsPerUnit;
    public int Across, Down;
    public float Time, Life, LogFloor;
}

/// <summary>A point light on the map (lights.glsl), its color times its intensity.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct LightRow(Vector4 PlaceAndRadius, Vector4 Color);

/// <summary>The grid of point lights as shaders read it: one block, so that a pass declares one buffer. 41 KB: pass it by reference.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Lights
{
    public const int MaxLights = 256, CellsPerSide = 32, PerCell = 8;

    public Vector2 Corner, CellsPerUnit;
    public LightRows Rows;

    /// <summary>What LightGrid.Bin writes.</summary>
    public LightCells Cells;
}

[InlineArray(Lights.MaxLights)]
public struct LightRows { LightRow _first; }

[InlineArray(Lights.CellsPerSide * Lights.CellsPerSide * Lights.PerCell)]
public struct LightCells { float _first; }
