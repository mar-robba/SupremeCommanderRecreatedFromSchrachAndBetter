using System.Globalization;

namespace Rts.Client;

/// <summary>(A6) Verdict of one shot-list view against its stored thumbnail.</summary>
public enum ThumbVerdict { Pass, New, Missing, Blank, Changed }

/// <summary>(A6) One thumbnail comparison: the verdict and its numbers (mean absolute channel difference 0-255, the
/// share of pixels with a channel off by more than <see cref="ShotList.PixelDiffThreshold"/>, the new image's mean
/// luma and luma spread, the blocks of <see cref="ShotList.BlockSize"/> px whose mean difference is over
/// <see cref="ShotList.BlockDiff"/>).</summary>
public readonly record struct ThumbCompare(ThumbVerdict Verdict, double MeanAbsDiff, double ChangedShare, double MeanLuma, double LumaSpread, int HotBlocks = 0)
{
    /// <summary>A failure of the check: no image, a blank / near-black frame or a large change (a new view without a
    /// stored thumbnail is not one).</summary>
    public bool Failed => Verdict is ThumbVerdict.Missing or ThumbVerdict.Blank or ThumbVerdict.Changed;

    public string Describe() => Verdict switch
    {
        ThumbVerdict.Missing => "MISSING (no image)",
        ThumbVerdict.New => string.Create(CultureInfo.InvariantCulture, $"new (no stored thumbnail), luma {MeanLuma:F0}"),
        _ => string.Create(CultureInfo.InvariantCulture,
            $"{(Verdict == ThumbVerdict.Pass ? "ok" : Verdict.ToString().ToUpperInvariant())} diff {MeanAbsDiff:F1}, changed {ChangedShare * 100:F0}%, hot blocks {HotBlocks}, luma {MeanLuma:F0} +-{LumaSpread:F0}"),
    };
}

/// <summary>
/// (A6) The thumbnail check of the shot list, pure (tested without raylib): each view is box-filtered down to
/// <see cref="ThumbW"/> x <see cref="ThumbH"/> RGB (1920x1080 = 8x8 boxes) and compared with the stored one. Loose on purpose: particles, the
/// water and the GPU driver move pixels between runs; only a blank / near-black frame, a missing image or a large
/// change (a missing model, a broken shader, a wrong camera) fails. Whole-frame numbers alone miss a broken unit
/// shader (the units vanish: 3-6 % of the pixels), so a view also fails when more than <see cref="MaxHotBlocks"/>
/// blocks of <see cref="BlockSize"/> px moved by more than <see cref="BlockDiff"/> on average. A view marked
/// <c>loose</c> in the shot list (fire, smoke, waves: 30 % of its pixels move between two runs of the same code) is
/// judged by the whole-frame <see cref="LooseMeanAbsDiff"/> / <see cref="LooseChangedShare"/> only.
/// </summary>
public static partial class ShotList
{
    public const int ThumbW = 240, ThumbH = 135;
    /// <summary>A pixel counts as changed when one channel differs by more than this (0-255).</summary>
    public const int PixelDiffThreshold = 48;
    /// <summary>Fail above this mean absolute channel difference (0-255) ...</summary>
    public const double MaxMeanAbsDiff = 18;
    /// <summary>... or above this share of changed pixels.</summary>
    public const double MaxChangedShare = 0.25;
    /// <summary>Square blocks of this many thumbnail pixels (240x135 = 16 x 9 blocks) ...</summary>
    public const int BlockSize = 15;
    /// <summary>... count as hot above this mean absolute channel difference (0-255) ...</summary>
    public const double BlockDiff = 12;
    /// <summary>... and a view fails with more hot blocks than this (two runs of the same code on a quiet machine: at
    /// most 2; the unit shader broken: 5-28 in 6 views, the battle close views and cybran_lineup close / mid).</summary>
    public const int MaxHotBlocks = 3;
    /// <summary>A <c>loose</c> view fails only above these whole-frame numbers (two runs of the same code: up to 33 / 29 %).</summary>
    public const double LooseMeanAbsDiff = 45, LooseChangedShare = 0.5;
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

    /// <summary>Compares a new RGB8 thumbnail (<paramref name="width"/> pixels wide) with the stored one (null = none
    /// stored / no image made); <paramref name="loose"/> = a noisy view, whole-frame numbers only.</summary>
    public static ThumbCompare CompareThumbs(byte[]? stored, byte[]? now, bool loose = false, int width = ThumbW)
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
        int hot = HotBlockCount(stored, now, width);
        bool bad = loose ? mad > LooseMeanAbsDiff || share > LooseChangedShare
                         : mad > MaxMeanAbsDiff || share > MaxChangedShare || hot > MaxHotBlocks;
        return new(bad ? ThumbVerdict.Changed : ThumbVerdict.Pass, mad, share, mean, spread, hot);
    }

    /// <summary>The blocks of <see cref="BlockSize"/> x <see cref="BlockSize"/> pixels (the last row / column of blocks
    /// may be smaller) whose mean absolute channel difference is over <see cref="BlockDiff"/>.</summary>
    public static int HotBlockCount(byte[] a, byte[] b, int width)
    {
        int height = a.Length / 3 / Math.Max(1, width), hot = 0;
        for (int by = 0; by < height; by += BlockSize)
            for (int bx = 0; bx < width; bx += BlockSize)
            {
                long s = 0;
                int c = 0;
                for (int y = by; y < Math.Min(by + BlockSize, height); y++)
                    for (int x = bx; x < Math.Min(bx + BlockSize, width); x++, c++)
                    {
                        int i = (y * width + x) * 3;
                        s += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
                    }
                if (c > 0 && s / (3.0 * c) > BlockDiff) hot++;
            }
        return hot;
    }

    /// <summary>The stored thumbnail's file name of a view.</summary>
    public static string ThumbName(string scene, string zoom) => $"{scene}_{zoom}.png";

    /// <summary>Thumbnails keep the top <see cref="ThumbBits"/> bits of each channel (an error of at most 7 of 255,
    /// far under the tolerances) so that the stored PNGs compress well: the whole set must stay under 1 MB in git.</summary>
    public const int ThumbBits = 5;

    /// <summary>Drops the low bits of every channel (idempotent: a stored thumbnail reads back unchanged).</summary>
    public static byte[] Quantize(byte[] rgb)
    {
        byte mask = (byte)((0xFF << (8 - ThumbBits)) & 0xFF);
        for (int i = 0; i < rgb.Length; i++) rgb[i] &= mask;
        return rgb;
    }

    /// <summary>An RGB8 image as a PNG file: per row the filter (None / Sub / Up / Paeth) with the smallest sum of
    /// absolute bytes, then zlib at its smallest size. raylib's own writer (stb) gave 1.7x larger files for the
    /// thumbnails (1275 KB instead of ~750 KB for the 30 views), over the 1 MB budget in git.</summary>
    public static byte[] EncodePng(byte[] rgb, int w, int h)
    {
        int stride = w * 3;
        var raw = new byte[h * (stride + 1)];
        var cand = new byte[4][];
        for (int f = 0; f < 4; f++) cand[f] = new byte[stride];
        for (int y = 0; y < h; y++)
        {
            int row = y * stride, best = 0;
            long bestSum = long.MaxValue;
            for (int f = 0; f < 4; f++)
            {
                long sum = 0;
                for (int i = 0; i < stride; i++)
                {
                    int x = rgb[row + i], a = i >= 3 ? rgb[row + i - 3] : 0, b = y > 0 ? rgb[row - stride + i] : 0,
                        c = i >= 3 && y > 0 ? rgb[row - stride + i - 3] : 0;
                    int pred = f switch { 0 => 0, 1 => a, 2 => b, _ => Paeth(a, b, c) };
                    byte v = (byte)(x - pred);
                    cand[f][i] = v;
                    sum += v < 128 ? v : 256 - v;
                }
                if (sum < bestSum) { bestSum = sum; best = f == 3 ? 4 : f; }
            }
            raw[y * (stride + 1)] = (byte)best; // PNG filter types: 0 None, 1 Sub, 2 Up, 4 Paeth
            cand[best == 4 ? 3 : best].CopyTo(raw, y * (stride + 1) + 1);
        }
        using var z = new MemoryStream();
        using (var zs = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.SmallestSize, true)) zs.Write(raw);
        using var o = new MemoryStream();
        o.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = 8; ihdr[9] = 2; // 8 bits, truecolour RGB; compression, filter, interlace 0
        Chunk(o, "IHDR", ihdr);
        Chunk(o, "IDAT", z.ToArray());
        Chunk(o, "IEND", []);
        return o.ToArray();
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void Chunk(Stream o, string type, byte[] data)
    {
        Span<byte> be = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(be, data.Length);
        o.Write(be);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++) td[i] = (byte)type[i];
        data.CopyTo(td, 4);
        o.Write(td);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(be, Crc32(td));
        o.Write(be);
    }

    private static uint Crc32(byte[] d)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in d)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>The zooms the thumbnail check covers (every view of the list).</summary>
    public static bool ThumbChecked(string zoom) => true;

    /// <summary>The short verdict added to a tile's label on the sheet, and the mark drawn over a failing tile.</summary>
    public static string ThumbTag(ThumbCompare c) => c.Verdict switch
    {
        ThumbVerdict.Pass => string.Create(CultureInfo.InvariantCulture, $"thumb ok {c.MeanAbsDiff:F1}"),
        ThumbVerdict.New => "thumb new",
        _ => c.Verdict.ToString().ToUpperInvariant(),
    };
}
