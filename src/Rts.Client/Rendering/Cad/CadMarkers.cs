using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, C3) A point of the manifest resolved on the rest pose: CAD millimetres, moved by the pose node
/// <paramref name="Node"/> (0 = the static hull). A <c>tips:</c> marker has one point per mouth.</summary>
public readonly record struct CadMarker(Vector3[] PointsMm, int Node);

/// <summary>
/// (Track C, C3) Resolves the manifest's points (<see cref="CadPoint"/>, rendering.md "CAD models"): a literal stays
/// what it is, an <c>at:</c> marker is a literal bound to its joint's node, a <c>top:</c> / <c>tip:</c> / <c>tips:</c> marker is measured on its piece's rest-pose vertices. The
/// rule is <see cref="MuzzleTips"/>'s: the vertices within <see cref="BandMm"/> of the extreme along the axis, the
/// centre of their box across it, at the extreme itself. <c>tips:</c> measures each connected solid of the piece on its
/// own (a pod tilted at rest has its lower missiles in front of the upper ones) and splits its band into groups of
/// triangles whose boxes across the axis overlap: one round mouth = one tip. Sorted by the two lateral axes, x, y, z order. A marker moves with its piece's node. Pure.
/// </summary>
public static class CadMarkers
{
    public const float BandMm = 10f;

    /// <summary>The point(s) of <paramref name="p"/>; a literal belongs to <paramref name="literalNode"/>.</summary>
    public static CadMarker Resolve(CadAsset a, in CadPoint p, int literalNode = 0)
    {
        if (p.Kind == CadPointKind.Literal) return new CadMarker([p.LiteralMm], literalNode);
        if (p.Kind == CadPointKind.At) return new CadMarker([p.LiteralMm], p.Piece.Length == 0 ? 0 : a.NodeIndex(p.Piece));
        foreach (var piece in a.Glb.Pieces)
            if (piece.Path == p.Piece)
                return new CadMarker(Points(piece, p.Axis, p.Sign, p.Kind == CadPointKind.Tips), a.NodeOfPiece[piece.Index]);
        throw new CadFormatException(a.Manifest.File, p.ToString(), $"no piece '{p.Piece}'");
    }

    /// <summary>The markers of weapon <paramref name="weapon"/> in barrel order, one entry per manifest point.</summary>
    public static CadMarker[] OfWeapon(CadAsset a, int weapon) =>
        a.Manifest.Markers.TryGetValue(weapon, out var points) ? points.Select(p => Resolve(a, p)).ToArray() : [];

    /// <summary>The extreme point(s) of a piece along ±<paramref name="axis"/> (0/1/2 = CAD x/y/z), CAD mm at rest.</summary>
    public static Vector3[] Points(GlbPiece piece, int axis, int sign, bool split)
    {
        var pos = new Vector3[piece.Positions.Length];
        for (int i = 0; i < pos.Length; i++) pos[i] = Vector3.Transform(piece.Positions[i], piece.Local) / CadFrame.MmToM;
        int u = axis == 0 ? 1 : 0, v = axis == 2 ? 1 : 2;
        var idx = piece.Indices;
        var shell = split ? Shells(pos, idx) : new int[pos.Length];
        var top = new Dictionary<int, float>();
        foreach (int i in idx)
        {
            float x = sign * pos[i][axis];
            if (!top.TryGetValue(shell[i], out float best) || x > best) top[shell[i]] = x;
        }

        var boxes = new List<Box>();
        for (int t = 0; t + 2 < idx.Length; t += 3)
        {
            float front = top[shell[idx[t]]];
            var lo = new Vector2(float.MaxValue);
            var hi = new Vector2(float.MinValue);
            for (int c = 0; c < 3; c++)
            {
                var p = pos[idx[t + c]];
                if (sign * p[axis] < front - BandMm) continue;
                lo = Vector2.Min(lo, new Vector2(p[u], p[v]));
                hi = Vector2.Max(hi, new Vector2(p[u], p[v]));
            }
            if (hi.X < lo.X) continue;
            if (!split && boxes.Count > 0) boxes[0] = boxes[0].With(new Box(lo, hi, front));
            else Merge(boxes, new Box(lo, hi, front));
        }
        var points = new Vector3[boxes.Count];
        for (int k = 0; k < points.Length; k++)
        {
            var mid = (boxes[k].Lo + boxes[k].Hi) / 2;
            points[k][axis] = sign * boxes[k].Top;
            points[k][u] = mid.X;
            points[k][v] = mid.Y;
        }
        Array.Sort(points, (p, q) => MathF.Abs(p[u] - q[u]) > BandMm ? p[u].CompareTo(q[u]) : p[v].CompareTo(q[v]));
        return points;
    }

    /// <summary>A group of the band: its box across the axis and its extreme along it.</summary>
    private readonly record struct Box(Vector2 Lo, Vector2 Hi, float Top)
    {
        public Box With(in Box o) => new(Vector2.Min(Lo, o.Lo), Vector2.Max(Hi, o.Hi), MathF.Max(Top, o.Top));
        public bool Touches(in Box o, float eps) => Lo.X <= o.Hi.X + eps && Hi.X >= o.Lo.X - eps && Lo.Y <= o.Hi.Y + eps && Hi.Y >= o.Lo.Y - eps;
    }

    /// <summary>Adds a box to the groups: every group it touches (0.1 mm) becomes one with it, until none does.</summary>
    private static void Merge(List<Box> groups, Box b)
    {
        for (int k = 0; k < groups.Count; k++)
        {
            if (!groups[k].Touches(b, 0.1f)) continue;
            b = b.With(groups[k]);
            groups.RemoveAt(k);
            k = -1; // the grown box may touch a group passed over before
        }
        groups.Add(b);
    }

    /// <summary>Vertex → the connected solid it belongs to (faces have their own vertices: equal positions, to 0.01 mm,
    /// join them). One piece may hold many solids: the missiles of a pod.</summary>
    private static int[] Shells(Vector3[] pos, int[] idx)
    {
        var parent = new int[pos.Length];
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b); }
        var at = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < pos.Length; i++)
        {
            parent[i] = i;
            var key = ((int)MathF.Round(pos[i].X * 100), (int)MathF.Round(pos[i].Y * 100), (int)MathF.Round(pos[i].Z * 100));
            if (!at.TryAdd(key, i)) Join(i, at[key]);
        }
        for (int t = 0; t + 2 < idx.Length; t += 3) { Join(idx[t], idx[t + 1]); Join(idx[t], idx[t + 2]); }
        for (int i = 0; i < parent.Length; i++) parent[i] = Find(i);
        return parent;
    }
}
