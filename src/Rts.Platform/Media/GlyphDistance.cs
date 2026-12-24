// Port of stb_truetype.h v1.26 (public domain / MIT, Sean Barrett): notice in TrueTypeFont.cs.
namespace Rts.Platform.Media;

/// <summary>The picture of a glyph as distances from its edge, so that one picture serves every size: <see cref="OnEdge"/> on the
/// edge, more inside, less outside, <see cref="PerPixel"/> for each pixel, up to <see cref="Padding"/> pixels away.</summary>
internal static class GlyphDistance
{
    public const int Padding = 4, OnEdge = 128;
    public const float PerPixel = 64;

    /// <summary>One byte per pixel of the box x0..x1, y0..y1 around the glyph's origin (padding included).</summary>
    public static byte[] Render(List<OutlineStep> outline, float scale, int x0, int y0, int x1, int y1)
    {
        var steps = outline.ToArray();
        float scaleY = -scale;
        var inverse = Inverses(steps, scale, scaleY);
        var pixels = new byte[(x1 - x0) * (y1 - y0)];
        int at = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                float sx = x + 0.5f, sy = y + 0.5f;
                float distance = Nearest(steps, inverse, scale, scaleY, sx, sy);
                if (!Inside(steps, sx / scale, sy / scaleY)) distance = -distance;
                pixels[at++] = (byte)Math.Clamp(OnEdge + PerPixel * distance, 0f, 255f);
            }
        return pixels;
    }

    /// <summary>Per step 1 / length of a line, or 1 / length² of a curve's bend; 0 = too small to divide by.</summary>
    private static float[] Inverses(OutlineStep[] steps, float scaleX, float scaleY)
    {
        const float eps = 1f / 1024, eps2 = eps * eps;
        var inverse = new float[steps.Length];
        for (int i = 1; i < steps.Length; i++)
        {
            ref readonly var s = ref steps[i];
            ref readonly var from = ref steps[i - 1];
            float x0 = s.X * scaleX, y0 = s.Y * scaleY, x2 = from.X * scaleX, y2 = from.Y * scaleY;
            if (s.Kind == OutlineKind.Line)
            {
                float length = MathF.Sqrt((x2 - x0) * (x2 - x0) + (y2 - y0) * (y2 - y0));
                inverse[i] = length < eps ? 0.0f : 1.0f / length;
            }
            else if (s.Kind == OutlineKind.Curve)
            {
                float x1 = s.Cx * scaleX, y1 = s.Cy * scaleY, bx = x0 - 2 * x1 + x2, by = y0 - 2 * y1 + y2;
                float length2 = bx * bx + by * by;
                inverse[i] = length2 >= eps2 ? 1.0f / length2 : 0.0f;
            }
        }
        return inverse;
    }

    private static float Nearest(OutlineStep[] steps, float[] inverse, float scaleX, float scaleY, float sx, float sy)
    {
        const float eps = 1f / 1024, eps2 = eps * eps;
        float min = 999999.0f;
        Span<float> roots = stackalloc float[3];
        for (int i = 1; i < steps.Length; i++)
        {
            ref readonly var s = ref steps[i];
            if (s.Kind == OutlineKind.Move) continue;
            float x0 = s.X * scaleX, y0 = s.Y * scaleY, x2 = steps[i - 1].X * scaleX, y2 = steps[i - 1].Y * scaleY;
            if (s.Kind == OutlineKind.Line)
            {
                if (inverse[i] == 0.0f) continue;
                Closer(ref min, x0 - sx, y0 - sy);
                float away = MathF.Abs((x2 - x0) * (y0 - sy) - (y2 - y0) * (x0 - sx)) * inverse[i];
                if (away >= min) continue;
                float dx = x2 - x0, dy = y2 - y0, px = x0 - sx, py = y0 - sy, along = -(px * dx + py * dy) / (dx * dx + dy * dy);
                if (along >= 0.0f && along <= 1.0f) min = away;
                continue;
            }
            float x1 = s.Cx * scaleX, y1 = s.Cy * scaleY;
            float left = MathF.Min(MathF.Min(x0, x1), x2), top = MathF.Min(MathF.Min(y0, y1), y2);
            float right = MathF.Max(MathF.Max(x0, x1), x2), bottom = MathF.Max(MathF.Max(y0, y1), y2);
            if (!(sx > left - min && sx < right + min && sy > top - min && sy < bottom + min)) continue;
            float ax = x1 - x0, ay = y1 - y0, bx = x0 - 2 * x1 + x2, by = y0 - 2 * y1 + y2, mx = x0 - sx, my = y0 - sy;
            float inv = inverse[i];
            int found = 0;
            if (inv == 0.0f) // nearly straight
            {
                float a = 3 * (ax * bx + ay * by), b = 2 * (ax * ax + ay * ay) + (mx * bx + my * by), c = mx * ax + my * ay;
                float discriminant = b * b - 4 * a * c;
                if (MathF.Abs(a) < eps2)
                {
                    if (MathF.Abs(b) >= eps2) roots[found++] = -c / b;
                }
                else if (discriminant >= 0)
                {
                    float root = MathF.Sqrt(discriminant);
                    roots[found++] = (-b - root) / (2 * a);
                    roots[found++] = (-b + root) / (2 * a);
                }
            }
            else found = Cubic(3 * (ax * bx + ay * by) * inv, (2 * (ax * ax + ay * ay) + (mx * bx + my * by)) * inv, (mx * ax + my * ay) * inv, roots);
            Closer(ref min, x0 - sx, y0 - sy);
            for (int r = 0; r < found; r++)
            {
                float t = roots[r], it = 1.0f - t;
                if (!(t >= 0.0f && t <= 1.0f)) continue;
                float px = it * it * x0 + 2 * t * it * x1 + t * t * x2, py = it * it * y0 + 2 * t * it * y1 + t * t * y2;
                Closer(ref min, px - sx, py - sy);
            }
        }
        return min;
    }

    private static void Closer(ref float min, float dx, float dy)
    {
        float d2 = dx * dx + dy * dy;
        if (d2 < min * min) min = MathF.Sqrt(d2);
    }

    private static float CubeRoot(float x) => x < 0 ? -(float)Math.Pow(-x, 1.0f / 3.0f) : (float)Math.Pow(x, 1.0f / 3.0f);

    /// <summary>Real roots of x³ + a x² + b x + c.</summary>
    private static int Cubic(float a, float b, float c, Span<float> r)
    {
        float s = -a / 3, p = b - a * a / 3, q = a * (2 * a * a - 9 * b) / 27 + c, p3 = p * p * p, d = q * q + 4 * p3 / 27;
        if (d >= 0)
        {
            float z = MathF.Sqrt(d);
            r[0] = s + CubeRoot((-q + z) / 2) + CubeRoot((-q - z) / 2);
            return 1;
        }
        float u = MathF.Sqrt(-p / 3), v = (float)Math.Acos(-Math.Sqrt(-27 / p3) * q / 2) / 3;
        float m = (float)Math.Cos(v), n = (float)Math.Cos(v - 3.141592 / 2) * 1.732050808f; // in double and with this pi, as stb
        r[0] = s + u * 2 * m;
        r[1] = s - u * (m + n);
        r[2] = s - u * (m - n);
        return 3;
    }

    /// <summary>Goes left from the point (font units) and counts the turns of the outline around it.</summary>
    private static bool Inside(OutlineStep[] steps, float x, float y)
    {
        int winding = 0;
        float fraction = y % 1.0f;
        if (fraction < 0.01f) y += 0.01f; // never through the end of a step
        else if (fraction > 0.99f) y -= 0.01f;
        for (int i = 1; i < steps.Length; i++)
        {
            ref readonly var s = ref steps[i];
            if (s.Kind == OutlineKind.Move) continue;
            int x0 = steps[i - 1].X, y0 = steps[i - 1].Y, x2 = s.X, y2 = s.Y, cx = s.Cx, cy = s.Cy;
            bool curve = s.Kind == OutlineKind.Curve;
            if (curve && !(y > Math.Min(y0, Math.Min(cy, y2)) && y < Math.Max(y0, Math.Max(cy, y2)) && x > Math.Min(x0, Math.Min(cx, x2)))) continue;
            if (curve && (x0, y0) != (cx, cy) && (cx, cy) != (x2, y2)) winding += CurveCrossings(x, y, x0, y0, cx, cy, x2, y2);
            else if (y > Math.Min(y0, y2) && y < Math.Max(y0, y2) && x > Math.Min(x0, x2))
            {
                float crossing = (y - y0) / (y2 - y0) * (x2 - x0) + x0;
                if (crossing < x) winding += y0 < y2 ? 1 : -1;
            }
        }
        return winding != 0;
    }

    private static int CurveCrossings(float x, float y, float x0, float y0, float x1, float y1, float x2, float y2)
    {
        float a = y0 - 2 * y1 + y2, b = y1 - y0, c = y0 - y, s0 = 0, s1 = 0;
        int n = 0;
        if (a != 0.0f)
        {
            float discriminant = b * b - a * c;
            if (discriminant > 0.0f)
            {
                float inv = -1 / a, d = MathF.Sqrt(discriminant);
                s0 = (b + d) * inv;
                s1 = (b - d) * inv;
                if (s0 >= 0.0f && s0 <= 1.0f) n = 1;
                if (d > 0.0f && s1 >= 0.0f && s1 <= 1.0f)
                {
                    if (n == 0) s0 = s1;
                    n++;
                }
            }
        }
        else
        {
            s0 = c / (-2 * b);
            if (s0 >= 0.0f && s0 <= 1.0f) n = 1;
        }
        int turns = 0;
        for (int hit = 0; hit < n; hit++)
        {
            float t = hit == 0 ? s0 : s1;
            float at = x0 - x + t * (2.0f - 2.0f * t) * (x1 - x0) + t * t * (x2 - x0);
            if (at < 0) turns += a * t + b < 0 ? -1 : 1;
        }
        return turns;
    }
}
