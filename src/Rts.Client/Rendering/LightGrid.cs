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

    /// <summary>Brightness at the light's own position.</summary>
    public readonly float Luma => Color.X * 0.3f + Color.Y * 0.59f + Color.Z * 0.11f;
    /// <summary>Ranking key of <see cref="LightGrid.Select"/>: brightness times the radius.</summary>
    public readonly float Strength => Luma * Radius;
}

/// <summary>
/// (V7) Pure maths of the dynamic light grid (no raylib, <c>LightGridTests</c>): the ground rectangle the grid covers
/// (<see cref="ViewBounds"/>), the cap of <see cref="MaxLights"/> strongest lights touching it (<see cref="Select"/>),
/// and the binning into <see cref="Cells"/> × <see cref="Cells"/> world-XZ cells with at most <see cref="PerCell"/>
/// lights per cell (<see cref="Bin"/>). <see cref="Lights"/> uploads the result as two float textures
/// read by the <c>lights</c> shader chunk.
/// </summary>
public static class LightGrid
{
    public const int MaxLights = 256;
    /// <summary>The only place of the grid's two sizes: as text, because the shader is a constant text and takes them from
    /// here. <see cref="PerCell"/> is a multiple of 4 (four indices per texel). More room was measured
    /// in R1 and costs too much with 256 lights (table: rendering.md "Dynamic point lights").</summary>
    public const string CellsText = "32", PerCellText = "8";
    public static readonly int Cells = int.Parse(CellsText), PerCell = int.Parse(PerCellText);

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

    /// <summary>Bins <paramref name="lights"/> into <paramref name="cells"/>² cells over [min, max]:
    /// <paramref name="index"/>[cell * perCell + k] = the k-th light of the cell (-1 = none), cell = z * cells + x;
    /// <paramref name="counts"/>[cell] = how many. A cell touched by more than <paramref name="perCell"/> lights keeps those
    /// that give the most light <b>inside it</b> (brightness × <see cref="Falloff"/> at the cell's nearest point, height
    /// ignored), most first, input order on ties. So what a cell leaves out adds, anywhere in it, no more than the least it
    /// keeps, and neighbouring cells differ by little on their border. Until R1 the lights' global strength decided:
    /// neighbours then left out different lights at full value and lit ground showed the cells' straight edges.
    /// <paramref name="scores"/>: scratch as long as <paramref name="index"/>. Returns how many (cell, light) pairs found no
    /// room.</summary>
    public static int Bin(ReadOnlySpan<PointLight> lights, Vector2 min, Vector2 max, int cells, int perCell, Span<float> index, Span<byte> counts, Span<float> scores)
    {
        index[..(cells * cells * perCell)].Fill(-1f);
        counts[..(cells * cells)].Clear();
        var size = Vector2.Max(max - min, new Vector2(1e-3f));
        var cell = size / cells;
        int dropped = 0;
        for (int i = 0; i < lights.Length; i++)
        {
            ref readonly var l = ref lights[i];
            var c = new Vector2(l.Pos.X, l.Pos.Z);
            float luma = l.Luma, r2 = l.Radius * l.Radius;
            int x0 = Math.Max(0, (int)MathF.Floor((c.X - l.Radius - min.X) / cell.X));
            int x1 = Math.Min(cells - 1, (int)MathF.Floor((c.X + l.Radius - min.X) / cell.X));
            int z0 = Math.Max(0, (int)MathF.Floor((c.Y - l.Radius - min.Y) / cell.Y));
            int z1 = Math.Min(cells - 1, (int)MathF.Floor((c.Y + l.Radius - min.Y) / cell.Y));
            for (int z = z0; z <= z1; z++)
            {
                float cz = min.Y + z * cell.Y, dz = c.Y - Math.Clamp(c.Y, cz, cz + cell.Y);
                for (int x = x0; x <= x1; x++)
                {
                    float cx = min.X + x * cell.X, dx = c.X - Math.Clamp(c.X, cx, cx + cell.X);
                    float d2 = dx * dx + dz * dz; // to the cell's nearest point
                    if (d2 >= r2) continue;
                    float score = luma * Falloff(d2, l.Radius);
                    int k = z * cells + x, first = k * perCell, n = counts[k];
                    if (n == perCell)
                    {
                        dropped++;
                        if (score <= scores[first + n - 1]) continue;
                        n--; // the least of the cell makes room
                    }
                    else counts[k]++;
                    int at = first + n;
                    for (; at > first && scores[at - 1] < score; at--)
                    {
                        scores[at] = scores[at - 1];
                        index[at] = index[at - 1];
                    }
                    scores[at] = score;
                    index[at] = i;
                }
            }
        }
        return dropped;
    }

    /// <summary>The shader's falloff (<see cref="Shaders.LightsFs"/>) at squared distance <paramref name="d2"/>.</summary>
    public static float Falloff(float d2, float radius)
    {
        float q = d2 / (radius * radius);
        return q >= 1f ? 0f : (1f - q) * (1f - q);
    }

    /// <summary>Brightness the shader sums at <paramref name="p"/> from the lights of <paramref name="cell"/> (without the
    /// normal term, as for smoke).</summary>
    public static float LightAt(Vector3 p, int cell, ReadOnlySpan<PointLight> lights, ReadOnlySpan<float> index, int perCell)
    {
        float sum = 0f;
        for (int k = 0; k < perCell; k++)
        {
            int i = (int)index[cell * perCell + k];
            if (i < 0) break;
            sum += lights[i].Luma * Falloff(Vector3.DistanceSquared(lights[i].Pos, p), lights[i].Radius);
        }
        return sum;
    }

    /// <summary>How well the per-cell cap hides: <c>Largest</c> / <c>Mean</c> step of the summed brightness across a border
    /// between two cells, on the ground (<paramref name="height"/>), 4 points per border; the mean is over the borders of
    /// full cells. 0 when no cell drops a light. Screenshot line and <c>LightGridTests</c>; not called while playing.</summary>
    public static (float Largest, float Mean, int FullCells) BorderSteps(ReadOnlySpan<PointLight> lights, Vector2 min, Vector2 max,
        int cells, int perCell, ReadOnlySpan<float> index, ReadOnlySpan<byte> counts, Func<float, float, float> height)
    {
        float largest = 0f, total = 0f;
        int borders = 0, full = 0;
        var cell = (max - min) / cells;
        for (int z = 0; z < cells; z++)
            for (int x = 0; x < cells; x++)
            {
                int a = z * cells + x;
                if (counts[a] == perCell) full++;
                for (int side = 0; side < 2; side++)
                {
                    if ((side == 0 ? x : z) == cells - 1) continue;
                    int b = side == 0 ? a + 1 : a + cells;
                    if (counts[a] < perCell && counts[b] < perCell) continue;
                    float step = 0f;
                    for (int s = 0; s < 4; s++)
                    {
                        float t = (s + 0.5f) / 4f;
                        var g = min + (side == 0 ? new Vector2(x + 1, z + t) : new Vector2(x + t, z + 1)) * cell;
                        var p = new Vector3(g.X, height(g.X, g.Y), g.Y);
                        step = MathF.Max(step, MathF.Abs(LightAt(p, a, lights, index, perCell) - LightAt(p, b, lights, index, perCell)));
                    }
                    largest = MathF.Max(largest, step);
                    total += step;
                    borders++;
                }
            }
        return (largest, borders > 0 ? total / borders : 0f, full);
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
