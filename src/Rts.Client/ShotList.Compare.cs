using System.Globalization;

namespace Rts.Client;

/// <summary>(A6) Verdict of one shot-list view against its stored thumbnail.</summary>
public enum ThumbVerdict { Pass, New, Missing, Blank, Changed }

/// <summary>(A6) One thumbnail comparison: the verdict and its numbers (mean absolute channel difference 0-255, the
/// share of pixels with a channel off by more than <see cref="ShotList.PixelDiffThreshold"/>, the new image's mean
/// luma and luma spread).</summary>
public readonly record struct ThumbCompare(ThumbVerdict Verdict, double MeanAbsDiff, double ChangedShare, double MeanLuma, double LumaSpread)
{
    /// <summary>A failure of the check: no image, a blank / near-black frame or a large change (a new view without a
    /// stored thumbnail is not one).</summary>
    public bool Failed => Verdict is ThumbVerdict.Missing or ThumbVerdict.Blank or ThumbVerdict.Changed;

    public string Describe() => Verdict switch
    {
        ThumbVerdict.Missing => "MISSING (no image)",
        ThumbVerdict.New => string.Create(CultureInfo.InvariantCulture, $"new (no stored thumbnail), luma {MeanLuma:F0}"),
        _ => string.Create(CultureInfo.InvariantCulture,
            $"{(Verdict == ThumbVerdict.Pass ? "ok" : Verdict.ToString().ToUpperInvariant())} diff {MeanAbsDiff:F1}, changed {ChangedShare * 100:F0}%, luma {MeanLuma:F0} +-{LumaSpread:F0}"),
    };
}

/// <summary>
/// (A6) The thumbnail check of the shot list, pure (tested without raylib): each view is box-filtered down to
/// <see cref="ThumbW"/> x <see cref="ThumbH"/> RGB and compared with the stored one. Loose on purpose: particles, the
/// water and the GPU driver move pixels between runs; only a blank / near-black frame, a missing image or a large
/// change (a missing model, a broken shader, a wrong camera) fails.
/// </summary>
public static partial class ShotList
{
    public const int ThumbW = 320, ThumbH = 180;
    /// <summary>A pixel counts as changed when one channel differs by more than this (0-255).</summary>
    public const int PixelDiffThreshold = 48;
    /// <summary>Fail above this mean absolute channel difference (0-255) ...</summary>
    public const double MaxMeanAbsDiff = 18;
    /// <summary>... or above this share of changed pixels.</summary>
    public const double MaxChangedShare = 0.25;
    /// <summary>Blank: mean luma under this (near-black) or a luma spread (standard deviation) under
    /// <see cref="BlankSpread"/> (one flat colour: no scene drawn).</summary>
    public const double BlankLuma = 12, BlankSpread = 3;

    /// <summary>Box filter of an RGBA8 image (<paramref name="w"/> x <paramref name="h"/>) down to RGB8
    /// <paramref name="tw"/> x <paramref name="th"/> (each output pixel = the mean of the source pixels whose centre
    /// falls in it; a source smaller than the target repeats pixels).</summary>
    public static byte[] Downscale(ReadOnlySpan<byte> rgba, int w, int h, int tw = ThumbW, int th = ThumbH)
    {
        if (rgba.Length < w * h * 4) throw new ArgumentException("image data shorter than w x h x 4");
        var sum = new long[tw * th * 3];
        var n = new int[tw * th];
        for (int y = 0; y < h; y++)
        {
            int ty = (int)((y + 0.5) * th / h);
            for (int x = 0; x < w; x++)
            {
                int tx = (int)((x + 0.5) * tw / w), t = ty * tw + tx, s = (y * w + x) * 4;
                sum[t * 3] += rgba[s]; sum[t * 3 + 1] += rgba[s + 1]; sum[t * 3 + 2] += rgba[s + 2];
                n[t]++;
            }
        }
        var o = new byte[tw * th * 3];
        for (int t = 0; t < tw * th; t++)
        {
            int k = n[t];
            if (k == 0) // a source smaller than the target: take the nearest source pixel
            {
                int sx = Math.Min(w - 1, (t % tw) * w / tw), sy = Math.Min(h - 1, (t / tw) * h / th), s = (sy * w + sx) * 4;
                o[t * 3] = rgba[s]; o[t * 3 + 1] = rgba[s + 1]; o[t * 3 + 2] = rgba[s + 2];
                continue;
            }
            for (int c = 0; c < 3; c++) o[t * 3 + c] = (byte)((sum[t * 3 + c] + k / 2) / k);
        }
        return o;
    }

    /// <summary>Mean and standard deviation of the Rec. 601 luma of an RGB8 image (0-255).</summary>
    public static (double Mean, double Spread) Luma(ReadOnlySpan<byte> rgb)
    {
        int n = rgb.Length / 3;
        if (n == 0) return (0, 0);
        double s = 0, s2 = 0;
        for (int i = 0; i < n; i++)
        {
            double l = 0.299 * rgb[i * 3] + 0.587 * rgb[i * 3 + 1] + 0.114 * rgb[i * 3 + 2];
            s += l; s2 += l * l;
        }
        double mean = s / n;
        return (mean, Math.Sqrt(Math.Max(0, s2 / n - mean * mean)));
    }

    /// <summary>Compares a new RGB8 thumbnail with the stored one (null = none stored / no image made).</summary>
    public static ThumbCompare CompareThumbs(byte[]? stored, byte[]? now)
    {
        if (now == null || now.Length == 0) return new(ThumbVerdict.Missing, 0, 0, 0, 0);
        var (mean, spread) = Luma(now);
        if (mean < BlankLuma || spread < BlankSpread) return new(ThumbVerdict.Blank, 0, 0, mean, spread);
        if (stored == null || stored.Length != now.Length) return new(ThumbVerdict.New, 0, 0, mean, spread);
        long diff = 0;
        int changed = 0, n = now.Length / 3;
        for (int i = 0; i < n; i++)
        {
            int dr = Math.Abs(now[i * 3] - stored[i * 3]), dg = Math.Abs(now[i * 3 + 1] - stored[i * 3 + 1]), db = Math.Abs(now[i * 3 + 2] - stored[i * 3 + 2]);
            diff += dr + dg + db;
            if (Math.Max(dr, Math.Max(dg, db)) > PixelDiffThreshold) changed++;
        }
        double mad = diff / (3.0 * n), share = changed / (double)n;
        var v = mad > MaxMeanAbsDiff || share > MaxChangedShare ? ThumbVerdict.Changed : ThumbVerdict.Pass;
        return new(v, mad, share, mean, spread);
    }

    /// <summary>The stored thumbnail's file name of a view.</summary>
    public static string ThumbName(string scene, string zoom) => $"{scene}_{zoom}.png";
}
