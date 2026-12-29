using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, S2) A joint a <see cref="CadChannel"/> moves: its node, how far (degrees) it goes for one unit of the channel, and its rest.</summary>
public readonly record struct CadMember(int Node, float Ratio, float Rest);

/// <summary>
/// (Track C, S2) One number that moves several joints: <c>value(joint) = rest + ratio · (channel − channel rest)</c>. A belt's channel is named
/// after the belt, counts millimetres of travel and has the belt's rest and limits.
/// </summary>
public sealed record CadChannel(string Name, string Unit, float Rest, float Min, float Max, CadMember[] Members)
{
    /// <summary>Writes the value of every member into <paramref name="values"/> (one per node), unlimited: <see cref="CadPose.Limit"/> wraps them.</summary>
    public void Spread(float value, Span<float> values)
    {
        float travel = value - Rest;
        foreach (ref readonly CadMember m in Members.AsSpan()) values[m.Node] = m.Rest + m.Ratio * travel;
    }
}

/// <summary>
/// (Track C, S2) The channels of a model, derived from the sheet's belts and the geometry, never from names (rendering.md "CAD models"). A wheel or
/// roller of a belt is a rotation joint that turns all round (<see cref="CadPose.Wraps"/>) with the belt's parent, an axis parallel to the normal of the belt's plane, its pivot inside the loop,
/// pieces that stand across that plane and reach the belt: their largest distance <c>R</c> from the axis differs from the distance of the pivot
/// from the path by no more than the pads reach from the path (without pads: <see cref="BareReach"/> of that distance). Its ratio is
/// <c>± 180 / (π R)</c> degrees a millimetre. <c>R</c> is the wheel's own radius (the CAD library's own rule), not the pivot's distance from the path:
/// the path is a polygon whose straight runs cut inside a wheel's circle (by 3.4 % at the launcher's driving wheels). The sign comes from the axis and
/// the way the belt runs where the path is nearest: positive travel takes a pad against the order of the path's points (the library's
/// <c>blender/rig.py</c>, and its clips). Nothing drives a channel yet: module G4 will.
/// </summary>
public static class CadChannels
{
    /// <summary>The cosine an axis and the normal of a belt's plane must reach to count as parallel (0.8°).</summary>
    const float Parallel = 0.9999f;
    /// <summary>Of a belt without pads: how far a wheel's rim may be from the path, as a part of the pivot's distance from it.</summary>
    public const float BareReach = 0.25f;

    public static CadChannel[] Of(CadAsset a)
    {
        CadBelt[] belts = a.Sheet.Belts;
        if (belts.Length == 0) return [];
        var members = belts.Select(_ => new List<CadMember>()).ToArray();
        var reach = belts.Select(b => PadReach(a, b)).ToArray();
        for (int n = 1; n < a.Nodes.Length; n++)
        {
            CadNode node = a.Nodes[n];
            if (!CadPose.Wraps(node) || node.Pieces.Length == 0) continue; // a wheel turns all round: a limited joint would be driven into its stop
            int chosen = -1;
            float ratio = 0, off = float.MaxValue;
            for (int b = 0; b < belts.Length; b++)
                if (Touches(a, node, belts[b], reach[b], out float r, out float away) && away < off) (chosen, ratio, off) = (b, r, away);
            if (chosen >= 0) members[chosen].Add(new CadMember(n, ratio, node.Rest));
        }
        return belts.Select((b, i) => new CadChannel(b.Name, "mm", b.Rest, b.Min, b.Max, [.. members[i]])).ToArray();
    }

    /// <param name="ratio">Degrees a millimetre of travel.</param>
    /// <param name="away">Of the pivot from the belt's plane, mm: the nearer belt wins a wheel two could claim.</param>
    static bool Touches(CadAsset a, CadNode node, CadBelt belt, float reach, out float ratio, out float away)
    {
        (ratio, away) = (0, 0);
        int carrier = belt.Parent == null ? 0 : a.NodeIndex(belt.Parent);
        Vector3 normal = Vector3.Normalize(Vector3.Cross(belt.Ahead, belt.Up));
        if (node.Parent != carrier || MathF.Abs(Vector3.Dot(node.Axis, normal)) < Parallel) return false;
        Vector3 from = node.PivotMm - belt.OriginMm;
        var pivot = new Vector2(Vector3.Dot(from, belt.Ahead), Vector3.Dot(from, belt.Up));
        if (!Inside(belt.Path, pivot)) return false;
        var (radius, at, along) = NearestOnPath(belt.Path, pivot);
        if (radius <= 0) return false;

        float low = float.MaxValue, high = float.MinValue, rim = 0;
        foreach (int i in node.Pieces)
        {
            GlbPiece piece = a.Glb.Pieces[i];
            foreach (Vector3 local in piece.Positions)
            {
                Vector3 v = Vector3.Transform(local, piece.Local) * 1000;
                float across = Vector3.Dot(v - belt.OriginMm, normal);
                (low, high) = (MathF.Min(low, across), MathF.Max(high, across));
                Vector3 d = v - node.PivotMm;
                rim = MathF.Max(rim, (d - node.Axis * Vector3.Dot(d, node.Axis)).LengthSquared());
            }
        }
        rim = MathF.Sqrt(rim);
        if (low > 0 || high < 0 || MathF.Abs(rim - radius) > (reach > 0 ? reach : BareReach * radius)) return false;

        Vector3 contact = belt.Ahead * (at.X - pivot.X) + belt.Up * (at.Y - pivot.Y);
        Vector3 runs = -(belt.Ahead * along.X + belt.Up * along.Y);
        float turn = Vector3.Dot(Vector3.Cross(node.Axis, contact), runs);
        ratio = MathF.CopySign(180f / (MathF.PI * rim), turn);
        away = MathF.Abs(Vector3.Dot(from, normal));
        return true;
    }

    /// <summary>How far (mm) the pieces of a belt's pads reach from its path in its plane; 0: it has no pads.</summary>
    static float PadReach(CadAsset a, CadBelt belt)
    {
        float most = 0;
        // one pad speaks for all: a belt's are alike
        foreach (int i in belt.Pads.Length > 0 ? belt.Pads[0].Pieces : [])
        {
            GlbPiece piece = a.Glb.Pieces[i];
            foreach (Vector3 local in piece.Positions)
            {
                Vector3 d = Vector3.Transform(local, piece.Local) * 1000 - belt.OriginMm;
                var p = new Vector2(Vector3.Dot(d, belt.Ahead), Vector3.Dot(d, belt.Up));
                most = MathF.Max(most, NearestOnPath(belt.Path, p).Distance);
            }
        }
        return most;
    }

    /// <summary>The nearest point of the closed path, its distance and the unit direction of its segment (from a point to the next).</summary>
    static (float Distance, Vector2 At, Vector2 Along) NearestOnPath(Vector2[] path, Vector2 p)
    {
        (float best, Vector2 at, Vector2 along) = (float.MaxValue, default, default);
        for (int i = 0; i < path.Length; i++)
        {
            Vector2 s = path[i], e = path[(i + 1) % path.Length] - s;
            float length = e.LengthSquared();
            if (length == 0) continue;
            Vector2 q = s + e * Math.Clamp(Vector2.Dot(p - s, e) / length, 0, 1);
            float d = Vector2.DistanceSquared(p, q);
            if (d < best) (best, at, along) = (d, q, e / MathF.Sqrt(length));
        }
        return (MathF.Sqrt(best), at, along);
    }

    static bool Inside(Vector2[] path, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = path.Length - 1; i < path.Length; j = i++)
            if (path[i].Y > p.Y != path[j].Y > p.Y && p.X < path[j].X + (path[i].X - path[j].X) * (p.Y - path[j].Y) / (path[i].Y - path[j].Y))
                inside = !inside;
        return inside;
    }
}
