using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Rts.Client.ShaderData;

/// <summary>A layer of the detail atlas. The shader's twin: unit-materials.glsl.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SkinLayer
{
    /// <summary>Its number in the table; 0 = there is none.</summary>
    public uint Texture;

    /// <summary>What its alpha says: 0 nothing, 1 wear, 2 light, 3 where a decal is (<c>DetailLayers.Mode</c>).</summary>
    public float Mode;

    /// <summary>How deep its pattern is (<c>DetailLayers.BumpDepth</c>); 1 when its panels have rivets.</summary>
    public float Bump, Rivet;
}

/// <summary>What all units share of their materials (<c>UnitSkins</c>). The shader's twin: unit-materials.glsl.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MaterialBlock
{
    public const int MaxLayers = 32, Classes = 12;

    [InlineArray(MaxLayers)]
    public struct LayerRows { SkinLayer _first; }

    [InlineArray(Classes)]
    public struct SurfaceRows { Vector4 _first; }

    /// <summary>The sampler of the layers, and the textures of worn paint and of dirt that every surface shares (0 = none).</summary>
    public uint Smoothing, Wear, Grime;

    /// <summary>What a slope of 1 in the textures of the layers is: the pattern's whole height for each repeat (<c>UnitSkins</c>).</summary>
    public float Steepest;
    public LayerRows Layers;

    /// <summary>x rough, y metal, by style and kind (<c>UnitMaterials.Surface</c>).</summary>
    public SurfaceRows Surfaces;
}
