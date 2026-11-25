using System.Numerics;

namespace Rts.Client.Rendering.Materials;

/// <summary>
/// (V3) Baked ambient occlusion of a unit mesh, pure (no GL): per vertex, <see cref="Rays"/> fixed cosine-weighted rays
/// over the normal's hemisphere against the mesh's own triangles, rasterised into a voxel grid of
/// <see cref="GridCells"/> cells along the longest side (a ray marches the grid in 0.7-cell steps up to the
/// occlusion radius; a hit counts 1 - t / radius). Voxels within 0.9 cell of the vertex's own tangent plane never
/// occlude (the face itself, coplanar neighbours), so a flat face stays open and a joint (a box standing on a plate,
/// a turret ring in a hull) darkens. Vertices sharing position and normal are baked once. Built with the model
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

    /// <summary>Occlusion 0 (open) .. 1 (closed) of every vertex of an indexed triangle mesh.</summary>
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
        int nx = (int)(ext.X / cell) + 3, ny = (int)(ext.Y / cell) + 3, nz = (int)(ext.Z / cell) + 3;
        var solid = new bool[nx * ny * nz];
        float inv = 1f / cell;

        // Rasterise: sample each triangle at half-cell spacing.
        for (int t = 0; t + 2 < idx.Length; t += 3)
        {
            Vector3 a = pos[idx[t]], b = pos[idx[t + 1]], c = pos[idx[t + 2]];
            float e = MathF.Max((b - a).Length(), MathF.Max((c - a).Length(), (c - b).Length()));
            int n = Math.Clamp((int)MathF.Ceiling(e * inv * 2f), 1, 4 * GridCells);
            for (int i = 0; i <= n; i++)
                for (int j = 0; i + j <= n; j++)
                {
                    var p = a + (b - a) * (i / (float)n) + (c - a) * (j / (float)n);
                    int x = (int)((p.X - lo.X) * inv), y = (int)((p.Y - lo.Y) * inv), z = (int)((p.Z - lo.Z) * inv);
                    solid[(z * ny + y) * nx + x] = true;
                }
        }

        var done = new Dictionary<(int, int, int, int, int, int), float>();
        float q = 8f * inv, step = 0.7f * cell, minUp = 0.9f * cell;
        for (int v = 0; v < pos.Length; v++)
        {
            var p = pos[v];
            var nv = nrm[v];
            if (nv.LengthSquared() < 1e-8f) continue;
            nv = Vector3.Normalize(nv);
            var key = ((int)MathF.Round(p.X * q), (int)MathF.Round(p.Y * q), (int)MathF.Round(p.Z * q),
                (int)MathF.Round(nv.X * 64f), (int)MathF.Round(nv.Y * 64f), (int)MathF.Round(nv.Z * 64f));
            if (done.TryGetValue(key, out float known)) { occl[v] = known; continue; }
            var tx = MathF.Abs(nv.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
            var t1 = Vector3.Normalize(Vector3.Cross(tx, nv));
            var t2 = Vector3.Cross(nv, t1);
            var o = p + nv * (0.5f * cell);
            float sum = 0;
            foreach (var d0 in Dirs)
            {
                var d = t1 * d0.X + t2 * d0.Y + nv * d0.Z;
                for (float s = step; s <= radius; s += step)
                {
                    var r = o + d * s;
                    int x = (int)MathF.Floor((r.X - lo.X) * inv), y = (int)MathF.Floor((r.Y - lo.Y) * inv), z = (int)MathF.Floor((r.Z - lo.Z) * inv);
                    if ((uint)x >= (uint)nx || (uint)y >= (uint)ny || (uint)z >= (uint)nz) break;
                    if (!solid[(z * ny + y) * nx + x]) continue;
                    var centre = lo + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * cell;
                    if (Vector3.Dot(centre - p, nv) < minUp) continue;
                    sum += 1f - s / radius;
                    break;
                }
            }
            occl[v] = done[key] = Math.Clamp(sum / Rays, 0f, 1f);
        }
        return occl;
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
