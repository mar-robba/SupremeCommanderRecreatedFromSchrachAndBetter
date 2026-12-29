using System.Numerics;

namespace Rts.Client.Rendering.Cad;

public static partial class CadCheck
{
    /// <summary>A moved part may open a gap to what carries it of this share of its own diagonal, more than it had at rest.</summary>
    public const float MaxGapShare = 0.03f;
    /// <summary>Values tried between a joint's limits.</summary>
    public const int PivotSteps = 12;
    /// <summary>The surfaces are sampled this finely, as a share of the model's longest side.</summary>
    private const float SampleShare = 1f / 300;

    /// <summary>
    /// A wrong pivot (or axis, or limit) shows as a part that comes off what carries it. Each joint alone goes through its limits
    /// from the rest pose: some point of its own pieces (of the first pieces below it, for a joint without any) must stay as near to
    /// the pieces of the nearest ancestor that has some as at rest, plus <see cref="MaxGapShare"/> of the part's diagonal. Surfaces
    /// are compared as dense point clouds.
    /// </summary>
    public static CadCheckResult Pivots(CadAsset a, CadPose pose)
    {
        int count = a.Nodes.Length;
        var (min, max) = a.Glb.BoundsCad();
        var e = max - min;
        float spacing = MathF.Max(e.X, MathF.Max(e.Y, e.Z)) * SampleShare;
        var clouds = new Vector3[count][];
        Vector3[] Cloud(int n) => clouds[n] ??= Sample(a, n, spacing);
        var trees = new Dictionary<int, PointTree>();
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
            var moving = part.SelectMany(Cloud).ToArray();
            if (!trees.TryGetValue(carrier, out var tree)) trees[carrier] = tree = new PointTree(Cloud(carrier));
            var lo = new Vector3(float.MaxValue);
            var hi = new Vector3(float.MinValue);
            foreach (var p in moving) (lo, hi) = (Vector3.Min(lo, p), Vector3.Max(hi, p));
            float diagonal = Vector3.Distance(lo, hi);
            float allowed = MathF.Max(MaxGapShare * diagonal, 2 * spacing);

            // the gap at rest, to within a quarter of what is allowed
            float rest = allowed;
            while (rest < 4 * e.Length() && !moving.Any(p => tree.Within(p, rest))) rest *= 2;
            if (rest > allowed)
            {
                float open = rest / 2, shut = rest;
                while (shut - open > allowed / 4)
                {
                    float mid = (open + shut) / 2;
                    if (moving.Any(p => tree.Within(p, mid))) shut = mid; else open = mid;
                }
                rest = shut;
            }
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

    /// <summary>Points of node <paramref name="n"/>'s own surfaces (model frame, metres), no two in one cell of half the spacing.</summary>
    private static Vector3[] Sample(CadAsset a, int n, float spacing)
    {
        var seen = new HashSet<(int, int, int)>();
        var points = new List<Vector3>();
        float cell = spacing / 2;
        void Add(Vector3 p)
        {
            if (seen.Add(((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell)))) points.Add(p);
        }
        foreach (int k in a.Nodes[n].Pieces)
        {
            var piece = a.Glb.Pieces[k];
            var xf = CadFrame.PieceToModel(piece.Local, 1);
            var at = piece.Positions.Select(v => Vector3.Transform(v, xf)).ToArray();
            var index = piece.Indices;
            for (int t = 0; t + 2 < index.Length; t += 3)
            {
                Vector3 p = at[index[t]], u = at[index[t + 1]] - p, v = at[index[t + 2]] - p;
                float side = MathF.Max(u.Length(), MathF.Max(v.Length(), (u - v).Length()));
                int steps = Math.Clamp((int)MathF.Ceiling(side / spacing), 1, 128);
                for (int i = 0; i <= steps; i++)
                    for (int j = 0; i + j <= steps; j++) Add(p + u * (i / (float)steps) + v * (j / (float)steps));
            }
        }
        return points.ToArray();
    }

    /// <summary>A static k-d tree of points: is any within a distance, and how far is the nearest.</summary>
    private sealed class PointTree
    {
        private readonly Vector3[] _p;

        public PointTree(Vector3[] points)
        {
            _p = (Vector3[])points.Clone();
            Build(0, _p.Length, 0);
        }

        private static float Of(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

        private void Build(int from, int to, int axis)
        {
            if (to - from < 2) return;
            Array.Sort(_p, from, to - from, Comparer<Vector3>.Create((a, b) => Of(a, axis).CompareTo(Of(b, axis))));
            int mid = (from + to) / 2;
            Build(from, mid, (axis + 1) % 3);
            Build(mid + 1, to, (axis + 1) % 3);
        }

        public bool Within(Vector3 q, float r) => Search(q, 0, _p.Length, 0, r * r);

        private bool Search(Vector3 q, int from, int to, int axis, float r2)
        {
            if (to <= from) return false;
            int mid = (from + to) / 2;
            if (Vector3.DistanceSquared(q, _p[mid]) <= r2) return true;
            float d = Of(q, axis) - Of(_p[mid], axis);
            int next = (axis + 1) % 3;
            if (Search(q, d < 0 ? from : mid + 1, d < 0 ? mid : to, next, r2)) return true;
            return d * d <= r2 && Search(q, d < 0 ? mid + 1 : from, d < 0 ? to : mid, next, r2);
        }

        /// <summary>The distance from the moved points to the tree's (over at most 2000 of them).</summary>
        public float Nearest(Vector3[] points, Matrix4x4 m)
        {
            float best = float.MaxValue;
            int every = Math.Max(1, points.Length / 2000);
            for (int i = 0; i < points.Length; i += every)
                Closest(Vector3.Transform(points[i], m), 0, _p.Length, 0, ref best);
            return MathF.Sqrt(best);
        }

        private void Closest(Vector3 q, int from, int to, int axis, ref float best)
        {
            if (to <= from) return;
            int mid = (from + to) / 2;
            best = MathF.Min(best, Vector3.DistanceSquared(q, _p[mid]));
            float d = Of(q, axis) - Of(_p[mid], axis);
            int next = (axis + 1) % 3;
            Closest(q, d < 0 ? from : mid + 1, d < 0 ? mid : to, next, ref best);
            if (d * d < best) Closest(q, d < 0 ? mid + 1 : from, d < 0 ? to : mid, next, ref best);
        }
    }
}
