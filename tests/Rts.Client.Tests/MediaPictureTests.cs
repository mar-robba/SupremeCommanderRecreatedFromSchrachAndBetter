using System.Buffers.Binary;
using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>(VK1) <see cref="Picture"/> and <see cref="Png"/> give raylib's pixels, byte by byte. No window. Goes when raylib goes (VK8).</summary>
public unsafe class MediaPictureTests
{
    private static readonly string Data = Rts.Sim.Data.DataPaths.FindDataRoot();
    private static readonly string[] Files = Directory.GetFiles(Data, "*.png", SearchOption.AllDirectories);
    private static readonly Picture[] Whole = [.. Files.Select(Png.Load)];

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

    /// <summary>The top left corner of a picture, at most this large.</summary>
    private static Picture Cut(Picture p, int width, int height)
    {
        var cut = new Picture(Math.Min(width, p.Width), Math.Min(height, p.Height));
        cut.Draw(p, 0, 0);
        return cut;
    }

    /// <summary>The game's pictures (the icon, a piece of each PNG of data/) and odd sizes.</summary>
    private static List<Picture> Pictures()
    {
        var all = new List<Picture> { Noise(1, 1, 1), Noise(1, 7, 2), Noise(7, 1, 3), Noise(5, 3, 4), Noise(6, 6, 5), Noise(131, 77, 6), new(9, 4) };
        foreach (int size in new[] { 16, 33, 64, 256 }) all.Add(AppIcon.Build(size));
        all.AddRange(Whole.Select(p => Cut(p, 203, 150)));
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
        var pictures = Pictures();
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

    /// <summary>The contact sheets make pictures 2 or 3 times smaller; the other sizes are there for the edges and the repeated weights.</summary>
    [Fact]
    public void ResizingIsRaylibs()
    {
        foreach (var p in Pictures())
            foreach (var (w, h) in new[]
                     {
                         (p.Width / 2, p.Height / 2), (p.Width / 3, p.Height / 3), (p.Width * 2, p.Height * 2), (p.Width * 3 / 2, p.Height * 5 / 4),
                         (p.Width, p.Height), (p.Width, p.Height / 2), (p.Width * 2 / 7, p.Height * 5 / 3), (p.Width / 11, p.Height / 12), (13, 9), (1, 1),
                     })
                if (w > 0 && h > 0) Resize(p, w, h);
        var shot = Cut(Whole.MaxBy(p => p.Width)!, 1280, 720);
        shot.MakeOpaque();
        Resize(shot, 640, 360);
        Resize(shot, 427, 240);
        for (int w = 5; w < 90; w++) Resize(Noise(41, 500, w), w, 500); // many right edges, where stb starts further left

        static void Resize(Picture p, int w, int h) =>
            Same(InRaylib(p, (ref Image i) => Raylib.ImageResize(ref i, w, h)), p.Resized(w, h), $"{p.Width}x{p.Height} to {w}x{h}");
    }

    /// <summary>raylib's own steps of ImageDrawText: without a window it has no default font, so it gets one made of our letters.</summary>
    [Fact]
    public void TextIsRaylibs()
    {
        var atlas = FontAtlas.BuiltIn;
        var letters = new GlyphInfo[atlas.Glyphs.Length];
        var places = new Rectangle[letters.Length];
        var alpha = new Picture(atlas.Width, atlas.Height);
        for (int i = 0; i < atlas.Alpha.Length; i++) alpha.Pixels[i] = new Colour(255, 255, 255, (int)atlas.Alpha[i]);
        fixed (GlyphInfo* g = letters)
        fixed (Rectangle* r = places)
        fixed (byte* a = alpha.Rgba)
        {
            for (int i = 0; i < letters.Length; i++)
            {
                var at = atlas.Glyphs[i].Rect;
                places[i] = new Rectangle(at.X, at.Y, at.Width, at.Height);
                letters[i] = new GlyphInfo { Value = atlas.Glyphs[i].Codepoint, Image = Raylib.ImageFromImage(MediaPicture.Borrow(alpha, a), places[i]) };
            }
            var font = new Font { BaseSize = atlas.Size, GlyphCount = letters.Length, Texture = new Texture2D { Id = 1 }, Glyphs = g, Recs = r };
            foreach (string text in new[] { "forest  near  GPU 3.25 ms", "FAIL 12.5%  ÀÈìòù ÿ €?", "x", " ", "" })
                foreach (int size in new[] { 10, 18, 40, 25 })
                    foreach (var (x, y, a255) in new[] { (6, 3, 255), (-9, -4, 255), (100, 30, 255), (6, 3, 130), (6, 3, 1), (6, 3, 254), (6, 3, 0) })
                    {
                        var ours = Noise(300, 60, 10);
                        var expected = InRaylib(ours, (ref Image i) =>
                        {
                            var line = Raylib.ImageTextEx(font, text, atlas.Size, 1, new Color(240, 60, 50, a255));
                            if (line.Width == 0) return;
                            Raylib.ImageResizeNN(ref line, (int)(line.Width * (size / 10f)), (int)(line.Height * (size / 10f)));
                            Raylib.ImageDraw(ref i, line, new Rectangle(0, 0, line.Width, line.Height), new Rectangle(x, y, line.Width, line.Height), Color.White);
                            Raylib.UnloadImage(line);
                        });
                        ours.DrawText(text, x, y, size, new Colour(240, 60, 50, a255));
                        Same(expected, ours, $"'{text}' {size} at {x},{y}, alpha {a255}");
                    }
            foreach (var letter in letters) Raylib.UnloadImage(letter.Image);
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
            for (int i = 0; i < Files.Length; i++) Same(Taken(Raylib.LoadImage(Files[i])), Whole[i], Files[i]);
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
        // a header with a right check sum and a size whose bytes do not fit a long
        foreach (int side in new[] { int.MaxValue, 1 << 30, 40000 })
        {
            var huge = (byte[])good.Clone();
            BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(16), side);
            BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(20), side);
            uint sum = uint.MaxValue;
            foreach (byte b in huge.AsSpan(12, 17)) { sum ^= b; for (int bit = 0; bit < 8; bit++) sum = sum >> 1 ^ (0u - (sum & 1) & 0xEDB88320); }
            BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(29), ~sum);
            Assert.Throws<InvalidDataException>(() => Png.Read(huge));
        }
        Assert.Throws<ArgumentException>(() => new Picture(3, 3, new byte[35]));
        Assert.Throws<ArgumentException>(() => new Picture(0, 3));
    }

    /// <summary>raylib gave an empty picture for a file that is missing or broken, and false for one it could not write; the callers went on.
    /// Theirs is the same now: a tile without a picture, a thumbnail that is missing, exit code 1 for a picture somebody asked for.</summary>
    [Fact]
    public void WhoCanDoWithoutAPictureGoesOn()
    {
        string dir = Directory.CreateTempSubdirectory("rts_pictures_").FullName;
        int exit = Environment.ExitCode;
        try
        {
            var picture = Noise(9, 7, 8);
            string good = Path.Combine(dir, "good.png"), cut = Path.Combine(dir, "cut.png"), text = Path.Combine(dir, "text.png"), nowhere = Path.Combine(dir, "no such folder", "p.png");
            Assert.True(ShotCapture.Export(picture, good));
            Same(picture, Png.TryLoad(good)!, "written and read");
            Assert.NotNull(ShotList.LoadThumb(good));
            File.WriteAllBytes(cut, File.ReadAllBytes(good)[..60]);
            File.WriteAllText(text, "no picture");
            foreach (string bad in new[] { cut, text, nowhere, dir })
            {
                Assert.Null(Png.TryLoad(bad));
                Assert.Null(ShotList.LoadThumb(bad));
            }
            Assert.False(Png.TrySave(picture, nowhere));
            Assert.False(Png.TrySave(picture, dir)); // a folder: no right to write it
            Environment.ExitCode = 0;
            Assert.False(ShotCapture.Export(picture, nowhere));
            Assert.Equal(1, Environment.ExitCode);
        }
        finally
        {
            Environment.ExitCode = exit;
            Directory.Delete(dir, true);
        }
    }
}
