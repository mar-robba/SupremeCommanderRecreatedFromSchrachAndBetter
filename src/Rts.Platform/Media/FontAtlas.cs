using System.Numerics;

namespace Rts.Platform.Media;

/// <summary>A letter in a <see cref="FontAtlas"/>, in pixels at the atlas' size: its picture, where it goes from the pen (which
/// stands at the top of the line) and how far the pen moves; Advance 0 = by the width of the picture.</summary>
public readonly record struct Glyph(int Codepoint, int OffsetX, int OffsetY, int Advance, RectF Rect);

/// <summary>
/// The letters of a font at one size on one picture, ready for a texture: every pixel is white with <see cref="Alpha"/> as alpha.
/// Two kinds: <see cref="Coverage"/>, drawn at its own size, and <see cref="Distance"/>, for a shader that draws any size from it.
/// Places and bytes are raylib's (LoadFontEx; LoadFontData + GenImageFontAtlas), so the text on screen does not change.
/// </summary>
public sealed class FontAtlas
{
    private readonly Dictionary<int, int> _indexOf = new();

    public int Size { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>One byte per pixel, rows from the top.</summary>
    public byte[] Alpha { get; private set; }
    public Glyph[] Glyphs { get; }

    /// <summary>How many pixels around the picture of a letter are drawn with it (its soft edge when the size is not the atlas').</summary>
    public int DrawnPadding { get; private init; }
    /// <summary>The texture shows its pixels as squares, without mixing neighbours.</summary>
    public bool Pixelated { get; private init; }

    /// <summary>Space around each picture of a <see cref="Coverage"/> atlas.</summary>
    public const int CoveragePadding = 4;

    /// <summary>Pixels between the lines of a text with line breaks.</summary>
    public const int LineSpacing = 2;

    /// <summary>The letters as they are at <paramref name="size"/> pixels, row after row.</summary>
    public static FontAtlas Coverage(TrueTypeFont font, int size, ReadOnlySpan<int> codepoints) =>
        new(font, size, codepoints, false, CoveragePadding) { DrawnPadding = CoveragePadding };

    /// <summary>The distances from the edges of the letters, packed tightly with <paramref name="padding"/> around each.</summary>
    public static FontAtlas Distance(TrueTypeFont font, int size, ReadOnlySpan<int> codepoints, int padding) => new(font, size, codepoints, true, padding);

    /// <summary>The small pixel font that needs no file, 10 pixels high.</summary>
    public static FontAtlas BuiltIn { get; } = new();

    private FontAtlas()
    {
        (Size, Width, Height, Pixelated) = (BuiltInFont.LetterHeight, BuiltInFont.Side, BuiltInFont.Side, true);
        (Alpha, Glyphs) = BuiltInFont.Build();
        IndexGlyphs();
    }

    private FontAtlas(TrueTypeFont font, int size, ReadOnlySpan<int> codepoints, bool distance, int padding)
    {
        Size = size;
        var found = new List<(int Codepoint, int Glyph)>();
        foreach (int c in codepoints)
            if (font.GlyphOf(c) is > 0 and var g) found.Add((c, g));
        Glyphs = new Glyph[found.Count];
        var pictures = new byte[found.Count][];
        float scale = font.ScaleForHeight(size);
        Parallel.For(0, found.Count, i => (Glyphs[i], pictures[i]) = Draw(font, size, scale, found[i].Codepoint, found[i].Glyph, distance));

        int total = 0;
        foreach (var g in Glyphs) total += (int)g.Rect.Width + 2 * padding;
        float area = total * (size + 2 * padding) * 1.2f;
        Width = (int)MathF.Pow(2, MathF.Ceiling(MathF.Log(MathF.Sqrt(area)) / MathF.Log(2)));
        Height = area < Width * Width / 2 ? Width / 2 : Width;
        if (distance) Pack(padding);
        else PlaceInRows(padding);

        Alpha = new byte[Width * Height];
        for (int i = 0; i < Glyphs.Length; i++)
        {
            var r = Glyphs[i].Rect;
            int x = (int)r.X, w = Math.Min((int)r.Width, Width - x);
            for (int y = 0; y < (int)r.Height && (int)r.Y + y < Height; y++)
                if (w > 0) pictures[i].AsSpan(y * (int)r.Width, w).CopyTo(Alpha.AsSpan(((int)r.Y + y) * Width + x));
        }
        for (int y = Height - 3; y < Height; y++) Alpha.AsSpan(y * Width + Width - 3, 3).Fill(255); // raylib's white corner, for shapes
        IndexGlyphs();
    }

    private void IndexGlyphs()
    {
        for (int i = Glyphs.Length - 1; i >= 0; i--) _indexOf[Glyphs[i].Codepoint] = i;
    }

    private static (Glyph, byte[]) Draw(TrueTypeFont font, int size, float scale, int codepoint, int glyph, bool distance)
    {
        int advance = (int)(font.Advance(glyph) * scale);
        if (codepoint is 0x20 or 0x3000)
            return (new(codepoint, 0, 0, Math.Max(advance, 0), new(0, 0, advance, size)), new byte[Math.Max(advance, 0) * size]);
        var (x0, y0, x1, y1) = font.PixelBox(glyph, scale);
        if (x0 == x1 || y0 == y1) return (new(codepoint, distance ? 0 : x0, distance ? 0 : y0, 0, new(0, 0, 0, 0)), []);
        int pad = distance ? GlyphDistance.Padding : 0, w = x1 - x0 + 2 * pad, h = y1 - y0 + 2 * pad;
        var outline = font.Outline(glyph);
        var picture = distance ? GlyphDistance.Render(outline, scale, x0 - pad, y0 - pad, x1 + pad, y1 + pad) : GlyphCoverage.Render(outline, scale, x0, y0, w, h);
        return (new(codepoint, x0 - pad, y0 - pad + (int)(font.Ascent * scale), advance, new(0, 0, w, h)), picture);
    }

    private void Place(int i, int x, int y) => Glyphs[i] = Glyphs[i] with { Rect = Glyphs[i].Rect with { X = x, Y = y } };

    private void PlaceInRows(int padding)
    {
        int x = padding, y = padding;
        for (int i = 0; i < Glyphs.Length; i++)
        {
            int w = (int)Glyphs[i].Rect.Width;
            if (x >= Width - w - 2 * padding)
            {
                x = padding;
                y += Size + 2 * padding;
                if (y > Height - Size - padding) Height *= 2;
            }
            Place(i, x, y);
            x += w + 2 * padding;
        }
    }

    /// <summary>
    /// The highest first, each at the lowest place where it fits (the skyline of what is placed: runs of (x, y) from left to right).
    /// Port of stb_rect_pack.h v1.01 (public domain / MIT, Sean Barrett, licence as in TrueTypeFont.cs), its default rule only.
    /// </summary>
    private void Pack(int padding)
    {
        int n = Glyphs.Length, align = (Width + n - 1) / Math.Max(n, 1);
        var skyline = new List<(int X, int Y)> { (0, 0), (Width, 1 << 30) };
        foreach (int i in Enumerable.Range(0, n).OrderByDescending(i => Glyphs[i].Rect.Height).ThenByDescending(i => Glyphs[i].Rect.Width))
        {
            int w = (int)Glyphs[i].Rect.Width + 2 * padding, h = (int)Glyphs[i].Rect.Height + 2 * padding;
            int wide = (w + align - 1) / align * align, best = -1, bestY = 1 << 30;
            for (int k = 0; skyline[k].X + wide <= Width; k++)
            {
                int y = 0;
                for (int j = k; skyline[j].X < skyline[k].X + wide; j++) y = Math.Max(y, skyline[j].Y);
                if (y < bestY) (best, bestY) = (k, y);
            }
            if (best < 0 || bestY + h > Height) throw new InvalidOperationException($"the letters do not fit in {Width}x{Height}");
            int x = skyline[best].X, next = best;
            while (next + 1 < skyline.Count && skyline[next + 1].X <= x + w) next++;
            var last = skyline[next];
            skyline.RemoveRange(best, next - best + 1);
            skyline.Insert(best, (x, bestY + h));
            skyline.Insert(best + 1, (Math.Max(last.X, x + w), last.Y));
            Place(i, x + padding, bestY + padding);
        }
    }

    /// <summary>The place in <see cref="Glyphs"/> of a character; a character the font does not have shows the question mark.</summary>
    public int IndexOf(int codepoint) => _indexOf.TryGetValue(codepoint, out int i) ? i : _indexOf.GetValueOrDefault('?');

    /// <summary>
    /// Width and height in pixels of a text drawn <paramref name="size"/> pixels high with <paramref name="spacing"/> pixels between the
    /// letters. '\n' starts a new line, '\0' ends the text; nothing to draw = (0, 0). The result is raylib's (MeasureTextEx) to the bit.
    /// </summary>
    public Vector2 Measure(ReadOnlySpan<char> text, float size, float spacing = 0)
    {
        int end = text.IndexOf('\0');
        if (end >= 0) text = text[..end];
        if (text.IsEmpty) return default;
        float width = 0, widest = 0, height = size;
        int letters = 0, most = 0; // the spaces are counted on the line with the most letters, even if it is not the widest
        foreach (var rune in text.EnumerateRunes())
        {
            letters++;
            if (rune.Value != '\n')
            {
                ref readonly var g = ref Glyphs[IndexOf(rune.Value)];
                width += g.Advance > 0 ? g.Advance : g.Rect.Width + g.OffsetX;
            }
            else
            {
                widest = Math.Max(widest, width);
                (letters, width) = (0, 0);
                height += size + LineSpacing;
            }
            most = Math.Max(most, letters);
        }
        return new(Math.Max(widest, width) * (size / Size) + (most - 1) * spacing, height);
    }
}
