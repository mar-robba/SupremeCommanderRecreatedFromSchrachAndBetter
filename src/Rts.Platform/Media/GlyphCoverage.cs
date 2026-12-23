// Port of stb_truetype.h v1.26 (public domain / MIT, Sean Barrett): notice in TrueTypeFont.cs.
using System.Numerics;

namespace Rts.Platform.Media;

/// <summary>The picture of a glyph as "how much of each pixel the letter covers" (0-255), exact areas, no samples.</summary>
internal static class GlyphCoverage
{
    private record struct Edge(float X0, float Y0, float X1, float Y1, bool Inverted);

    /// <summary>An edge that crosses the current row: where, how it leans, its direction and its ends.</summary>
    private record struct Active(float X, float Dx, float Dy, float Direction, float Y0, float Y1);

    /// <summary>One byte per pixel, <paramref name="w"/> × <paramref name="h"/>, the glyph's origin at (-x0, -y0).</summary>
    public static byte[] Render(List<OutlineStep> outline, float scale, int x0, int y0, int w, int h)
    {
        var pixels = new byte[w * h];
        var contours = Flatten(outline, 0.35f / scale);
        var edges = new List<Edge>();
        foreach (var points in contours)
            for (int k = 0, j = points.Count - 1; k < points.Count; j = k++)
            {
                if (points[j].Y == points[k].Y) continue;
                bool inverted = points[j].Y > points[k].Y;
                Vector2 a = inverted ? points[j] : points[k], b = inverted ? points[k] : points[j];
                edges.Add(new(a.X * scale, a.Y * -scale, b.X * scale, b.Y * -scale, inverted));
            }
        if (contours.Count == 0) return pixels;
        var sorted = edges.ToArray();
        Sort(sorted);

        var active = new List<Active>(); // the last one is stb's first
        var row = new float[w];
        var fill = new float[w + 1]; // what an edge adds to every pixel on its right
        for (int j = 0, next = 0; j < h; j++)
        {
            float top = y0 + j, bottom = top + 1.0f;
            Array.Clear(row);
            Array.Clear(fill);
            active.RemoveAll(e => e.Y1 <= top);
            for (; next < sorted.Length && sorted[next].Y0 <= bottom; next++)
            {
                var e = sorted[next];
                if (e.Y0 == e.Y1) continue;
                float dxdy = (e.X1 - e.X0) / (e.Y1 - e.Y0), x = e.X0 + dxdy * (top - e.Y0);
                x -= x0;
                active.Add(new(x, dxdy, dxdy != 0.0f ? 1.0f / dxdy : 0.0f, e.Inverted ? 1.0f : -1.0f, e.Y0, j == 0 && y0 != 0 && e.Y1 < top ? top : e.Y1));
            }
            for (int i = active.Count - 1; i >= 0; i--) Fill(row, fill, w, active[i], top);
            float sum = 0;
            for (int i = 0; i < w; i++)
            {
                sum += fill[i];
                float k = MathF.Abs(row[i] + sum) * 255 + 0.5f;
                pixels[j * w + i] = (byte)Math.Min((int)k, 255);
            }
            for (int i = 0; i < active.Count; i++) active[i] = active[i] with { X = active[i].X + active[i].Dx };
        }
        return pixels;
    }

    private static List<List<Vector2>> Flatten(List<OutlineStep> outline, float flatness)
    {
        var contours = new List<List<Vector2>>();
        float x = 0, y = 0;
        foreach (var s in outline)
        {
            if (s.Kind == OutlineKind.Move) contours.Add([]);
            if (s.Kind == OutlineKind.Curve) Tesselate(contours[^1], x, y, s.Cx, s.Cy, s.X, s.Y, flatness * flatness, 0);
            else contours[^1].Add(new(s.X, s.Y));
            (x, y) = (s.X, s.Y);
        }
        return contours;
    }

    private static void Tesselate(List<Vector2> points, float x0, float y0, float x1, float y1, float x2, float y2, float flatness2, int depth)
    {
        float mx = (x0 + 2 * x1 + x2) / 4, my = (y0 + 2 * y1 + y2) / 4;
        float dx = (x0 + x2) / 2 - mx, dy = (y0 + y2) / 2 - my;
        if (depth > 16) return;
        if (dx * dx + dy * dy > flatness2)
        {
            Tesselate(points, x0, y0, (x0 + x1) / 2.0f, (y0 + y1) / 2.0f, mx, my, flatness2, depth + 1);
            Tesselate(points, mx, my, (x1 + x2) / 2.0f, (y1 + y2) / 2.0f, x2, y2, flatness2, depth + 1);
        }
        else points.Add(new(x2, y2));
    }

    /// <summary>stb's own quicksort and insertion sort by the upper end: equal edges must end in its order, sums of floats depend on it.</summary>
    private static void Sort(Span<Edge> p)
    {
        Quick(p);
        for (int i = 1; i < p.Length; i++)
        {
            var t = p[i];
            int j = i;
            for (; j > 0 && t.Y0 < p[j - 1].Y0; j--) p[j] = p[j - 1];
            p[j] = t;
        }
    }

    private static void Quick(Span<Edge> p)
    {
        while (p.Length > 12)
        {
            int n = p.Length, m = n >> 1;
            bool c01 = p[0].Y0 < p[m].Y0, c12 = p[m].Y0 < p[n - 1].Y0;
            if (c01 != c12)
            {
                int z = p[0].Y0 < p[n - 1].Y0 == c12 ? 0 : n - 1;
                (p[z], p[m]) = (p[m], p[z]);
            }
            (p[0], p[m]) = (p[m], p[0]);
            int i = 1, j = n - 1;
            for (;; i++, j--)
            {
                while (p[i].Y0 < p[0].Y0) i++;
                while (p[0].Y0 < p[j].Y0) j--;
                if (i >= j) break;
                (p[i], p[j]) = (p[j], p[i]);
            }
            if (j < n - i) { Quick(p[..j]); p = p[i..]; }
            else { Quick(p[i..]); p = p[..j]; }
        }
    }

    private static float Trapezoid(float height, float top, float bottom) => (top + bottom) / 2.0f * height;

    /// <summary>Adds to pixel <paramref name="x"/> the part of an edge between two points that is on its left or inside it.</summary>
    private static void Clipped(Span<float> row, int x, in Active e, float x0, float y0, float x1, float y1)
    {
        if (y0 == y1 || y0 > e.Y1 || y1 < e.Y0) return;
        if (y0 < e.Y0) { x0 += (x1 - x0) * (e.Y0 - y0) / (y1 - y0); y0 = e.Y0; }
        if (y1 > e.Y1) { x1 += (x1 - x0) * (e.Y1 - y1) / (y1 - y0); y1 = e.Y1; }
        if (x0 <= x && x1 <= x) row[x] += e.Direction * (y1 - y0);
        else if (!(x0 >= x + 1 && x1 >= x + 1)) row[x] += e.Direction * (y1 - y0) * (1 - ((x0 - x) + (x1 - x)) / 2);
    }

    private static void Fill(Span<float> row, Span<float> fill, int w, in Active e, float yTop)
    {
        float yBottom = yTop + 1, x0 = e.X;
        if (e.Dx == 0)
        {
            if (x0 >= w) return;
            if (x0 >= 0) Clipped(row, (int)x0, e, x0, yTop, x0, yBottom);
            Clipped(fill, x0 >= 0 ? (int)x0 + 1 : 0, e, x0, yTop, x0, yBottom);
            return;
        }
        float dx = e.Dx, dy = e.Dy, xb = x0 + dx;
        bool startsHere = e.Y0 > yTop, endsHere = e.Y1 < yBottom;
        float xTop = startsHere ? x0 + dx * (e.Y0 - yTop) : x0, sy0 = startsHere ? e.Y0 : yTop;
        float xBottom = endsHere ? x0 + dx * (e.Y1 - yTop) : xb, sy1 = endsHere ? e.Y1 : yBottom;
        if (!(xTop >= 0 && xBottom >= 0 && xTop < w && xBottom < w))
        {
            Outside(row, w, e, x0, xb, dx, yTop, yBottom);
            return;
        }
        if ((int)xTop == (int)xBottom)
        {
            int x = (int)xTop;
            float height = (sy1 - sy0) * e.Direction;
            row[x] += Trapezoid(height, x + 1.0f - xTop, x + 1.0f - xBottom);
            fill[x + 1] += height;
            return;
        }
        if (xTop > xBottom) // mirrored, so that it always goes to the right
        {
            sy0 = yBottom - (sy0 - yTop);
            sy1 = yBottom - (sy1 - yTop);
            (sy0, sy1) = (sy1, sy0);
            (xBottom, xTop) = (xTop, xBottom);
            (dx, dy) = (-dx, -dy);
            x0 = xb;
        }
        int x1 = (int)xTop, x2 = (int)xBottom;
        float crossing = yTop + dy * (x1 + 1 - x0), final = yTop + dy * (x2 - x0);
        if (crossing > yBottom) crossing = yBottom;
        float sign = e.Direction, area = sign * (crossing - sy0);
        row[x1] += area * (x1 + 1 - xTop) / 2;
        if (final > yBottom)
        {
            final = yBottom;
            dy = (final - crossing) / (x2 - (x1 + 1));
        }
        float step = sign * dy * 1;
        for (int x = x1 + 1; x < x2; x++)
        {
            row[x] += area + step / 2;
            area += step;
        }
        row[x2] += area + sign * Trapezoid(sy1 - final, x2 + 1.0f - x2, x2 + 1.0f - xBottom);
        fill[x2 + 1] += sign * (sy1 - sy0);
    }

    /// <summary>An edge that leaves the picture on one side: rare, so every pixel is clipped by itself.</summary>
    private static void Outside(Span<float> row, int w, in Active e, float x0, float x3, float dx, float y0, float y3)
    {
        for (int x = 0; x < w; x++)
        {
            float x1 = x, x2 = x + 1, y1 = (x - x0) / dx + y0, y2 = (x + 1 - x0) / dx + y0;
            if (x0 < x1 && x3 > x2)
            {
                Clipped(row, x, e, x0, y0, x1, y1);
                Clipped(row, x, e, x1, y1, x2, y2);
                Clipped(row, x, e, x2, y2, x3, y3);
            }
            else if (x3 < x1 && x0 > x2)
            {
                Clipped(row, x, e, x0, y0, x2, y2);
                Clipped(row, x, e, x2, y2, x1, y1);
                Clipped(row, x, e, x1, y1, x3, y3);
            }
            else if (x0 < x1 && x3 > x1 || x3 < x1 && x0 > x1)
            {
                Clipped(row, x, e, x0, y0, x1, y1);
                Clipped(row, x, e, x1, y1, x3, y3);
            }
            else if (x0 < x2 && x3 > x2 || x3 < x2 && x0 > x2)
            {
                Clipped(row, x, e, x0, y0, x2, y2);
                Clipped(row, x, e, x2, y2, x3, y3);
            }
            else Clipped(row, x, e, x0, y0, x3, y3);
        }
    }
}
