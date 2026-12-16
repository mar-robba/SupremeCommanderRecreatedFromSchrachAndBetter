using System.Numerics;
using Rts.Sim.Data;

namespace Rts.Client.Rendering;

/// <summary>
/// (owner session 2026-12-16) The collision boxes of every unit, fitted to its drawn 3D model (combat.md "Hitboxes",
/// rendering.md "Hitboxes from the models"). <c>--export-hitboxes [FILE]</c> writes <c>data/hitboxes.json</c>
/// (<see cref="HitboxFile.Write"/>), which the sim loads with the blueprints; <c>HitboxFitTests</c> fails while the
/// file differs from what the models give, so a changed model means re-running the export.
/// The fit: the body and the turret at each pivot (barrel parts left out: a barrel is no target), the faces above the
/// ground or the waterline (y ≥ 0), sampled onto a grid of <see cref="Cells"/> cells along the longest side and filled
/// column by column; then a box around the cells, trimmed at each end (not the bottom, so legs reach the ground) while
/// its end slabs are thin protrusions (untagged barrels, antennas, masts); a unit at least <see cref="SplitFrom"/> long
/// or wide tries 2-3 boxes split along Y, Z or X and keeps a split that fills clearly less volume; a part never trims
/// at its seam, so every cell next to a seam stays in one of the two boxes. Client only: plain floats, the file is the
/// data the sim reads.
/// </summary>
public static class HitboxFit
{
    /// <summary>Grid cells along the model's longest side.</summary>
    public const int Cells = 32;
    /// <summary>An end slab holding fewer occupied cells than this share of the fullest slab on its axis is a protrusion...</summary>
    public const float TrimSlab = 0.12f;
    /// <summary>...trimmed while the cells cut at that end stay within this share of the part.</summary>
    public const float TrimBudget = 0.04f;
    /// <summary>Units at least this long or wide (world units, model X or Z) try more than one box.</summary>
    public const float SplitFrom = 5f;
    /// <summary>A split is kept when its boxes fill at most this share of the volume of the one box they replace.</summary>
    public const float SplitGain = 0.8f;
    /// <summary>Each part of a split holds at least this share of the unit's occupied cells.</summary>
    public const float MinPart = 0.10f;
    public const int MaxBoxes = 3;
    /// <summary>A face on a cell plane (a split or a trim) reaches this far past it, so neighbouring boxes overlap and
    /// the file's rounding to 0.01 never opens a gap between them (the air staging's aim point sat on such a seam).</summary>
    public const float SeamOverlap = 0.02f;

    /// <summary><c>--export-hitboxes [FILE]</c>: fits every unit, writes the file (default data/hitboxes.json), no window.</summary>
    public static bool TryExport(string[] args)
    {
        if (args.Length is < 1 or > 2 || args[0] != "--export-hitboxes") return false;
        string path = args.Length == 2 ? Path.GetFullPath(args[1]) : HitboxFile.PathFor(DataPaths.UnitBlueprintDir);
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var all = FitAll(db);
        File.WriteAllText(path, HitboxFile.Write(all));
        int multi = all.Values.Count(b => b.Length > 1);
        Console.WriteLine($"Hitboxes of {all.Count} units written to {path} ({multi} with 2-3 boxes)");
        return true;
    }

    /// <summary>The boxes of every base blueprint (enhancement variants, ids with '+', inherit their base unit's).</summary>
    public static Dictionary<string, HitboxBlueprint[]> FitAll(BlueprintDb db)
    {
        var r = new Dictionary<string, HitboxBlueprint[]>(StringComparer.Ordinal);
        foreach (var bp in db.All)
            if (!bp.Id.Contains('+')) r[bp.Id] = Fit(bp);
        return r;
    }

    public static HitboxBlueprint[] Fit(UnitBlueprint bp) => Fit(Triangles(UnitModels.Builders(bp)));

    /// <summary>The model's triangles in model space (three points each): the body, the turret at every pivot, without
    /// barrel parts (<see cref="RigChannel.Pitch"/> / <see cref="RigChannel.Recoil"/>).</summary>
    public static List<Vector3> Triangles(UnitModels.ModelBuilders m)
    {
        var tris = new List<Vector3>();
        Add(tris, m.Body, Vector3.Zero);
        if (m.Turret != null)
            foreach (var pv in m.Pivots.Length > 0 ? m.Pivots : [Vector3.Zero]) Add(tris, m.Turret, pv);
        return tris;
    }

    private static void Add(List<Vector3> tris, MeshBuilder b, Vector3 off)
    {
        var barrel = new bool[b.VertexCount];
        if (b.Parts != null)
            foreach (var pm in b.Parts)
                if (pm.Channel is RigChannel.Pitch or RigChannel.Recoil)
                    for (int i = pm.V0; i < pm.V1; i++) barrel[i] = true;
        var p = b.Positions;
        var idx = b.Indices;
        for (int t = 0; t + 2 < idx.Count; t += 3)
        {
            int a = idx[t], c = idx[t + 1], d = idx[t + 2];
            if (barrel[a] || barrel[c] || barrel[d]) continue;
            tris.Add(p[a] + off); tris.Add(p[c] + off); tris.Add(p[d] + off);
        }
    }

    /// <summary>Fits 1-<see cref="MaxBoxes"/> boxes to the triangles (three points each, model space); empty = nothing
    /// above the ground.</summary>
    public static HitboxBlueprint[] Fit(IReadOnlyList<Vector3> tris)
    {
        var g = Grid.Build(tris);
        if (g == null) return [];
        var one = g.FitPart(g.Whole());
        if (one.Cells == 0) return [];
        var parts = new List<Part> { one };
        if (MathF.Max(g.Extent.X, g.Extent.Z) >= SplitFrom)
        {
            int min = (int)MathF.Ceiling(MinPart * one.Cells);
            while (parts.Count < MaxBoxes)
            {
                int bestI = -1;
                (Part A, Part B) best = default;
                float bestGain = SplitGain;
                for (int i = 0; i < parts.Count; i++)
                {
                    if (!g.BestSplit(parts[i], min, out var s)) continue;
                    float gain = (s.A.Volume + s.B.Volume) / parts[i].Volume;
                    if (gain <= bestGain) { bestGain = gain; bestI = i; best = s; }
                }
                if (bestI < 0) break;
                parts[bestI] = best.A;
                parts.Insert(bestI + 1, best.B);
            }
        }
        var r = new HitboxBlueprint[parts.Count];
        for (int i = 0; i < r.Length; i++)
        {
            var (mn, mx) = g.Tight(parts[i]);
            r[i] = new HitboxBlueprint { Size = mx - mn, Offset = (mn + mx) * 0.5f };
        }
        return r;
    }

    /// <summary>A box of grid cells [Lo, Hi) per axis, the occupied cells in it, its volume (world units³) and its
    /// seams (bit axis·2 + end, end 0 = low: a face made by a split, never trimmed).</summary>
    internal readonly record struct Part(int X0, int X1, int Y0, int Y1, int Z0, int Z1, int Cells, float Volume, int Seams = 0)
    {
        public bool Seam(int axis, int end) => (Seams >> (axis * 2 + end) & 1) != 0;
        public int Lo(int axis) => axis == 0 ? X0 : axis == 1 ? Y0 : Z0;
        public int Hi(int axis) => axis == 0 ? X1 : axis == 1 ? Y1 : Z1;
        public Part With(int axis, int lo, int hi) => axis switch
        {
            0 => this with { X0 = lo, X1 = hi },
            1 => this with { Y0 = lo, Y1 = hi },
            _ => this with { Z0 = lo, Z1 = hi },
        };
    }

    /// <summary>The occupancy grid of one model and its sample points.</summary>
    private sealed class Grid
    {
        public Vector3 Origin, Extent;
        public float Cell;
        public int Nx, Ny, Nz;
        private bool[] _occ = [];
        private int[] _sum = [];      // summed-volume table, (Nx+1)·(Ny+1)·(Nz+1)
        private List<Vector3> _pts = [];

        public static Grid? Build(IReadOnlyList<Vector3> tris)
        {
            var mn = new Vector3(float.MaxValue);
            var mx = new Vector3(float.MinValue);
            int above = 0;
            for (int i = 0; i < tris.Count; i++)
            {
                var p = tris[i];
                if (p.Y < 0) p.Y = 0;
                mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
                if (tris[i].Y > 0) above++;
            }
            if (above == 0) return null;
            var g = new Grid { Origin = mn, Extent = mx - mn };
            float maxDim = MathF.Max(g.Extent.X, MathF.Max(g.Extent.Y, g.Extent.Z));
            if (maxDim <= 0) return null;
            g.Cell = maxDim / Cells;
            g.Nx = Math.Max(1, (int)MathF.Ceiling(g.Extent.X / g.Cell));
            g.Ny = Math.Max(1, (int)MathF.Ceiling(g.Extent.Y / g.Cell));
            g.Nz = Math.Max(1, (int)MathF.Ceiling(g.Extent.Z / g.Cell));
            g._occ = new bool[g.Nx * g.Ny * g.Nz];
            g.Sample(tris);
            g.FillColumns();
            g.BuildSums();
            return g;
        }

        private int Id(int x, int y, int z) => (x * Ny + y) * Nz + z;

        private (int, int, int) CellOf(Vector3 p) => (
            Math.Clamp((int)((p.X - Origin.X) / Cell), 0, Nx - 1),
            Math.Clamp((int)((p.Y - Origin.Y) / Cell), 0, Ny - 1),
            Math.Clamp((int)((p.Z - Origin.Z) / Cell), 0, Nz - 1));

        /// <summary>Points on every triangle at a spacing below half a cell; those below y = 0 are dropped.</summary>
        private void Sample(IReadOnlyList<Vector3> tris)
        {
            float step = Cell * 0.45f;
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                Vector3 a = tris[t], b = tris[t + 1], c = tris[t + 2];
                float edge = MathF.Max(Vector3.Distance(a, b), MathF.Max(Vector3.Distance(b, c), Vector3.Distance(c, a)));
                int n = Math.Clamp((int)MathF.Ceiling(edge / step), 1, 4 * Cells);
                for (int i = 0; i <= n; i++)
                    for (int j = 0; i + j <= n; j++)
                    {
                        var p = a + (b - a) * (i / (float)n) + (c - a) * (j / (float)n);
                        if (p.Y < 0) continue;
                        _pts.Add(p);
                        var (x, y, z) = CellOf(p);
                        _occ[Id(x, y, z)] = true;
                    }
            }
        }

        /// <summary>Each XZ column solid from its lowest to its highest surface cell (closed shells become solids).</summary>
        private void FillColumns()
        {
            for (int x = 0; x < Nx; x++)
                for (int z = 0; z < Nz; z++)
                {
                    int lo = -1, hi = -1;
                    for (int y = 0; y < Ny; y++)
                        if (_occ[Id(x, y, z)]) { if (lo < 0) lo = y; hi = y; }
                    for (int y = lo + 1; y < hi; y++) _occ[Id(x, y, z)] = true;
                }
        }

        private int S(int x, int y, int z) => _sum[(x * (Ny + 1) + y) * (Nz + 1) + z];

        private void BuildSums()
        {
            _sum = new int[(Nx + 1) * (Ny + 1) * (Nz + 1)];
            for (int x = 1; x <= Nx; x++)
                for (int y = 1; y <= Ny; y++)
                    for (int z = 1; z <= Nz; z++)
                        _sum[(x * (Ny + 1) + y) * (Nz + 1) + z] = (_occ[Id(x - 1, y - 1, z - 1)] ? 1 : 0)
                            + S(x - 1, y, z) + S(x, y - 1, z) + S(x, y, z - 1)
                            - S(x - 1, y - 1, z) - S(x - 1, y, z - 1) - S(x, y - 1, z - 1)
                            + S(x - 1, y - 1, z - 1);
        }

        private int Count(int x0, int x1, int y0, int y1, int z0, int z1)
        {
            if (x0 >= x1 || y0 >= y1 || z0 >= z1) return 0;
            return S(x1, y1, z1) - S(x0, y1, z1) - S(x1, y0, z1) - S(x1, y1, z0)
                 + S(x0, y0, z1) + S(x0, y1, z0) + S(x1, y0, z0) - S(x0, y0, z0);
        }

        private int Count(Part p) => Count(p.X0, p.X1, p.Y0, p.Y1, p.Z0, p.Z1);

        /// <summary>Occupied cells of the slab <paramref name="k"/> on <paramref name="axis"/> inside <paramref name="p"/>.</summary>
        private int Slab(Part p, int axis, int k) => Count(p.With(axis, k, k + 1));

        public Part Whole() => new(0, Nx, 0, Ny, 0, Nz, 0, 0);

        /// <summary>The part shrunk to its occupied cells, then trimmed of its thin end slabs (combat.md "Hitboxes"):
        /// not the bottom, not a seam, at most <see cref="TrimBudget"/> of the part's cells per end.</summary>
        public Part FitPart(Part p)
        {
            p = Shrink(p);
            int total = Count(p);
            if (total == 0) return p with { Cells = 0, Volume = 0 };
            Span<int> cut = stackalloc int[6];
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int axis = 0; axis < 3; axis++)
                {
                    int lo = p.Lo(axis), hi = p.Hi(axis);
                    if (hi - lo < 3) continue;
                    int full = 0;
                    for (int k = lo; k < hi; k++) full = Math.Max(full, Slab(p, axis, k));
                    for (int end = 0; end < 2; end++)
                    {
                        if (axis == 1 && end == 0) continue; // the bottom stays: legs and hulls reach the ground
                        if (p.Seam(axis, end)) continue;     // the cells past a seam belong to this part or no one
                        int k = end == 0 ? p.Lo(axis) : p.Hi(axis) - 1;
                        if (p.Hi(axis) - p.Lo(axis) < 3) break;
                        int n = Slab(p, axis, k);
                        if (n >= TrimSlab * full || cut[axis * 2 + end] + n > TrimBudget * total) continue;
                        cut[axis * 2 + end] += n;
                        p = end == 0 ? p.With(axis, k + 1, p.Hi(axis)) : p.With(axis, p.Lo(axis), k);
                        p = Shrink(p);
                        changed = true;
                    }
                }
            }
            // The volume compares splits: the cell box (Tight is the final, closer box, too slow for every candidate).
            float vol = (p.X1 - p.X0) * (p.Y1 - p.Y0) * (p.Z1 - p.Z0) * Cell * Cell * Cell;
            return p with { Cells = Count(p), Volume = vol };
        }

        /// <summary>Drops empty end slabs.</summary>
        private Part Shrink(Part p)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                int lo = p.Lo(axis), hi = p.Hi(axis);
                while (lo < hi && Slab(p.With(axis, lo, hi), axis, lo) == 0) lo++;
                while (hi > lo && Slab(p.With(axis, lo, hi), axis, hi - 1) == 0) hi--;
                p = p.With(axis, lo, hi);
            }
            return p;
        }

        /// <summary>The best 2-way split of <paramref name="p"/> (least summed volume; ties: Y, then Z, then X), each part
        /// holding at least <paramref name="min"/> occupied cells; the two halves never trim at their seam.</summary>
        public bool BestSplit(Part p, int min, out (Part A, Part B) best)
        {
            best = default;
            float bestVol = float.MaxValue;
            foreach (int axis in (ReadOnlySpan<int>)[1, 2, 0])
                for (int k = p.Lo(axis) + 1; k < p.Hi(axis); k++)
                {
                    var a = p.With(axis, p.Lo(axis), k) with { Seams = p.Seams | 1 << (axis * 2 + 1) };
                    var b = p.With(axis, k, p.Hi(axis)) with { Seams = p.Seams | 1 << (axis * 2) };
                    if (Count(a) < min || Count(b) < min) continue;
                    var fa = FitPart(a);
                    var fb = FitPart(b);
                    float v = fa.Volume + fb.Volume;
                    if (v < bestVol) { bestVol = v; best = (fa, fb); }
                }
            return bestVol < float.MaxValue;
        }

        /// <summary>The part's box in model space: a face where geometry goes on past the part (a trim or a split) stays
        /// on the cell plane (+ <see cref="SeamOverlap"/>), so split boxes meet with no gap; the other faces close on the outermost sample point.</summary>
        public (Vector3 Min, Vector3 Max) Tight(Part p)
        {
            var mn = new Vector3(float.MaxValue);
            var mx = new Vector3(float.MinValue);
            foreach (var pt in _pts)
            {
                var (x, y, z) = CellOf(pt);
                if (x < p.X0 || x >= p.X1 || y < p.Y0 || y >= p.Y1 || z < p.Z0 || z >= p.Z1) continue;
                mn = Vector3.Min(mn, pt); mx = Vector3.Max(mx, pt);
            }
            if (mn.X > mx.X) return (Vector3.Zero, Vector3.Zero);
            var lo = Origin + new Vector3(p.X0, p.Y0, p.Z0) * Cell;
            var hi = Origin + new Vector3(p.X1, p.Y1, p.Z1) * Cell;
            const float o = SeamOverlap;
            if (p.X0 > 0 && Count(p.With(0, p.X0 - 1, p.X0)) > 0) mn.X = lo.X - o;
            if (p.X1 < Nx && Count(p.With(0, p.X1, p.X1 + 1)) > 0) mx.X = hi.X + o;
            if (p.Y0 > 0 && Count(p.With(1, p.Y0 - 1, p.Y0)) > 0) mn.Y = lo.Y - o;
            if (p.Y1 < Ny && Count(p.With(1, p.Y1, p.Y1 + 1)) > 0) mx.Y = hi.Y + o;
            if (p.Z0 > 0 && Count(p.With(2, p.Z0 - 1, p.Z0)) > 0) mn.Z = lo.Z - o;
            if (p.Z1 < Nz && Count(p.With(2, p.Z1, p.Z1 + 1)) > 0) mx.Z = hi.Z + o;
            return (mn, mx);
        }
    }
}
