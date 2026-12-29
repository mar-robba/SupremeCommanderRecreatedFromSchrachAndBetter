using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, S2) Whether pieces are a surface of revolution about an axis, to the eye: every vertex, side middle and triangle middle, turned by
/// <see cref="Turns"/> angles (golden steps, which no bolt circle or gear is symmetric to all of), must land within <see cref="ToleranceMm"/> of
/// a triangle drawn the same way (material, team) whose normal there agrees. So a bolt, a spoke or a flat says no, and so does a disc in two
/// colours by sector. A tessellation the test cannot tell from a fault (coarser than the tolerance) says no too: the bone then stays.
/// Nearly every joint says no at once, so a few points of each surface are tried against all its triangles first: making the grid and the
/// points of all was nearly all of the time.
/// </summary>
public static class CadRoundness
{
    /// <summary>Twice the chord error of the CAD library's "fine" export (0.25 mm): a point of a true circle turned lands that far off its chords.</summary>
    public const float ToleranceMm = 0.5f;
    const int Turns = 16;
    /// <summary>cos 15°: the export's angular step is under 5°.</summary>
    const float SameNormal = 0.966f;
    /// <summary>The triangles whose middles are tried before the grid is made.</summary>
    const int Probes = 16;

    struct Triangle { public Vector3 A, B, C, Na, Nb, Nc; }

    /// <param name="pivotMm">CAD frame, millimetres, as <paramref name="axis"/>.</param>
    public static bool IsRound(CadAsset a, int[] pieces, Vector3 pivotMm, Vector3 axis)
    {
        // every surface is tried with a few points before any is tried with all of its own
        var surfaces = new List<List<Triangle>>();
        foreach (var drawn in pieces.GroupBy(i => (a.Glb.Pieces[i].Material, a.TeamPiece[i])))
        {
            surfaces.Add(Triangles(a, drawn, pivotMm));
            if (!IsRound(surfaces[^1], axis, few: true)) return false;
        }
        return surfaces.All(surface => IsRound(surface, axis, few: false));
    }

    /// <summary>About the pivot, millimetres, CAD frame.</summary>
    static List<Triangle> Triangles(CadAsset a, IEnumerable<int> pieces, Vector3 pivotMm)
    {
        var all = new List<Triangle>();
        foreach (int i in pieces)
        {
            GlbPiece p = a.Glb.Pieces[i];
            Vector3 At(int k) => Vector3.Transform(p.Positions[k], p.Local) * 1000 - pivotMm;
            Vector3 N(int k) => Vector3.Normalize(Vector3.TransformNormal(p.Normals[k], p.Local));
            for (int t = 0; t < p.Indices.Length; t += 3)
            {
                var (x, y, z) = (p.Indices[t], p.Indices[t + 1], p.Indices[t + 2]);
                all.Add(new Triangle { A = At(x), B = At(y), C = At(z), Na = N(x), Nb = N(y), Nc = N(z) });
            }
        }
        return all;
    }

    static bool IsRound(List<Triangle> triangles, Vector3 axis, bool few)
    {
        if (triangles.Count == 0) return true;
        var turns = new Quaternion[Turns];
        for (int k = 0; k < Turns; k++) turns[k] = Quaternion.CreateFromAxisAngle(axis, 2.3999632f * (k + 1));
        // one point of each ring: what stands at the same height and radius with its normal the same way round is turned onto the same places
        var seen = new HashSet<(int, int, int, int, int)>();
        var points = new List<(Vector3 At, Vector3 Normal)>();
        // the triangles by the ring they sweep: only those of a point's ring can be near it after any turn
        Dictionary<(int, int, int), List<int>>? grid = null;
        float cell = 4 * ToleranceMm;
        int Cell(float v) => (int)MathF.Floor(v / cell);

        // A few points from all over the list, against every triangle: one that lands nowhere is the answer, and no grid was needed.
        if (few)
        {
            int count = Math.Min(Probes, triangles.Count);
            for (int i = 0; i < count; i++)
            {
                Triangle t = triangles[(int)((long)i * triangles.Count / count)];
                if (!Lands((t.A + t.B + t.C) / 3, Vector3.Normalize(t.Na + t.Nb + t.Nc))) return false;
            }
            return true;
        }
        grid = Grid();
        foreach (Triangle t in triangles) TakeAll(t);
        // in steps through the list, so that a fault of one corner of the model is met early
        for (int i = 0; i < points.Count; i++)
        {
            var (at, normal) = points[(int)((long)i * (points.Count % 7919 == 0 ? 1 : 7919) % points.Count)];
            if (!Lands(at, normal)) return false;
        }
        return true;

        Dictionary<(int, int, int), List<int>> Grid()
        {
            (Vector3 low, Vector3 high) = (new(float.MaxValue), new(float.MinValue));
            foreach (Triangle t in triangles)
                foreach (Vector3 v in (ReadOnlySpan<Vector3>)[t.A, t.B, t.C]) (low, high) = (Vector3.Min(low, v), Vector3.Max(high, v));
            cell = MathF.Max(cell, (high - low).Length() / 48);
            var cells = new Dictionary<(int, int, int), List<int>>();
            for (int i = 0; i < triangles.Count; i++)
            {
                var (from, to) = Box(triangles[i]);
                for (int x = Cell(from.X); x <= Cell(to.X); x++)
                    for (int y = Cell(from.Y); y <= Cell(to.Y); y++)
                        for (int z = Cell(from.Z); z <= Cell(to.Z); z++)
                        {
                            if (!cells.TryGetValue((x, y, z), out List<int>? here)) cells[(x, y, z)] = here = [];
                            here.Add(i);
                        }
            }
            return cells;
        }

        void TakeAll(in Triangle t)
        {
            Take((t.A + t.B + t.C) / 3, Vector3.Normalize(t.Na + t.Nb + t.Nc));
            Take(t.A, t.Na); Take(t.B, t.Nb); Take(t.C, t.Nc);
            Take((t.A + t.B) / 2, Vector3.Normalize(t.Na + t.Nb)); Take((t.B + t.C) / 2, Vector3.Normalize(t.Nb + t.Nc)); Take((t.C + t.A) / 2, Vector3.Normalize(t.Nc + t.Na));
        }

        void Take(Vector3 at, Vector3 normal)
        {
            float h = Vector3.Dot(at, axis), r = (at - axis * h).Length();
            Vector3 radial = r > 0 ? (at - axis * h) / r : default;
            float along = Vector3.Dot(normal, axis), away = Vector3.Dot(normal, radial), round = Vector3.Dot(normal, Vector3.Cross(axis, radial));
            if (seen.Add(((int)MathF.Round(h * 10), (int)MathF.Round(r * 10), (int)MathF.Round(along * 20), (int)MathF.Round(away * 20), (int)MathF.Round(round * 20))))
                points.Add((at, normal));
        }

        bool Lands(Vector3 point, Vector3 normal)
        {
            foreach (Quaternion turn in turns)
            {
                Vector3 p = Vector3.Transform(point, turn), n = Vector3.Transform(normal, turn);
                if (grid == null)
                {
                    // without the grid: every triangle whose box, a tolerance wider, holds the point, which is no other answer
                    bool met = false;
                    for (int i = 0; i < triangles.Count && !met; i++)
                    {
                        var (from, to) = Box(triangles[i]);
                        met = Vector3.Clamp(p, from, to) == p && Fits(triangles[i], p, n);
                    }
                    if (!met) return false;
                    continue;
                }
                if (!grid.TryGetValue((Cell(p.X), Cell(p.Y), Cell(p.Z)), out List<int>? near)) return false;
                bool found = false;
                foreach (int i in near)
                    if (Fits(triangles[i], p, n)) { found = true; break; }
                if (!found) return false;
            }
            return true;
        }
    }

    /// <summary>The box of a triangle, a tolerance wider on every side.</summary>
    static (Vector3 From, Vector3 To) Box(in Triangle t) =>
        (Vector3.Min(t.A, Vector3.Min(t.B, t.C)) - new Vector3(ToleranceMm), Vector3.Max(t.A, Vector3.Max(t.B, t.C)) + new Vector3(ToleranceMm));

    /// <summary>Whether the triangle passes within the tolerance of <paramref name="p"/> with the normal <paramref name="n"/> there.</summary>
    static bool Fits(in Triangle t, Vector3 p, Vector3 n)
    {
        Vector3 face = Vector3.Cross(t.B - t.A, t.C - t.A);
        Vector3 q = Nearest(p, t.A, t.B, t.C);
        if (Vector3.DistanceSquared(p, q) > ToleranceMm * ToleranceMm) return false;
        // the normal the surface has there
        float area = face.LengthSquared();
        float v = area > 0 ? Vector3.Dot(Vector3.Cross(q - t.A, t.C - t.A), face) / area : 0, w = area > 0 ? Vector3.Dot(Vector3.Cross(t.B - t.A, q - t.A), face) / area : 0;
        Vector3 there = t.Na * (1 - v - w) + t.Nb * v + t.Nc * w;
        return Vector3.Dot(Vector3.Normalize(there), n) >= SameNormal;
    }

    /// <summary>The point of a triangle nearest to <paramref name="p"/>.</summary>
    static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        return va + vb + vc is var sum && sum != 0 ? a + ab * (vb / sum) + ac * (vc / sum) : a;
    }
}
