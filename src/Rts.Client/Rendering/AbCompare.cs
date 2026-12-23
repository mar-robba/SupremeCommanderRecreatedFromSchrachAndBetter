using System.Globalization;

namespace Rts.Client.Rendering;

/// <summary>What a comparison allows: a pixel counts as different when one of its channels differs by more than
/// <paramref name="PerChannel"/> (0-255), a picture fails when more than <paramref name="Share"/> (0-1) of its pixels are
/// different. The default allows nothing.</summary>
public readonly record struct AbTolerance(int PerChannel = 0, double Share = 0);

public enum AbVerdict { Pass, Different, MissingA, MissingB, SizeDiffers }

/// <summary>A picture in memory: RGBA, 4 bytes per pixel, rows from the top.</summary>
public sealed record AbImage(int Width, int Height, byte[] Rgba);

/// <summary>One pair of pictures: <paramref name="Largest"/> = the largest difference of a channel (whatever the tolerance),
/// <paramref name="Different"/> = the pixels over the tolerance, <paramref name="Box"/> = their bounding box, both corners
/// included.</summary>
public readonly record struct AbResult(AbVerdict Verdict, int Largest = 0, int Different = 0, int Pixels = 0,
    (int X0, int Y0, int X1, int Y1) Box = default, string Note = "")
{
    public bool Failed => Verdict != AbVerdict.Pass;

    public string Describe() => Verdict switch
    {
        AbVerdict.MissingA => "FAIL: no picture A",
        AbVerdict.MissingB => "FAIL: no picture B",
        AbVerdict.SizeDiffers => "FAIL: sizes differ, " + Note,
        _ when Largest == 0 => "ok: 0 different pixels",
        _ => string.Create(CultureInfo.InvariantCulture,
            $"{(Failed ? "FAIL" : "ok")}: {Different} different pixels ({100.0 * Different / Pixels:F4} %), largest difference {Largest}")
            + (Different > 0 ? $", box {Box.X0},{Box.Y0} - {Box.X1},{Box.Y1}" : " (inside the tolerance)"),
    };
}

/// <summary>
/// (R1) The comparison every step of track R is judged by: two pictures, pixel by pixel and channel by channel (alpha
/// too), and a picture of the differences for a person. Pure, no raylib (<c>AbCompareTests</c>); files, folders and child
/// clients are <see cref="ShotList"/>'s part (ShotList.Reference.cs). A picture that is missing or has another size
/// fails, whatever the tolerance.
/// </summary>
public static class AbCompare
{
    public static AbResult Compare(AbImage? a, AbImage? b, AbTolerance tol = default)
    {
        if (a == null) return new AbResult(AbVerdict.MissingA);
        if (b == null) return new AbResult(AbVerdict.MissingB);
        if (a.Width != b.Width || a.Height != b.Height)
            return new AbResult(AbVerdict.SizeDiffers, Note: $"A {a.Width}x{a.Height}, B {b.Width}x{b.Height}");
        int largest = 0, count = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = 0, o = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++, o += 4)
            {
                int d = PixelDiff(a.Rgba, b.Rgba, o);
                largest = Math.Max(largest, d);
                if (d <= tol.PerChannel) continue;
                count++;
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
            }
        int pixels = a.Width * a.Height;
        // an empty picture proves nothing
        bool pass = pixels > 0 && count <= tol.Share * pixels;
        return new AbResult(pass ? AbVerdict.Pass : AbVerdict.Different, largest, count, pixels, count > 0 ? (x0, y0, x1, y1) : default);
    }

    /// <summary>The largest difference of the four channels at byte offset <paramref name="o"/>.</summary>
    private static int PixelDiff(byte[] a, byte[] b, int o)
    {
        int d = 0;
        for (int c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(a[o + c] - b[o + c]));
        return d;
    }

    /// <summary>The picture of the differences, RGB: <paramref name="a"/> in dim grey, each pixel over the tolerance as a
    /// block of 5 x 5 so that a single one is seen, dark red for a difference of 1 to yellow-white from 32 up, and a cyan
    /// frame round all of them. Null when the two cannot be laid over each other.</summary>
    public static byte[]? DiffImage(AbImage? a, AbImage? b, AbTolerance tol = default)
    {
        if (a == null || b == null || a.Width != b.Width || a.Height != b.Height) return null;
        int w = a.Width, h = a.Height;
        var rgb = new byte[w * h * 3];
        var level = new byte[w * h]; // the largest difference within 2 pixels
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4;
                byte grey = (byte)((a.Rgba[o] * 77 + a.Rgba[o + 1] * 150 + a.Rgba[o + 2] * 29) >> 10); // a quarter of the luma
                rgb[o / 4 * 3] = rgb[o / 4 * 3 + 1] = rgb[o / 4 * 3 + 2] = grey;
                int d = PixelDiff(a.Rgba, b.Rgba, o);
                if (d <= tol.PerChannel) continue;
                for (int yy = Math.Max(0, y - 2); yy <= Math.Min(h - 1, y + 2); yy++)
                    for (int xx = Math.Max(0, x - 2); xx <= Math.Min(w - 1, x + 2); xx++)
                        level[yy * w + xx] = (byte)Math.Max(level[yy * w + xx], d);
            }
        for (int i = 0; i < level.Length; i++)
        {
            if (level[i] == 0) continue;
            int v = Math.Min(32, (int)level[i]);
            rgb[i * 3] = (byte)Math.Min(255, 140 + v * 6);
            rgb[i * 3 + 1] = (byte)(v * 255 / 32);
            rgb[i * 3 + 2] = (byte)(v > 16 ? (v - 16) * 10 : 0);
        }
        var r = Compare(a, b, tol);
        if (r.Different == 0) return rgb;
        int fx0 = Math.Max(0, r.Box.X0 - 6), fy0 = Math.Max(0, r.Box.Y0 - 6), fx1 = Math.Min(w - 1, r.Box.X1 + 6), fy1 = Math.Min(h - 1, r.Box.Y1 + 6);
        void Frame(int x, int y)
        {
            int o = (y * w + x) * 3;
            (rgb[o], rgb[o + 1], rgb[o + 2]) = (0, 220, 255);
        }
        for (int x = fx0; x <= fx1; x++) { Frame(x, fy0); Frame(x, fy1); }
        for (int y = fy0; y <= fy1; y++) { Frame(fx0, y); Frame(fx1, y); }
        return rgb;
    }

    /// <summary>The names found in either of two lists, in order, each once: a picture that only one side has is compared
    /// (and fails), never skipped.</summary>
    public static List<string> Union(IEnumerable<string> a, IEnumerable<string> b) =>
        a.Concat(b).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();
}
