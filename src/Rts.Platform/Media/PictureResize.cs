// Port of the parts of stb_image_resize2.h that a picture of four 8-bit channels needs (stbir_resize_uint8_linear, edges clamped),
// changed: written in C#. The order of every float operation is that of stb compiled with SSE2, as in raylib: the bytes are the same.
//
// stb_image_resize2.h - public domain, by Jeff Roberts (v2) and Jorge L Rodriguez. Its licence, alternative A:
// MIT License, Copyright (c) 2017 Sean Barrett
// The whole text of the licence is at the top of TrueTypeFont.cs: it is the same for the two files.
using System.Numerics;

namespace Rts.Platform.Media;

/// <summary>
/// Makes a picture smaller (Mitchell) or larger (Catmull-Rom); called by <see cref="Picture.Resized"/>. A pixel is two vectors on the way: its
/// colour with alpha, and its colour times alpha. The second gives the result, the first only where nothing is left of the alpha.
/// </summary>
internal static class PictureResize
{
    private const float Small = 1f / (1 << 20) / (1 << 20) / (1 << 20) / (1 << 20) / (1 << 20) / (1 << 20);

    /// <summary>One side: output pixel n is the sum of Weights[n][k] * input pixel First[n] + k.</summary>
    private sealed record Axis(int[] First, float[][] Weights, float Scale, int FilterWidth)
    {
        public int Length => First.Length;
        public int Widest { get; } = Weights.Max(w => w.Length);
    }

    public static Picture Run(Picture source, int width, int height)
    {
        Axis across = Build(source.Width, width), down = Build(source.Height, height);
        var input = new Vector4[2 * source.Width * source.Height];
        for (int i = 0; i < input.Length; i += 2)
        {
            var c = source.Pixels[i / 2];
            input[i] = new Vector4(c.R, c.G, c.B, c.A) * (1f / 255f);
            input[i + 1] = input[i] * input[i].W;
        }
        var output = DownFirst(across, down)
            ? Across(Down(input, source.Width, down), source.Width, across, height)
            : Down(Across(input, source.Width, across, source.Height), width, down);
        var result = new Picture(width, height);
        for (int i = 0; i < output.Length; i += 2)
        {
            var v = output[i];
            if (v.W >= Small) v = (output[i + 1] * (1f / v.W)) with { W = v.W };
            v = Vector4.Clamp(new Vector4(0.5f) + new Vector4(255f) * v, Vector4.Zero, new Vector4(255f));
            result.Pixels[i / 2] = new Colour((byte)v.X, (byte)v.Y, (byte)v.Z, (byte)v.W);
        }
        return result;
    }

    /// <summary>stb's guess of the faster order; it is copied because the order changes the rounding.</summary>
    private static bool DownFirst(Axis across, Axis down)
    {
        bool gather = down.Scale >= 1f - Small || down.FilterWidth <= 32;
        var (a, b, c, d) = down.Length <= 4 || across.Length <= 4 ? down.Length < across.Length ? (1f, 1f, 0.0625f, 1f) : (0f, 1f, 0.03125f, 0.34375f)
            : !gather && (down.Length <= 16 || across.Length <= 16) ? (0f, 0.59375f, 0f, 0.96875f)
            : down.Scale <= 1f ? gather ? (0.0625f, 0.8125f, 0.0625f, 0.59375f) : (0f, 0.59375f, 0f, 0.96875f)
            : down.Scale <= 2f ? (0.75f, 0.4375f, 0.125f, 0.96875f)
            : down.Scale <= 3f ? (0.875f, 0.0625f, 0.1875f, 0.4375f) : (0.15625f, 0.125f, 1f, 1f);
        return down.FilterWidth * c + down.Scale * across.FilterWidth * d <= across.FilterWidth * a + across.Scale * down.FilterWidth * b;
    }

    private static Vector4[] Down(Vector4[] input, int width, Axis axis)
    {
        width *= 2;
        var output = new Vector4[width * axis.Length];
        for (int y = 0; y < axis.Length; y++)
        {
            var row = output.AsSpan(y * width, width);
            var weights = axis.Weights[y];
            for (int k = 0; k < weights.Length; k++)
            {
                var from = input.AsSpan((axis.First[y] + k) * width, width);
                for (int x = 0; x < width; x++) row[x] += from[x] * weights[k];
            }
        }
        return output;
    }

    private static Vector4[] Across(Vector4[] input, int width, Axis axis, int height)
    {
        var output = new Vector4[2 * axis.Length * height];
        for (int x = 0; x < axis.Length; x++)
        {
            var weights = axis.Weights[x];
            // from four weights on stb adds the even and the odd ones apart; at the right edge it starts further left, with weights of zero
            int reach = axis.Widest, rest = reach & 3, odd = 0;
            if (reach > 12) reach = Math.Max(8, (weights.Length - rest + 3) & ~3) + rest;
            // stb's rule for the right edge: no test here goes red without it
            if (axis.Widest > 3) odd = Math.Max(0, axis.First[x] + reach - width) & 1;
            for (int i = 0; i < 2 * height; i++)
            {
                int row = i / 2, part = i & 1;
                Vector4 even = default, other = default;
                for (int k = 0; k < weights.Length; k++)
                {
                    var v = input[2 * (row * width + axis.First[x] + k) + part] * weights[k];
                    if (axis.Widest > 3 && ((k + odd) & 1) != 0) other += v;
                    else even += v;
                }
                output[2 * (row * axis.Length + x) + part] = even + other;
            }
        }
        return output;
    }

    private static Axis Build(int input, int output)
    {
        double exact = (double)output / input;
        float scale = (float)exact, inverse = (float)(1.0 / exact);
        var first = new int[output];
        var weights = new float[output][];
        if (output == input)
        {
            for (int n = 0; n < output; n++) (first[n], weights[n]) = (n, [1f]);
            return new(first, weights, scale, 1);
        }

        // the weights repeat after `period` output pixels: stb computes them once and copies them, rounding included
        var (period, step) = Ratio(exact, exact <= 1 ? output : input, exact >= 1);
        if (period == 0 || period > output) period = output;
        int filterWidth = exact > 1 ? 4 : (int)MathF.Ceiling(2f * 2f / scale);
        var found = new List<float>[period];
        if (exact > 1)
            for (int n = 0; n < period; n++)
            {
                float centre = n + 0.5f, radius = 2f * scale, at = centre * inverse;
                int from = (int)MathF.Floor((centre - radius) * inverse + 0.5f), to = (int)MathF.Floor((centre + radius) * inverse - 0.5f);
                found[n] = [];
                for (int i = from; i <= to; i++) Add(n, i, CatmullRom(MathF.Abs(at - (i + 0.5f))));
            }
        else
            for (int i = -(filterWidth / 2); i < input + filterWidth / 2; i++)
            {
                float centre = i + 0.5f, radius = 2f * inverse, at = centre * scale;
                int from = Math.Max(0, (int)MathF.Floor((centre - radius) * scale + 0.5f));
                int to = Math.Min(period - 1, (int)MathF.Floor((centre + radius) * scale - 0.5f));
                for (int n = from; n <= to; n++) { found[n] ??= []; Add(n, i, Mitchell(MathF.Abs(n + 0.5f - at)) * scale); }
            }

        for (int n = 0; n < output; n++)
        {
            if (n >= period) first[n] = first[n - period] + step;
            else Normalize(found[n]);
        }
        for (int n = 0; n < output; n++) (first[n], weights[n]) = Clamp(first[n], found[n % period], input);
        return new(first, weights, scale, filterWidth);

        void Add(int n, int i, float weight)
        {
            if (weight < Small && weight > -Small) weight = 0;
            if (found[n].Count == 1 && found[n][0] == 0) found[n].Clear();
            if (found[n].Count == 0) first[n] = i;
            found[n].Add(weight);
        }
    }

    private static void Normalize(List<float> weights)
    {
        double sum = 0;
        foreach (float w in weights) sum += w;
        if (sum >= 1f - Small && sum <= 1f + Small) return;
        double by = 1.0 / sum;
        for (int i = 0; i < weights.Count; i++) weights[i] = (float)(weights[i] * by);
    }

    /// <summary>What falls outside the picture weighs on its first and last pixel; zeros at the end go.</summary>
    private static (int First, float[] Weights) Clamp(int first, List<float> weights, int input)
    {
        int last = Math.Min(input - 1, first + weights.Count - 1), start = Math.Max(0, first);
        var inside = new float[last - start + 1];
        for (int i = start; i <= last; i++) inside[i - start] = weights[i - first];
        for (int i = input; i < first + weights.Count; i++) inside[^1] += weights[i - first];
        for (int i = -1; i >= first; i--) inside[0] += weights[i - first];
        int length = inside.Length;
        while (length > 1 && inside[length - 1] == 0) length--;
        return (start, inside[..length]);
    }

    private static float CatmullRom(float x) =>
        x < 1f ? 1f - x * x * (2.5f - 1.5f * x) : x < 2f ? 2f - x * (4f + x * (0.5f * x - 2.5f)) : 0f;

    private static float Mitchell(float x) =>
        x < 1f ? (16f + x * x * (21f * x - 36f)) / 18f : x < 2f ? (32f + x * (-60f + x * (36f - 7f * x))) / 18f : 0f;

    /// <summary>stbir__double_to_rational: the first fraction equal to <paramref name="value"/> for a float, (0, 0) if there is none.</summary>
    private static (int Numerator, int Denominator) Ratio(double value, int limit, bool limitDenominator)
    {
        const double enough = 1.0 / (1 << 24);
        ulong top = (ulong)(value * (1 << 25)), bottom = 1 << 25, n = 1, d = 0, lastN = 0, lastD = 1;
        while ((limitDenominator ? d : n) < (ulong)limit)
        {
            if (d != 0 && Math.Abs((double)n / d - value) < enough) return ((int)n, (int)d);
            if (bottom == 0) break;
            ulong times = top / bottom;
            (top, bottom) = (bottom, top % bottom);
            (d, lastD) = (times * d + lastD, d);
            (n, lastN) = (times * n + lastN, n);
        }
        (n, d) = limitDenominator ? ((ulong)(value * limit + 0.5), (ulong)limit) : ((ulong)limit, (ulong)(limit / value + 0.5));
        return d != 0 && Math.Abs((double)n / d - value) < enough ? ((int)n, (int)d) : (0, 0);
    }
}
