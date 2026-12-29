using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Rts.Client.ShaderData;

/// <summary>
/// A bone at one tick, in model space (units.glsl): 32 bytes, a table for the previous tick and one for the current. A rotation and a
/// place, not a matrix: half the bytes, and the mix of two does not shrink the part (docs/roadmap2/track-R-render-core.md section 5).
/// Bones 0 (body) and 1 (turret) have no row: the unit row moves them. The rows of a unit that has any stand one behind the other for the bones
/// from <see cref="UnitVertex.FirstMoving"/> on (<see cref="UnitRow.Bones"/>); each says where its part goes from where it was built, in the space of
/// what it hangs on: the model, or the turret from its pivot. <see cref="Rest"/> = as it was built.
/// A tread does not move but its links: its rotation is (0, 0, 0, how far they ran), which turns nothing whatever the last number is.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BoneRow
{
    public static readonly BoneRow Rest = new() { Rotation = Quaternion.Identity, Scale = 1 };

    /// <summary>Turned about a point and then moved.</summary>
    public static BoneRow About(Vector3 pivot, Quaternion turn, Vector3 moved = default) => new() { Rotation = turn, Position = pivot - Vector3.Transform(pivot, turn) + moved, Scale = 1 };

    public Quaternion Rotation;
    public Vector3 Position;
    public float Scale;
}

/// <summary>One level of detail of a model: a piece of the pool's index buffer, whose numbers count from <see cref="FirstVertex"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct LevelRow
{
    public uint FirstIndex, IndexCount, FirstVertex;

    /// <summary>How far, in map units, this level is from the full model: the coarsest one under a pixel is drawn. 0 = the full model.</summary>
    public float Error;
}

/// <summary>What does not change about a model (units.glsl): 256 bytes. Its number is the one in <see cref="UnitRow.ModelAndArmy"/>:
/// the blueprint's, and after the last blueprint what has none.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ModelRow
{
    public const int MaxLevels = 6, MaxPivots = 6;

    /// <summary>The sphere around the model, in model space.</summary>
    public Vector3 Middle;
    public float Radius;
    public float MinY, MaxY;

    /// <summary>Size of the bevels and rivets of the automatic skins (<c>UnitMaterials.DetailScale</c>), and the model's <c>MaterialStyle</c>.</summary>
    public float Detail;
    public uint Style;

    /// <summary>A <c>PoseKind</c>: whether waves or the air move it. A <c>TurretMode</c>, and radians a second when it spins.</summary>
    public uint Kind, Turret;
    public float Spin;
    public uint LevelCount;

    /// <summary>How many rows of bones a unit of this model gets near the camera. 0 = body and turret only.</summary>
    public uint BoneCount;

    /// <summary>How far its moving parts get out of the sphere, at most: whether it is in view asks for it; its size does not.</summary>
    public float Slack;

    /// <summary>Half the height of its tracks (the pivot of a tread): above it the links run ahead, below it back. 0 = none that move.</summary>
    public float TrackMiddle;
    /// <summary>1 = no dirt toward its foot: a CAD model, whose surfaces are its own, as gl draws it.</summary>
    public uint Clean;
    public LevelRows Levels;

    /// <summary>Where each turret turns, in model space.</summary>
    public PivotRows Pivots;
}

[InlineArray(ModelRow.MaxLevels)]
public struct LevelRows { LevelRow _first; }

[InlineArray(ModelRow.MaxPivots)]
public struct PivotRows { Vector4 _first; }

/// <summary>A corner of a model (units.glsl): 24 bytes, all that a shadow needs. A turret with several pivots is in the mesh once for each.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct UnitVertex
{
    /// <summary>Bone 0 is the body; from <see cref="FirstMoving"/> on each is a part that moves (<c>UnitBones</c>).</summary>
    public const uint TurretBone = 1, FirstMoving = 2;

    /// <summary><see cref="Position"/>, three numbers because a vec3 of the shader would begin at a multiple of 16 bytes.</summary>
    public float X, Y, Z;

    /// <summary><see cref="PackedNormal"/>.</summary>
    public uint Normal;

    /// <summary>Red in the low byte, green, blue; on top the material tag (<c>Mat</c>), which is no transparency.</summary>
    public uint Color;

    /// <summary>The bone in the low 16 bits; above, the turret it hangs on: the number of its pivot + 1, 0 = none.</summary>
    public uint BoneAndPivot;

    public static uint OnTurret(int pivot, uint bone = TurretBone) => bone | (uint)(pivot + 1) << 16;
    public readonly uint Bone => BoneAndPivot & 0xFFFF;

    /// <summary>The pivot of the turret it hangs on; below 0: on the body.</summary>
    public readonly int Pivot => (int)(BoneAndPivot >> 16) - 1;

    /// <summary>In model space; of a turret, from its pivot. Both as it was built.</summary>
    public Vector3 Position
    {
        readonly get => new(X, Y, Z);
        set => (X, Y, Z) = (value.X, value.Y, value.Z);
    }

    /// <summary>A direction of length 1 folded on an octahedron, two numbers of 16 bits: a hundredth of a degree.</summary>
    public static uint PackedNormal(Vector3 n)
    {
        float sum = MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z);
        if (!(sum > 0)) return 0;
        var (x, y) = (n.X / sum, n.Y / sum);
        if (n.Z < 0) (x, y) = ((1 - MathF.Abs(y)) * (x >= 0 ? 1 : -1), (1 - MathF.Abs(x)) * (y >= 0 ? 1 : -1));
        return (ushort)(short)MathF.Round(x * 32767) | (uint)(ushort)(short)MathF.Round(y * 32767) << 16;
    }
}

/// <summary>What the materials need of the same corner (units.glsl): 16 bytes in a buffer of its own, which a shadow never reads.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SkinVertex
{
    /// <summary>Two half floats: the place on the face, map units (a skin chosen by hand; 0 for an automatic one, projected by the shader).</summary>
    public uint Place;

    /// <summary>Layer of the atlas + 1 in 8 bits (0 = bare), occlusion in 7, automatic in 1; above, a half float: repeats of the pattern a
    /// map unit, negative = the layer paints.</summary>
    public uint Skin;

    /// <summary>Four half floats: how far four edges of the face are; 1000 = no edge.</summary>
    public uint Edges01, Edges23;

    /// <summary><see cref="Place"/> of a corner of a textured CAD model (no corner of a face lies at these two half floats).</summary>
    public const uint TexturedPlace = uint.MaxValue;

    /// <summary>(TX1) A corner with a material and a place on its images instead of a skin and edges: the material's number in the
    /// upper half of <see cref="Skin"/> (the rest 0: no skin, open), the place as the raw bits of two floats.</summary>
    public static SkinVertex Textured(int material, System.Numerics.Vector2 uv) => new()
    {
        Place = TexturedPlace, Skin = (uint)material << 16, Edges01 = BitConverter.SingleToUInt32Bits(uv.X), Edges23 = BitConverter.SingleToUInt32Bits(uv.Y),
    };

    public static uint Halves(float low, float high) => BitConverter.HalfToUInt16Bits((Half)low) | (uint)BitConverter.HalfToUInt16Bits((Half)high) << 16;

    /// <param name="layer">+ 1; 0 = bare.</param>
    /// <param name="occlusion">0 open to 1 closed.</param>
    public static uint PackedSkin(int layer, float occlusion, bool automatic, float repeats) =>
        (uint)layer & 0xFF | (uint)MathF.Round(Math.Clamp(occlusion, 0, 1) * 127) << 8 | (automatic ? 1u << 15 : 0) | (uint)BitConverter.HalfToUInt16Bits((Half)repeats) << 16;
}

/// <summary>The list of the visible units, as shaders read it: a slot of the sim, or with this bit a row of the frame's own table.</summary>
public static class UnitEntry
{
    public const uint FrameRow = 0x80000000;
}
