using Rts.Client;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(A6) The shot-list thumbnail check, pure: the box-filter downscale, the quantization and the verdicts
/// (synthetic images: itself, black, flat, shifted by 2 px, a big change, no image, no stored thumbnail).</summary>
public class ShotListCompareTests
{
    private const int W = 480, H = 270; // 2x2 source pixels per thumbnail pixel

    /// <summary>A textured RGBA test frame: two gradients and a blocky pattern, optionally shifted right by <paramref name="dx"/>.</summary>
    private static byte[] Frame(int dx = 0, Func<int, int, (byte, byte, byte)?>? over = null)
    {
        var px = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int sx = x - dx, i = (y * W + x) * 4;
                var c = over?.Invoke(x, y) ?? ((byte)(40 + sx * 180 / W), (byte)(30 + y * 200 / H), (byte)((sx / 37 + y / 23) % 2 == 0 ? 70 : 170));
                px[i] = c.Item1; px[i + 1] = c.Item2; px[i + 2] = c.Item3; px[i + 3] = 255;
            }
        return px;
    }

    private static byte[] Thumb(byte[] rgba) => ShotList.Quantize(ShotList.Downscale(rgba, W, H));

    [Fact]
    public void DownscaleAveragesEachBoxExactly()
    {
        // 4x2 RGBA: a left 2x2 block of (10,20,30) / (30,40,50) pixels and a right block of one colour.
        byte[] img =
        [
            10, 20, 30, 255, 30, 40, 50, 255, 200, 0, 0, 255, 200, 0, 0, 255,
            30, 40, 50, 255, 10, 20, 30, 255, 200, 0, 0, 255, 200, 0, 0, 255,
        ];
        Assert.Equal(new byte[] { 20, 30, 40, 200, 0, 0 }, ShotList.Downscale(img, 4, 2, 2, 1));
        // A source smaller than the target repeats its pixels.
        Assert.Equal(new byte[] { 7, 8, 9, 7, 8, 9 }, ShotList.Downscale(new byte[] { 7, 8, 9, 255 }, 1, 1, 2, 1));
    }

    [Fact]
    public void QuantizeKeepsTheTopBitsAndIsIdempotent()
    {
        var q = ShotList.Quantize([0, 7, 8, 255, 133]);
        int step = 1 << (8 - ShotList.ThumbBits);
        Assert.All(q, v => Assert.Equal(0, v % step));
        Assert.Equal(q, ShotList.Quantize((byte[])q.Clone()));
    }

    [Fact]
    public void AFramePassesAgainstItself()
    {
        var t = Thumb(Frame());
        Assert.Equal(ShotList.ThumbW * ShotList.ThumbH * 3, t.Length);
        var c = ShotList.CompareThumbs(t, Thumb(Frame()));
        Assert.Equal(ThumbVerdict.Pass, c.Verdict);
        Assert.Equal(0, c.MeanAbsDiff);
        Assert.False(c.Failed);
    }

    [Fact]
    public void ABlackOrFlatFrameIsBlankEvenWithoutAStoredThumbnail()
    {
        var black = Thumb(Frame(over: (_, _) => (0, 0, 0)));
        Assert.Equal(ThumbVerdict.Blank, ShotList.CompareThumbs(null, black).Verdict);
        Assert.Equal(ThumbVerdict.Blank, ShotList.CompareThumbs(Thumb(Frame()), black).Verdict);
        var sky = Thumb(Frame(over: (_, _) => (90, 140, 210))); // bright but one colour: no scene drawn
        var c = ShotList.CompareThumbs(Thumb(Frame()), sky);
        Assert.Equal(ThumbVerdict.Blank, c.Verdict);
        Assert.True(c.Failed);
    }

    [Fact]
    public void AFrameShiftedByTwoPixelsStaysUnderTolerance()
    {
        var c = ShotList.CompareThumbs(Thumb(Frame()), Thumb(Frame(dx: 2)));
        Assert.Equal(ThumbVerdict.Pass, c.Verdict);
        Assert.True(c.MeanAbsDiff > 0);
    }

    [Fact]
    public void ALargeChangeFails()
    {
        // A third of the frame turns into another flat colour (a missing model / a broken shader on a big part).
        var c = ShotList.CompareThumbs(Thumb(Frame()), Thumb(Frame(over: (x, _) => x < W / 3 ? ((byte)230, (byte)20, (byte)200) : null)));
        Assert.Equal(ThumbVerdict.Changed, c.Verdict);
        Assert.True(c.Failed);
        Assert.Equal("CHANGED", ShotList.ThumbTag(c));
    }

    [Fact]
    public void ThePngWriterKeepsEveryPixel()
    {
        var t = Thumb(Frame());
        var png = ShotList.EncodePng(t, ShotList.ThumbW, ShotList.ThumbH);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        Assert.Equal("IHDR", System.Text.Encoding.ASCII.GetString(png, 12, 4));
        // Inflate the one IDAT chunk and undo the row filters: the pixels come back exactly.
        int len = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        Assert.Equal("IDAT", System.Text.Encoding.ASCII.GetString(png, 37, 4));
        using var zs = new System.IO.Compression.ZLibStream(new MemoryStream(png, 41, len), System.IO.Compression.CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zs.CopyTo(raw);
        var r = raw.ToArray();
        int stride = ShotList.ThumbW * 3;
        Assert.Equal(ShotList.ThumbH * (stride + 1), r.Length);
        var px = new byte[ShotList.ThumbH * stride];
        for (int y = 0; y < ShotList.ThumbH; y++)
            for (int i = 0; i < stride; i++)
            {
                int a = i >= 3 ? px[y * stride + i - 3] : 0, b = y > 0 ? px[(y - 1) * stride + i] : 0, c = i >= 3 && y > 0 ? px[(y - 1) * stride + i - 3] : 0;
                int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                int pred = r[y * (stride + 1)] switch { 0 => 0, 1 => a, 2 => b, 4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c, var f => throw new InvalidDataException($"filter {f}") };
                px[y * stride + i] = (byte)(r[y * (stride + 1) + 1 + i] + pred);
            }
        Assert.Equal(t, px);
    }

    [Fact]
    public void NoImageIsMissingAndNoStoredThumbnailIsNewButNotAFailure()
    {
        var missing = ShotList.CompareThumbs(Thumb(Frame()), null);
        Assert.Equal(ThumbVerdict.Missing, missing.Verdict);
        Assert.True(missing.Failed);
        var fresh = ShotList.CompareThumbs(null, Thumb(Frame()));
        Assert.Equal(ThumbVerdict.New, fresh.Verdict);
        Assert.False(fresh.Failed);
        Assert.Equal("temperate_battle_close.png", ShotList.ThumbName("temperate_battle", "close"));
    }

    /// <summary>A 45 x 45 px patch of the thumbnail (6 % of it: units that vanished under a broken shader) stays under
    /// the whole-frame tolerances but moves 9 blocks: Changed.</summary>
    [Fact]
    public void AVanishedModelFailsOnItsBlocks()
    {
        static (byte, byte, byte)? Patch(int x, int y) => x >= 120 && x < 210 && y >= 60 && y < 150 ? ((byte)230, (byte)20, (byte)200) : null;
        var c = ShotList.CompareThumbs(Thumb(Frame()), Thumb(Frame(over: Patch)));
        Assert.True(c.MeanAbsDiff < ShotList.MaxMeanAbsDiff && c.ChangedShare < ShotList.MaxChangedShare, c.Describe());
        Assert.True(c.HotBlocks > ShotList.MaxHotBlocks, c.Describe());
        Assert.Equal(ThumbVerdict.Changed, c.Verdict);
        // A loose view (fire, smoke, waves) lets the same local change pass, not a blank frame or most of the frame.
        Assert.Equal(ThumbVerdict.Pass, ShotList.CompareThumbs(Thumb(Frame()), Thumb(Frame(over: Patch)), loose: true).Verdict);
        Assert.Equal(ThumbVerdict.Blank, ShotList.CompareThumbs(Thumb(Frame()), new byte[ShotList.ThumbW * ShotList.ThumbH * 3], loose: true).Verdict);
        var most = ShotList.CompareThumbs(Thumb(Frame()), Thumb(Frame(over: (x, _) => x < W * 3 / 4 ? ((byte)230, (byte)20, (byte)200) : null)), loose: true);
        Assert.Equal(ThumbVerdict.Changed, most.Verdict);
    }

    [Fact]
    public void AViewMarkedLooseParses()
    {
        var v = ShotList.ParseView("close=35 loose");
        Assert.True(v.Loose);
        Assert.Equal(35f, v.Dist);
        var f = ShotList.ParseView("mid=1,2,90  loose");
        Assert.True(f.Loose && f.HasFocus);
        Assert.Equal(90f, f.Dist);
        Assert.False(ShotList.ParseView("far=300").Loose);
        Assert.Equal("35", v.Spec); // the child's view argument carries no marker
    }
}
