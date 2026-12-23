using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>(VK1) <see cref="Picture"/> and <see cref="Png"/> give raylib's pixels, byte by byte. No window. Goes when raylib goes (VK8).</summary>
public unsafe class MediaPictureTests
{
    private static readonly string Data = Rts.Sim.Data.DataPaths.FindDataRoot();
    private static readonly string[] Files = Directory.GetFiles(Data, "*.png", SearchOption.AllDirectories);

    /// <summary>Every colour next to every alpha, with whole areas of alpha 0 and 255; the seed changes the picture.</summary>
    private static Picture Noise(int width, int height, int seed)
    {
        var rng = new Random(seed);
        var p = new Picture(width, height);
        rng.NextBytes(p.Rgba);
        for (int i = 0; i < p.Pixels.Length; i++)
            if (rng.Next(3) == 0) p.Pixels[i] = p.Pixels[i] with { A = (byte)(rng.Next(2) * 255) };
        return p;
    }

    /// <summary>The game's pictures (the icon, the PNGs of data/) and odd sizes.</summary>
    private static List<Picture> Pictures()
    {
        var all = new List<Picture> { Noise(1, 1, 1), Noise(1, 7, 2), Noise(7, 1, 3), Noise(5, 3, 4), Noise(6, 6, 5), Noise(131, 77, 6), new(9, 4) };
        foreach (int size in new[] { 16, 33, 64, 256 }) all.Add(Taken(AppIcon.Build(size)));
        all.AddRange(Files.Select(Png.Load));
        return all;
    }

    private static Picture Taken(Image image)
    {
        var p = MediaPicture.FromImage(image);
        Raylib.UnloadImage(image);
        return p;
    }

    /// <summary>The same operation in raylib on a copy of its own.</summary>
    private delegate void Change(ref Image image);
    private static Picture InRaylib(Picture picture, Change change)
    {
        fixed (byte* p = picture.Rgba)
        {
            var image = Raylib.ImageCopy(MediaPicture.Borrow(picture, p));
            change(ref image);
            return Taken(image);
        }
    }

    private static void Same(Picture expected, Picture ours, string what)
    {
        Assert.Equal((what, expected.Width, expected.Height), (what, ours.Width, ours.Height));
        int different = 0;
        for (int i = 0; i < ours.Rgba.Length; i++) if (ours.Rgba[i] != expected.Rgba[i]) different++;
        Assert.Equal((what, 0), (what, different));
    }

    [Fact]
    public void ChangesAreRaylibs()
    {
        var back = new Colour(24, 26, 30, 200);
        Same(Taken(Raylib.GenImageColor(13, 5, new Color(24, 26, 30, 200))), new Picture(13, 5, back), "filled");
        foreach (var p in Pictures())
        {
            string what = $"{p.Width}x{p.Height}";
            var ours = p.Copy();
            ours.FlipVertical();
            Same(InRaylib(p, (ref Image i) => Raylib.ImageFlipVertical(ref i)), ours, what + " flipped");
            ours = p.Copy();
            ours.MakeOpaque();
            Same(InRaylib(p, (ref Image i) => Raylib.ImageFormat(ref i, PixelFormat.UncompressedR8G8B8)), ours, what + " opaque");
            foreach (var (x, y, w, h, thick) in new[] { (0, 0, p.Width, p.Height, 1), (2, 1, p.Width + 4, p.Height + 9, 2), (3, 2, 40, 30, 6) })
            {
                if (x >= p.Width || y >= p.Height) continue;
                ours = p.Copy();
                ours.Frame(x, y, w, h, thick, back);
                // raylib paints one pixel even of a side without length; the game's frames have none of those
                if (h > 2 * thick) Same(InRaylib(p, (ref Image i) => Raylib.ImageDrawRectangleLines(ref i, new Rectangle(x, y, w, h), thick, new Color(24, 26, 30, 200))), ours, $"{what} frame {thick}");
            }
        }
    }

    [Fact]
    public void DrawingOverIsRaylibs()
    {
        var pictures = Pictures().Where(p => p.Width <= 256).ToList();
        foreach (var under in new[] { new Picture(150, 90, new Colour(24, 26, 30)), Noise(150, 90, 7), new Picture(150, 90) })
            foreach (var over in pictures)
                foreach (var (x, y) in new[] { (0, 0), (17, 11), (-3, -2), (140, 80) })
                {
                    if (x + over.Width <= 0 || y + over.Height <= 0) continue;
                    var ours = under.Copy();
                    ours.Draw(over, x, y);
                    fixed (byte* o = over.Rgba)
                    {
                        var source = MediaPicture.Borrow(over, o);
                        var expected = InRaylib(under, (ref Image i) => Raylib.ImageDraw(ref i, source, new Rectangle(0, 0, source.Width, source.Height), new Rectangle(x, y, source.Width, source.Height), Color.White));
                        Same(expected, ours, $"{over.Width}x{over.Height} at {x},{y}");
                    }
                }
    }

    /// <summary>Every alpha over every alpha, for some colours.</summary>
    [Fact]
    public void EveryAlphaIsBlendedLikeRaylib()
    {
        var under = new Picture(256, 256);
        var over = new Picture(256, 256);
        for (int a = 0; a < 256; a++)
            for (int b = 0; b < 256; b++)
                (under[a, b], over[a, b]) = (new Colour(255, a * 7 & 255, 3, a), new Colour(b * 5 & 255, 255, 130, b));
        var ours = under.Copy();
        ours.Draw(over, 0, 0);
        for (int i = 0; i < ours.Pixels.Length; i++)
        {
            var (u, o) = (under.Pixels[i], over.Pixels[i]);
            var c = Raylib.ColorAlphaBlend(new Color(u.R, u.G, u.B, u.A), new Color(o.R, o.G, o.B, o.A), Color.White);
            var expected = new Colour(c.R, c.G, c.B, c.A);
            if (expected != ours.Pixels[i]) Assert.Fail($"{o} over {u}: {ours.Pixels[i]}, raylib {expected}");
        }
    }

    [Fact]
    public void FilesAreReadLikeRaylibAndItReadsOurs()
    {
        Assert.NotEmpty(Files);
        string dir = Directory.CreateTempSubdirectory("rts-png").FullName;
        try
        {
            foreach (var file in Files) Same(Taken(Raylib.LoadImage(file)), Png.Load(file), file);
            int n = 0;
            foreach (var p in Pictures())
            {
                string path = Path.Combine(dir, $"{n++}.png");
                Png.Save(p, path);
                Same(p, Taken(Raylib.LoadImage(path)), "ours read by raylib");
                Same(p, Png.Load(path), "ours read by us");
                foreach (var format in new[] { PixelFormat.UncompressedR8G8B8A8, PixelFormat.UncompressedR8G8B8, PixelFormat.UncompressedGrayscale, PixelFormat.UncompressedGrayAlpha })
                    fixed (byte* d = p.Rgba)
                    {
                        var image = Raylib.ImageCopy(MediaPicture.Borrow(p, d));
                        Raylib.ImageFormat(ref image, format);
                        Assert.True(Raylib.ExportImage(image, path));
                        Same(Taken(image), Png.Load(path), $"{p.Width}x{p.Height} {format} written by raylib");
                    }
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>Any changed byte and any cut is an error, never another picture.</summary>
    [Fact]
    public void ADamagedFileIsAnError()
    {
        var good = Png.Write(Noise(9, 7, 8));
        for (int i = 0; i < good.Length; i++)
        {
            var bad = (byte[])good.Clone();
            bad[i] ^= 0x41;
            Assert.Throws<InvalidDataException>(() => Png.Read(bad));
            Assert.Throws<InvalidDataException>(() => Png.Read(good.AsSpan(0, i)));
        }
        Assert.Throws<ArgumentException>(() => new Picture(3, 3, new byte[35]));
        Assert.Throws<ArgumentException>(() => new Picture(0, 3));
    }
}
