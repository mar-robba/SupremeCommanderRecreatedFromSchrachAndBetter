using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK7) A tree or a rock as the shaders read it (props.glsl): written when the prop changes and never otherwise. What moves by itself (the fall, the
/// fire, the embers) is a function of the time and of the ticks kept here: <see cref="At"/>, and the same rule in props.glsl.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct PropRow
{
    /// <summary>A tick that never comes: a tree that stands, or never burned.</summary>
    public const int Never = int.MaxValue;
    /// <summary>It happened before anyone looked: the tree lies, or is black and cold.</summary>
    public const int LongAgo = -(1 << 30);
    /// <summary>Ticks of a fall, and of the embers after a fire.</summary>
    public const float FallTicks = PropRenderer.TreeFallSeconds * 10, EmberTicks = 150;

    public Vector3 Place;
    public float Heading;
    public float Scale;
    /// <summary>Scale of the height: a rock is flatter or taller than it is wide.</summary>
    public float Tall;
    /// <summary>0 to 1, for colour and sway.</summary>
    public float Random;
    /// <summary>Number of the mesh: 0-3 trees, 4-7 rocks.</summary>
    public uint Mesh;
    public int FallTick, BurnEnd;
    public float FallHeading;
    public uint Unused;

    public readonly bool Tree => Mesh < 4;

    public static PropRow Of(in PropView p)
    {
        bool tree = p.Kind == PropKind.Tree;
        float left = p.MassMax > 0 ? Math.Clamp(p.Mass / p.MassMax, 0f, 1f) : 1f;
        float scale = tree ? p.Radius / PropRenderer.TreeUnitRadius * (0.6f + 0.4f * left) : p.Radius;
        var row = new PropRow
        {
            Place = p.Pos, Heading = p.Heading, Scale = scale, Tall = scale, Random = PropRenderer.Hash(p.Id, 7), Mesh = (tree ? 0u : 4) + (p.Variant & 3u),
            FallTick = Never, BurnEnd = Never, FallHeading = p.FallHeading,
        };
        if (!tree)
        {
            row.Tall *= 0.8f + 0.4f * PropRenderer.Hash(p.Id, 8);
            row.Place.Y -= (0.12f + (1 - left) * 0.5f) * scale; // what is reclaimed sinks
            return row;
        }
        if ((p.Flags & PropFlags.Fallen) != 0) row.FallTick = p.FallTick > 0 ? p.FallTick : LongAgo;
        // The tick at which the fire ends stays with a burnt tree: StateTick moves with every change, also with a later fall.
        if ((p.Flags & (PropFlags.Burning | PropFlags.Burnt)) != 0) row.BurnEnd = p.BurnEnd > 0 ? p.BurnEnd : LongAgo;
        return row;
    }

    /// <summary>The prop at <paramref name="part"/> of the way from <paramref name="tick"/> to the next: where the model stands or lies, how much it glows, how
    /// black it is and how much it still stands (1 = upright).</summary>
    public readonly (Matrix4x4 Model, float Glow, float Charred, float Upright) At(int tick, float part)
    {
        float burnt = Math.Clamp(1 - (BurnEnd - (float)tick - part) / PropSystem.BurnTicks, 0f, 1f);
        float embers = Math.Clamp(1 - ((float)tick - BurnEnd + part) / EmberTicks, 0f, 1f);
        float down = Smooth(0.7f, 1, burnt), glow = MathF.Min(1, burnt * 6) * (1 - down) + 0.22f * down * embers;
        float t = Math.Clamp(((float)tick - FallTick + part) / FallTicks, 0f, 1f);
        var model = Matrix4x4.CreateScale(Scale, Tall, Scale) * Matrix4x4.CreateRotationY(Heading);
        if (t > 0) model *= Matrix4x4.CreateFromAxisAngle(new Vector3(MathF.Sin(FallHeading), 0, -MathF.Cos(FallHeading)), (MathF.PI / 2 - 0.06f) * t * t);
        return (model * Matrix4x4.CreateTranslation(Place - new Vector3(0, 0.1f * t * Scale, 0)), glow, burnt, 1 - t);
    }

    private static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3 - 2 * t);
    }
}
