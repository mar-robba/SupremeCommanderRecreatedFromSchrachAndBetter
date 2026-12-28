using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, C3) The pose of a CAD model at one scale: joint values in, the matrix of every pose node out
/// (rendering.md "CAD models"). Values and nodes are the sheet's (degrees about, or millimetres along, a CAD-frame
/// axis); the matrices act in the model frame (row vectors, <c>v' = v · M</c>) on geometry built at rest:
/// rotation <c>T(−p) · R(a, v − rest) · T(p)</c>, translation <c>T(a · (v − rest))</c>, and
/// <c>World_k = Local_k · World_parent(k)</c>, the root the identity. Every joint at its rest gives exact identities:
/// the asset as it was modelled. Pure and immutable (one per <see cref="CadMesh"/>).
/// </summary>
public sealed class CadPose
{
    public readonly CadAsset Asset;
    /// <summary>Game units per metre.</summary>
    public readonly float Scale;
    /// <summary>Node index → pivot and unit axis in the model frame at rest.</summary>
    public readonly Vector3[] Pivots, Axes;
    /// <summary>(C4) The manifest's drivers, by node.</summary>
    public readonly CadDrivers Drivers;
    /// <summary>(G3) Automatic leg gait and spine rig, built once per (asset, scale); null when the model has no legs or spine.</summary>
    public readonly CadLocomotionRig? Locomotion;

    /// <summary>(G1b) The root node's matrix: the game's lift off the ground (<see cref="CadAsset.LiftM"/>), nothing on the stage.</summary>
    public Matrix4x4 Root = Matrix4x4.Identity;

    public CadPose(CadAsset a, float scale)
    {
        Asset = a;
        Scale = scale;
        Pivots = a.Nodes.Select(n => CadFrame.PointMm(n.PivotMm, scale)).ToArray();
        Axes = a.Nodes.Select(n => n.IsRoot ? Vector3.UnitY : CadFrame.Axis(n.Axis)).ToArray();
        Drivers = new CadDrivers(a, Axes);
        Locomotion = CadLocomotionRig.Build(a, this);
    }

    /// <summary>Whether the joint turns all round: a rotation whose limits span 360° wraps instead of stopping.</summary>
    public static bool Wraps(CadNode n) => n.Kind == CadJointKind.Rotation && n.Max - n.Min >= 360f - 1e-3f;

    /// <summary>A joint value inside its limits: wrapped into them by whole turns for an all-round joint, else clamped.</summary>
    public static float Limit(CadNode n, float v)
    {
        if (v >= n.Min && v <= n.Max) return v;
        if (!Wraps(n)) return Math.Clamp(v, n.Min, n.Max);
        return Math.Clamp(v - 360f * MathF.Floor((v - n.Min) / 360f), n.Min, n.Max);
    }

    /// <summary>From <paramref name="a"/> to <paramref name="b"/> by <paramref name="w"/>; an all-round joint takes the
    /// shorter arc (the result may leave the limits by a turn: <see cref="Limit"/> wraps it).</summary>
    public static float Blend(CadNode n, float a, float b, float w)
    {
        if (w <= 0) return a;
        if (w >= 1) return b;
        float d = b - a;
        if (Wraps(n)) d -= 360f * MathF.Round(d / 360f);
        return a + d * w;
    }

    /// <summary>Every joint at its rest.</summary>
    public void Rest(Span<float> values)
    {
        for (int n = 0; n < Asset.Nodes.Length; n++) values[n] = Asset.Nodes[n].Rest;
    }

    /// <summary>The node matrices for <paramref name="values"/> (one per node; the root's is ignored), limited here.</summary>
    public void Compute(ReadOnlySpan<float> values, Span<Matrix4x4> world)
    {
        world[0] = Root;
        for (int k = 1; k < Asset.Nodes.Length; k++) ComputeNode(k, values[k], world);
    }

    /// <summary>One node's matrix (its parent's is there already: parents come first), its value limited here.</summary>
    public void ComputeNode(int k, float value, Span<Matrix4x4> world)
    {
        var n = Asset.Nodes[k];
        float d = Limit(n, value) - n.Rest;
        world[k] = d == 0 ? world[n.Parent] : Local(k, d) * world[n.Parent];
    }

    /// <summary>Node <paramref name="k"/>'s own motion, <paramref name="delta"/> (degrees or mm) away from its rest.</summary>
    private Matrix4x4 Local(int k, float delta)
    {
        if (Asset.Nodes[k].Kind == CadJointKind.Translation)
            return Matrix4x4.CreateTranslation(Axes[k] * (delta * CadFrame.MmToM * Scale));
        var p = Pivots[k];
        return Matrix4x4.CreateTranslation(-p) * Matrix4x4.CreateFromAxisAngle(Axes[k], delta * (MathF.PI / 180f)) * Matrix4x4.CreateTranslation(p);
    }

    /// <summary>Where a CAD point (mm, at rest) of node <paramref name="node"/> is in the model frame in this pose.</summary>
    public Vector3 Point(Vector3 cadMm, int node, ReadOnlySpan<Matrix4x4> world) =>
        Vector3.Transform(CadFrame.PointMm(cadMm, Scale), world[node]);
}
