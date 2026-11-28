using System.Numerics;

namespace Rts.Client.Rendering.Materials;

/// <summary>
/// (V3) Baked ambient occlusion of a unit mesh, pure (no GL): per vertex, <see cref="Rays"/> fixed cosine-weighted rays
/// over the normal's hemisphere against the mesh's own triangles, rasterised into a voxel grid of
/// <see cref="GridCells"/> cells along the longest side (each triangle sampled at half-cell spacing in rows along its
/// longest edge; a ray marches the grid in 0.7-cell steps up to the occlusion radius; a hit counts 1 - t / radius). Voxels within 0.9 cell of the vertex's own tangent plane never
/// occlude (the face itself, coplanar neighbours), so a flat face stays open and a joint (a box standing on a plate,
/// a turret ring in a hull) darkens. Vertices sharing (half-cell position, normal) are baked once, the unique ones in
/// parallel chunks (Release: 349 models 0.85 ms each on 16 threads). Built with the model
/// (<see cref="MeshBuilder.BakeAo"/>, only with unit materials on), so it is cached and lazy like the model.
/// </summary>
public static class UnitAo
{
    public const int Rays = 32;
    public const int GridCells = 32;

    private static readonly Vector3[] Dirs = MakeDirs();

    /// <summary>Occlusion radius for a model whose longest side is <paramref name="maxDim"/> world units.</summary>
    public static float RadiusFor(float maxDim) => Math.Clamp(maxDim * 0.3f, 0.25f, 3f);

    /// <summary>Cosine-weighted directions around +Z (a Fibonacci spiral: even, fixed, no random state).</summary>
    private static Vector3[] MakeDirs()
    {
        var d = new Vector3[Rays];
        float golden = MathF.PI * (3f - MathF.Sqrt(5f));
        for (int i = 0; i < Rays; i++)
        {
            float u = (i + 0.5f) / Rays, r = MathF.Sqrt(u), phi = i * golden;
            d[i] = new Vector3(r * MathF.Cos(phi), r * MathF.Sin(phi), MathF.Sqrt(1f - u));
        }
        return d;
    }

    /// <summary>Occlusion 0 (open) .. 1 (closed) of every vertex of an indexed triangle mesh. The unique
    /// (position, normal) pairs are marched in parallel chunks (client code; each pair is independent, so the result
    /// does not depend on the thread count).</summary>
    public static float[] Bake(ReadOnlySpan<Vector3> pos, ReadOnlySpan<Vector3> nrm, ReadOnlySpan<ushort> idx, float radius)
    {
        var occl = new float[pos.Length];
        if (pos.Length == 0 || idx.Length < 3) return occl;
        var lo = new Vector3(float.MaxValue);
        var hi = new Vector3(float.MinValue);
        foreach (var p in pos) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        var ext = hi - lo;
        float cell = MathF.Max(1e-3f, MathF.Max(ext.X, MathF.Max(ext.Y, ext.Z)) / GridCells);
        lo -= new Vector3(cell);
        float inv = 1f / cell;
        var g = new Grid((int)(ext.X * inv) + 3, (int)(ext.Y * inv) + 3, (int)(ext.Z * inv) + 3);
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();

        // Rasterise each triangle at half-cell spacing (grid coordinates), in rows parallel to its longest edge so a
        // long thin triangle costs its area, not its longest edge squared.
        for (int t = 0; t + 2 < idx.Length; t += 3)
        {
            Vector3 a = (pos[idx[t]] - lo) * inv, b = (pos[idx[t + 1]] - lo) * inv, c = (pos[idx[t + 2]] - lo) * inv;
            float lab = (b - a).LengthSquared(), lbc = (c - b).LengthSquared(), lca = (a - c).LengthSquared();
            if (lbc > lab && lbc >= lca) (a, b, c) = (b, c, a);
            else if (lca > lab && lca > lbc) (a, b, c) = (c, a, b);
            var ab = b - a;
            float baseLen = ab.Length();
            float h = baseLen > 1e-6f ? Vector3.Cross(ab, c - a).Length() / baseLen : 0f;
            int rows = Math.Clamp((int)MathF.Ceiling(h * 2f), 1, 4 * GridCells);
            for (int k = 0; k <= rows; k++)
            {
                float f = k / (float)rows;
                Vector3 s0 = a + (c - a) * f, s1 = b + (c - b) * f;
                int n = Math.Clamp((int)MathF.Ceiling(baseLen * (1f - f) * 2f), 1, 4 * GridCells);
                var dv = (s1 - s0) * (1f / n);
                var p = s0;
                for (int j = 0; j <= n; j++, p += dv)
                    g.Set((int)p.X, (int)p.Y, (int)p.Z);
            }
        }
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();

        // Unique (position within half a cell, normal within ~10 degrees) pairs, baked once each: the voxel grid
        // resolves no finer, so nearby vertices of a dense mesh share one result.
        var done = new Dictionary<(int, int, int, int, int, int), int>();
        var map = new int[pos.Length];
        var up = new List<Vector3>();
        var un = new List<Vector3>();
        float q = 2f * inv;
        for (int v = 0; v < pos.Length; v++)
        {
            var p = pos[v];
            var nv = nrm[v];
            if (nv.LengthSquared() < 1e-8f) { map[v] = -1; continue; }
            nv = Vector3.Normalize(nv);
            var key = ((int)MathF.Round(p.X * q), (int)MathF.Round(p.Y * q), (int)MathF.Round(p.Z * q),
                (int)MathF.Round(nv.X * 6f), (int)MathF.Round(nv.Y * 6f), (int)MathF.Round(nv.Z * 6f));
            if (!done.TryGetValue(key, out int u)) { u = up.Count; done[key] = u; up.Add((p - lo) * inv); un.Add(nv); }
            map[v] = u;
        }
        var P = up.ToArray();
        var N = un.ToArray();
        var res = new float[P.Length];
        float rg = radius * inv;
        int chunks = (P.Length + Chunk - 1) / Chunk;
        if (P.Length >= 3 * Chunk)
            System.Threading.Tasks.Parallel.For(0, chunks, ch =>
            {
                for (int i = ch * Chunk, end = Math.Min(P.Length, i + Chunk); i < end; i++) res[i] = Occlusion(g, P[i], N[i], rg);
            });
        else
            for (int i = 0; i < P.Length; i++) res[i] = Occlusion(g, P[i], N[i], rg);
        for (int v = 0; v < pos.Length; v++) occl[v] = map[v] < 0 ? 0f : res[map[v]];
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
        RasterTicks += t1 - t0; MarchTicks += t2 - t1;
        return occl;
    }

    /// <summary>Accumulated bake time (Stopwatch ticks) of the rasterisation and of the ray march, printed by the
    /// model-build line of <c>--gallery --perf-log</c>.</summary>
    public static long RasterTicks, MarchTicks;

    private const int Chunk = 32;

    private sealed class Grid(int nx, int ny, int nz)
    {
        public readonly int Nx = nx, Ny = ny, Nz = nz;
        public readonly bool[] Solid = new bool[nx * ny * nz];

        public void Set(int x, int y, int z) => Solid[(z * Ny + y) * Nx + x] = true;
    }

    /// <summary>One vertex (grid coordinates, unit normal): <see cref="Rays"/> rays in 0.7-cell steps up to
    /// <paramref name="rg"/> cells; a hit counts 1 - t / radius, cells within 0.9 cell of the tangent plane never occlude.</summary>
    private static float Occlusion(Grid g, Vector3 p, Vector3 nv, float rg)
    {
        var tx = MathF.Abs(nv.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
        var t1 = Vector3.Normalize(Vector3.Cross(tx, nv));
        var t2 = Vector3.Cross(nv, t1);
        var o = p + nv * 0.5f;
        const float step = 0.7f, minUp = 0.9f;
        var solid = g.Solid;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz;
        float sum = 0, invR = 1f / rg;
        foreach (var d0 in Dirs)
        {
            var d = (t1 * d0.X + t2 * d0.Y + nv * d0.Z) * step;
            var r = o;
            for (float s = step; s <= rg; s += step)
            {
                r += d;
                if (r.X < 0f || r.Y < 0f || r.Z < 0f) break;
                int x = (int)r.X, y = (int)r.Y, z = (int)r.Z;
                if (x >= nx || y >= ny || z >= nz) break;
                if (!solid[(z * ny + y) * nx + x]) continue;
                if (Vector3.Dot(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - p, nv) < minUp) continue;
                sum += 1f - s * invR;
                break;
            }
        }
        return Math.Clamp(sum / Rays, 0f, 1f);
    }

    /// <summary>The occlusion packed into the fraction of texcoord2.x (the integer part = the skin code: 0 none,
    /// +(layer+1) hand skin, -(layer+1) automatic skin): |x| = code + 0.25 + 0.5 * occlusion, so the shader's
    /// <c>floor(|x| + 0.1)</c> still reads the code and a fraction below 0.2 means "no AO baked".</summary>
    public static float Pack(float code, float occlusion)
    {
        float f = 0.25f + 0.5f * Math.Clamp(occlusion, 0f, 1f);
        return code > 0.5f ? code + f : code < -0.5f ? code - f : f;
    }

    /// <summary>Inverse of <see cref="Pack"/>: (code, occlusion), occlusion 0 when none was baked.</summary>
    public static (float Code, float Occlusion) Unpack(float x)
    {
        float ax = MathF.Abs(x), code = MathF.Floor(ax + 0.1f), f = ax - code;
        float o = f < 0.2f ? 0f : Math.Clamp((f - 0.25f) * 2f, 0f, 1f);
        return (MathF.Sign(x) * code, o);
    }
}
