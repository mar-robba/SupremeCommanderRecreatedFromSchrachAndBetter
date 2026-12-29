using System.Numerics;

namespace Rts.Client.Rendering.Cad;

public static partial class CadCheck
{
    /// <summary>A moved part may open a gap to what carries it of this share of its own diagonal, more than it had at rest.</summary>
    public const float MaxGapShare = 0.03f;
    /// <summary>Values tried between a joint's limits.</summary>
    public const int PivotSteps = 12;
    /// <summary>The moving part's surfaces are sampled this finely, as a share of its own diagonal.</summary>
    private const float SampleShare = 1f / 80;

    /// <summary>
    /// A wrong pivot (or axis, or limit) shows as a part that comes off what carries it. Each joint alone goes through its limits
    /// from the rest pose: some point of its own pieces (of the first pieces below it, for a joint without any) must stay as near to
    /// the pieces of the nearest ancestor that has some as at rest, plus <see cref="MaxGapShare"/> of the part's diagonal. Points
    /// of the part are measured to the carrier's triangles, so the allowance and the precision follow the part's size, not the
    /// model's.
    /// </summary>
    public static CadCheckResult Pivots(CadAsset a, CadPose pose)
    {
        int count = a.Nodes.Length;
        var trees = new Dictionary<int, TriangleTree>();
        var children = new List<int>[count];
        for (int n = 0; n < count; n++) children[n] = [];
        for (int n = 1; n < count; n++) children[a.Nodes[n].Parent].Add(n);

        var values = new float[count];
        pose.Rest(values);
        var world = new Matrix4x4[count];
        var faults = new List<(float, string)>();
        int tried = 0, loose = 0;
        for (int n = 1; n < count; n++)
        {
            var node = a.Nodes[n];
            if (node.Max - node.Min <= 1e-3f) continue;
            // the part: its own pieces, else the first below it
            var part = new List<int>();
            var queue = new Queue<int>();
            queue.Enqueue(n);
            while (queue.Count > 0)
            {
                int k = queue.Dequeue();
                if (a.Nodes[k].Pieces.Length > 0) part.Add(k);
                else foreach (int c in children[k]) queue.Enqueue(c);
            }
            int carrier = node.Parent;
            while (carrier > 0 && a.Nodes[carrier].Pieces.Length == 0) carrier = a.Nodes[carrier].Parent;
            if (part.Count == 0 || a.Nodes[carrier].Pieces.Length == 0) { loose++; continue; }
            var lo = new Vector3(float.MaxValue);
            var hi = new Vector3(float.MinValue);
            foreach (int k in part)
                foreach (var p in Triangles(a, k)) (lo, hi) = (Vector3.Min(lo, p), Vector3.Max(hi, p));
            float diagonal = MathF.Max(1e-3f, Vector3.Distance(lo, hi));
            var moving = part.SelectMany(k => Sample(a, k, diagonal * SampleShare)).ToArray();
            if (!trees.TryGetValue(carrier, out var tree)) trees[carrier] = tree = new TriangleTree(Triangles(a, carrier));
            float allowed = MaxGapShare * diagonal;
            float rest = tree.Nearest(moving, Matrix4x4.Identity);
            float reach = rest + allowed;
            tried++;
            float worstValue = node.Rest, worstGap = 0;
            int steps = CadPose.Wraps(node) ? PivotSteps * 2 : PivotSteps;
            for (int i = 0; i <= steps; i++)
            {
                float v = node.Min + (node.Max - node.Min) * i / steps;
                Array.Fill(world, Matrix4x4.Identity);
                pose.ComputeNode(n, v, world); // its own motion alone: the carrier stands
                var m = world[n];
                bool near = false;
                foreach (var p in moving)
                    if (tree.Within(Vector3.Transform(p, m), reach)) { near = true; break; }
                if (near) continue;
                float gap = tree.Nearest(moving, m);
                if (gap > worstGap) (worstGap, worstValue) = (gap, v);
            }
            if (worstGap <= 0) continue;
            string unit = node.Kind == CadJointKind.Translation ? "mm" : "deg";
            faults.Add(((worstGap - rest) / allowed, F($"{node.Name}: at {worstValue:0.#} {unit} the part is {worstGap:0.000} m from its carrier ({rest:0.000} m at rest, {allowed:0.000} m allowed more; the part is {diagonal:0.00} m)")));
        }
        return tried == 0
            ? new CadCheckResult("pivots", CadVerdict.NotApplicable, "no joint moves a part against another", [])
            : Result("pivots", $"{tried} joints through their limits, {loose} with no part or no carrier", faults);
    }

    /// <summary>The corners of node <paramref name="n"/>'s own triangles, three by three (model frame, metres).</summary>
    private static Vector3[] Triangles(CadAsset a, int n)
    {
        var corners = new List<Vector3>();
        foreach (int k in a.Nodes[n].Pieces)
        {
            var piece = a.Glb.Pieces[k];
            var xf = CadFrame.PieceToModel(piece.Local, 1);
            var at = piece.Positions.Select(v => Vector3.Transform(v, xf)).ToArray();
            var index = piece.Indices;
            for (int t = 0; t + 2 < index.Length; t += 3)
            {
                corners.Add(at[index[t]]);
                corners.Add(at[index[t + 1]]);
                corners.Add(at[index[t + 2]]);
            }
        }
        return corners.ToArray();
    }

    /// <summary>Points of node <paramref name="n"/>'s own surfaces, no two in one cell of half the spacing.</summary>
    private static Vector3[] Sample(CadAsset a, int n, float spacing)
    {
        var seen = new HashSet<(int, int, int)>();
        var points = new List<Vector3>();
        float cell = spacing / 2;
        void Add(Vector3 p)
        {
            if (seen.Add(((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell)))) points.Add(p);
        }
        var corners = Triangles(a, n);
        for (int t = 0; t < corners.Length; t += 3)
        {
            Vector3 p = corners[t], u = corners[t + 1] - p, v = corners[t + 2] - p;
            float side = MathF.Max(u.Length(), MathF.Max(v.Length(), (u - v).Length()));
            int steps = Math.Clamp((int)MathF.Ceiling(side / spacing), 1, 128);
            for (int i = 0; i <= steps; i++)
                for (int j = 0; i + j <= steps; j++) Add(p + u * (i / (float)steps) + v * (j / (float)steps));
        }
        return points.ToArray();
    }

    /// <summary>A static tree of boxes over triangles: is any within a distance of a point, and how far is the nearest.</summary>
    private sealed class TriangleTree
    {
        private readonly Vector3[] _c;   // three corners a triangle
        private readonly int[] _order;
        private readonly List<(Vector3 Min, Vector3 Max, int From, int To, int Right)> _boxes = [];

        public TriangleTree(Vector3[] corners)
        {
            _c = corners;
            _order = Enumerable.Range(0, corners.Length / 3).ToArray();
            Build(0, _order.Length);
        }

        private void Build(int from, int to)
        {
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            for (int i = from; i < to; i++)
                for (int k = 0; k < 3; k++) (min, max) = (Vector3.Min(min, _c[_order[i] * 3 + k]), Vector3.Max(max, _c[_order[i] * 3 + k]));
            int box = _boxes.Count;
            _boxes.Add((min, max, from, to, 0));
            if (to - from <= 4) return;
            var e = max - min;
            int axis = e.X >= e.Y && e.X >= e.Z ? 0 : e.Y >= e.Z ? 1 : 2;
            float Centre(int t) => Of(_c[t * 3], axis) + Of(_c[t * 3 + 1], axis) + Of(_c[t * 3 + 2], axis);
            Array.Sort(_order, from, to - from, Comparer<int>.Create((x, y) => Centre(x).CompareTo(Centre(y))));
            int mid = (from + to) / 2;
            Build(from, mid);
            _boxes[box] = (min, max, from, to, _boxes.Count);
            Build(mid, to);
        }

        private static float Of(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

        public bool Within(Vector3 q, float r)
        {
            float best = r * r * 1.0001f + 1e-12f;
            return Search(q, 0, ref best, any: true);
        }

        /// <summary>The distance from the moved points to the triangles.</summary>
        public float Nearest(Vector3[] points, Matrix4x4 m)
        {
            float best = float.MaxValue;
            foreach (var p in points) Search(Vector3.Transform(p, m), 0, ref best, any: false);
            return MathF.Sqrt(best);
        }

        private float ToBox(Vector3 q, int box) => Vector3.DistanceSquared(q, Vector3.Clamp(q, _boxes[box].Min, _boxes[box].Max));

        /// <summary>Lowers <paramref name="best"/> (a squared distance); with <paramref name="any"/> stops at the first triangle under it.</summary>
        private bool Search(Vector3 q, int box, ref float best, bool any)
        {
            if (ToBox(q, box) >= best) return false;
            var b = _boxes[box];
            if (b.Right == 0)
            {
                bool found = false;
                for (int i = b.From; i < b.To; i++)
                {
                    int t = _order[i] * 3;
                    float d = SquaredToTriangle(q, _c[t], _c[t + 1], _c[t + 2]);
                    if (d < best)
                    {
                        (best, found) = (d, true);
                        if (any) break;
                    }
                }
                return found;
            }
            int near = box + 1, far = b.Right;
            if (ToBox(q, far) < ToBox(q, near)) (near, far) = (far, near);
            bool first = Search(q, near, ref best, any);
            return first && any || Search(q, far, ref best, any) || first;
        }

        private static float SquaredToTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return ap.LengthSquared();
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return bp.LengthSquared();
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return (ap - ab * (d1 / MathF.Max(d1 - d3, 1e-30f))).LengthSquared();
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return cp.LengthSquared();
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return (ap - ac * (d2 / MathF.Max(d2 - d6, 1e-30f))).LengthSquared();
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                return (bp - (c - b) * ((d4 - d3) / MathF.Max(d4 - d3 + (d5 - d6), 1e-30f))).LengthSquared();
            float sum = va + vb + vc;
            if (sum <= 1e-30f) return MathF.Min(ap.LengthSquared(), MathF.Min(bp.LengthSquared(), cp.LengthSquared()));
            return (ap - ab * (vb / sum) - ac * (vc / sum)).LengthSquared();
        }
    }
}
