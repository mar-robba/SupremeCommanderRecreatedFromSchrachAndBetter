using System.Numerics;

namespace Rts.Client.Rendering;

/// <summary>(V7) A point light of the dynamic light grid: world position, radius of influence (the light is 0 at
/// <see cref="Radius"/>) and colour premultiplied by its intensity (display-encoded, like every world shader colour).</summary>
public struct PointLight
{
    public Vector3 Pos;
    public float Radius;
    public Vector3 Color;

    public PointLight(Vector3 pos, float radius, Vector3 color) { Pos = pos; Radius = radius; Color = color; }

    /// <summary>Ranking key of <see cref="LightGrid.Select"/>: brightness times the radius.</summary>
    public readonly float Strength => (Color.X * 0.3f + Color.Y * 0.59f + Color.Z * 0.11f) * Radius;
}

/// <summary>
/// (V7) Pure maths of the dynamic light grid (no raylib, <c>LightGridTests</c>): the ground rectangle the grid covers
/// (<see cref="ViewBounds"/>), the cap of <see cref="MaxLights"/> strongest lights touching it (<see cref="Select"/>),
/// and the binning into <see cref="Cells"/> × <see cref="Cells"/> world-XZ cells with at most <see cref="PerCell"/>
/// lights per cell, strongest first (<see cref="Bin"/>). <see cref="Lights"/> uploads the result as two float textures
/// read by the <c>lights</c> shader chunk.
/// </summary>
public static class LightGrid
{
    public const int MaxLights = 256, Cells = 32, PerCell = 8;

    /// <summary>Brightness of a timed light at <paramref name="age"/> of <paramref name="life"/> seconds: a fast rise over
    /// the first 8 % (no pop), then a quadratic fall to 0, so lights fade with the effect that made them.</summary>
    public static float Fade(float age, float life)
    {
        if (life <= 0 || age >= life || age < 0) return 0f;
        float t = age / life;
        if (t < 0.08f) return t / 0.08f;
        float u = 1f - (t - 0.08f) / 0.92f;
        return u * u;
    }

    /// <summary>True when the circle (xz, r) overlaps the rectangle [min, max].</summary>
    public static bool Touches(Vector2 c, float r, Vector2 min, Vector2 max)
    {
        float dx = MathF.Max(0f, MathF.Max(min.X - c.X, c.X - max.X));
        float dz = MathF.Max(0f, MathF.Max(min.Y - c.Y, c.Y - max.Y));
        return dx * dx + dz * dz < r * r;
    }

    /// <summary>Copies into <paramref name="dst"/> the lights of <paramref name="src"/> that touch [min, max], strongest
    /// first, at most <c>dst.Length</c> (≤ <see cref="MaxLights"/>). <paramref name="keys"/> and <paramref name="order"/>
    /// are scratch of at least <c>src.Length</c>. Returns the count.</summary>
    public static int Select(ReadOnlySpan<PointLight> src, Vector2 min, Vector2 max, Span<PointLight> dst, Span<float> keys, Span<int> order)
    {
        int n = 0;
        for (int i = 0; i < src.Length; i++)
        {
            ref readonly var l = ref src[i];
            if (l.Radius <= 0f || l.Strength <= 1e-4f || !Touches(new Vector2(l.Pos.X, l.Pos.Z), l.Radius, min, max)) continue;
            keys[n] = -l.Strength - i * 1e-9f; // descending strength; the tiny index term keeps ties in input order
            order[n++] = i;
        }
        keys[..n].Sort(order[..n]);
        int count = Math.Min(n, dst.Length);
        for (int k = 0; k < count; k++) dst[k] = src[order[k]];
        return count;
    }

    /// <summary>Bins <paramref name="lights"/> (already strongest first) into <paramref name="cells"/>² cells over
    /// [min, max]: <paramref name="index"/>[cell * perCell + k] = the k-th light of the cell (-1 = none), cell = z * cells
    /// + x; <paramref name="counts"/>[cell] = how many. A light goes into every cell its circle touches while the cell
    /// has room, so each cell keeps its <paramref name="perCell"/> strongest.</summary>
    public static void Bin(ReadOnlySpan<PointLight> lights, Vector2 min, Vector2 max, int cells, int perCell, Span<float> index, Span<byte> counts)
    {
        index[..(cells * cells * perCell)].Fill(-1f);
        counts[..(cells * cells)].Clear();
        var size = Vector2.Max(max - min, new Vector2(1e-3f));
        var cell = size / cells;
        for (int i = 0; i < lights.Length; i++)
        {
            ref readonly var l = ref lights[i];
            var c = new Vector2(l.Pos.X, l.Pos.Z);
            int x0 = Math.Max(0, (int)MathF.Floor((c.X - l.Radius - min.X) / cell.X));
            int x1 = Math.Min(cells - 1, (int)MathF.Floor((c.X + l.Radius - min.X) / cell.X));
            int z0 = Math.Max(0, (int)MathF.Floor((c.Y - l.Radius - min.Y) / cell.Y));
            int z1 = Math.Min(cells - 1, (int)MathF.Floor((c.Y + l.Radius - min.Y) / cell.Y));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int k = z * cells + x;
                    if (counts[k] >= perCell) continue;
                    var cmin = min + new Vector2(x, z) * cell;
                    if (!Touches(c, l.Radius, cmin, cmin + cell)) continue;
                    index[k * perCell + counts[k]++] = i;
                }
        }
    }

    /// <summary>The ground rectangle the grid covers: the four screen-corner rays (from <paramref name="invViewProj"/>,
    /// row-vector System.Numerics convention) cut the planes y = <paramref name="yLow"/> and y = <paramref name="yHigh"/>;
    /// a ray that misses a plane (above the horizon) or reaches past <paramref name="maxDist"/> stops at that distance.
    /// Clamped to [<paramref name="clampMin"/>, <paramref name="clampMax"/>] (the map with a margin).</summary>
    public static (Vector2 Min, Vector2 Max) ViewBounds(Matrix4x4 invViewProj, Vector3 camPos, float yLow, float yHigh, float maxDist, Vector2 clampMin, Vector2 clampMax)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        Span<Vector2> corners = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
        foreach (var s in corners)
        {
            var far = Vector4.Transform(new Vector4(s.X, s.Y, 1f, 1f), invViewProj);
            var dir = new Vector3(far.X, far.Y, far.Z) / far.W - camPos;
            float len = dir.Length();
            if (len < 1e-5f) continue;
            dir /= len;
            for (int pl = 0; pl < 2; pl++)
            {
                float y = pl == 0 ? yLow : yHigh;
                float t = MathF.Abs(dir.Y) > 1e-5f ? (y - camPos.Y) / dir.Y : -1f;
                if (t < 0f || t > maxDist) t = maxDist;
                var p = camPos + dir * t;
                min = Vector2.Min(min, new Vector2(p.X, p.Z));
                max = Vector2.Max(max, new Vector2(p.X, p.Z));
            }
        }
        min = Vector2.Clamp(min, clampMin, clampMax);
        max = Vector2.Clamp(max, clampMin, clampMax);
        return (min, Vector2.Max(max, min + new Vector2(1f)));
    }
}
