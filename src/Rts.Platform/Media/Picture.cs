using System.Runtime.InteropServices;

namespace Rts.Platform.Media;

/// <summary>
/// (VK1) A picture in memory: rows from the top, four bytes R G B A per pixel, straight alpha. A file with one or three channels becomes this
/// too, opaque. Files: <see cref="Png"/>. What is drawn outside its edges is left out.
/// </summary>
public sealed class Picture
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Rgba { get; }
    public Span<Colour> Pixels => MemoryMarshal.Cast<byte, Colour>(Rgba.AsSpan());

    public Picture(int width, int height, byte[] rgba)
    {
        if (width <= 0 || height <= 0 || rgba.Length != 4L * width * height)
            throw new ArgumentException($"a picture of {width}x{height} pixels does not have {rgba.Length} bytes");
        (Width, Height, Rgba) = (width, height, rgba);
    }

    public Picture(int width, int height, Colour fill = default) : this(width, height, new byte[checked(4 * width * height)])
    {
        if (fill != default) Pixels.Fill(fill);
    }

    public Colour this[int x, int y]
    {
        get => Row(y)[x];
        set => Row(y)[x] = value;
    }

    public Span<Colour> Row(int y) => Pixels.Slice(y * Width, Width);

    public Picture Copy() => new(Width, Height, (byte[])Rgba.Clone());

    /// <summary>The first row becomes the last (what a card gives back starts from the bottom).</summary>
    public void FlipVertical()
    {
        var kept = new Colour[Width];
        for (int y = 0; y < Height / 2; y++)
        {
            Row(y).CopyTo(kept);
            Row(Height - 1 - y).CopyTo(Row(y));
            kept.CopyTo(Row(Height - 1 - y));
        }
    }

    /// <summary>Alpha 255 everywhere, the colours stay.</summary>
    public void MakeOpaque()
    {
        for (int i = 3; i < Rgba.Length; i += 4) Rgba[i] = 255;
    }

    /// <summary>Puts <paramref name="source"/> over this with its corner at (x, y), each pixel by its alpha.</summary>
    public void Draw(Picture source, int x, int y)
    {
        int left = Math.Max(0, -x), right = Math.Min(source.Width, Width - x);
        if (left >= right) return;
        for (int sy = Math.Max(0, -y); sy < source.Height && y + sy < Height; sy++)
        {
            var from = source.Row(sy)[left..right];
            var to = Row(y + sy).Slice(x + left, right - left);
            for (int i = 0; i < from.Length; i++) to[i] = Over(to[i], from[i]);
        }
    }

    /// <summary>raylib's ColorAlphaBlend (zlib licence, as in BuiltInFont.cs) without its tint, in integers: the rounding is part of it.</summary>
    private static Colour Over(Colour under, Colour over)
    {
        if (over.A == 0) return under;
        if (over.A == 255) return over;
        uint alpha = (uint)over.A + 1, a = (byte)((alpha * 256 + under.A * (256 - alpha)) >> 8);
        if (a == 0) return new(255, 255, 255, 0);
        byte Mix(byte o, byte u) => (byte)((o * alpha * 256 + (uint)u * under.A * (256 - alpha)) / a >> 8);
        return new(Mix(over.R, under.R), Mix(over.G, under.G), Mix(over.B, under.B), (byte)a);
    }

    /// <summary>This picture in another size, as raylib's ImageResize makes it: smooth, each pixel weighs by its alpha.</summary>
    public Picture Resized(int width, int height) => width == Width && height == Height ? Copy() : PictureResize.Run(this, width, height);

    /// <summary>
    /// One line of text in the built-in pixel font, its top left corner at (x, y), <paramref name="size"/> pixels high (from 10 up) and with
    /// hard edges, for contact sheets. Port of raylib's ImageDrawText (zlib licence, as in BuiltInFont.cs).
    /// </summary>
    public void DrawText(string text, int x, int y, int size, Colour colour)
    {
        var font = FontAtlas.BuiltIn;
        var measured = font.Measure(text, font.Size, 1);
        if (measured.X < 1) return;
        if (colour.A is > 0 and < 255) colour.A++; // raylib blends each letter over nothing first, which rounds this way
        var line = new Picture((int)measured.X, (int)measured.Y);
        int pen = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var letter = font.Glyphs[font.IndexOf(rune.Value)].Rect;
            for (int gy = 0; gy < (int)letter.Height; gy++)
                for (int gx = 0; gx < (int)letter.Width && pen + gx < line.Width; gx++)
                    if (font.Alpha[((int)letter.Y + gy) * font.Width + (int)letter.X + gx] != 0) line[pen + gx, gy] = colour;
            pen += (int)letter.Width + 1;
        }
        float scale = size / measured.Y;
        Draw(line.Nearest((int)(measured.X * scale), (int)(measured.Y * scale)), x, y);
    }

    private Picture Nearest(int width, int height)
    {
        var result = new Picture(width, height);
        int stepX = (Width << 16) / width + 1, stepY = (Height << 16) / height + 1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) result[x, y] = this[x * stepX >> 16, y * stepY >> 16];
        return result;
    }

    /// <summary>Overwrites a rectangle, alpha included.</summary>
    public void Fill(int x, int y, int width, int height, Colour colour)
    {
        int left = Math.Max(0, x), right = Math.Min(Width, x + width);
        if (left >= right) return;
        for (int row = Math.Max(0, y); row < Math.Min(Height, y + height); row++) Row(row)[left..right].Fill(colour);
    }

    /// <summary>The four sides of a rectangle, <paramref name="thick"/> pixels inwards.</summary>
    public void Frame(int x, int y, int width, int height, int thick, Colour colour)
    {
        Fill(x, y, width, thick, colour);
        Fill(x, y + thick, thick, height - 2 * thick, colour);
        Fill(x + width - thick, y + thick, thick, height - 2 * thick, colour);
        Fill(x, y + height - thick, width, thick, colour);
    }
}
