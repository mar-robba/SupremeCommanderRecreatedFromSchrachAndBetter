using Raylib_cs;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) Hands the letters of a <see cref="FontAtlas"/> to raylib, as the font its LoadFontEx would have made.</summary>
public static unsafe class MediaFont
{
    /// <summary>
    /// A raylib font with its texture; <see cref="Raylib.UnloadFont"/> frees all of it. Needs the window. With a
    /// <paramref name="canvas"/> the letters stand at the top left of a larger RGBA texture of that size, white and empty around them
    /// (the text shader knows a distance field by the size of its texture, UiFont.SdfCanvas).
    /// </summary>
    public static Font Load(FontAtlas atlas, (int Width, int Height)? canvas = null)
    {
        int n = atlas.Glyphs.Length;
        var font = new Font
        {
            BaseSize = atlas.Size, GlyphCount = n, GlyphPadding = atlas.DrawnPadding,
            Texture = LoadTexture(atlas, canvas),
            Recs = Raylib.New<Rectangle>((uint)n), Glyphs = Raylib.New<GlyphInfo>((uint)n),
        };
        for (int i = 0; i < n; i++)
        {
            var g = atlas.Glyphs[i];
            font.Recs[i] = new Rectangle(g.Rect.X, g.Rect.Y, g.Rect.Width, g.Rect.Height);
            font.Glyphs[i] = new GlyphInfo { Value = g.Codepoint, OffsetX = g.OffsetX, OffsetY = g.OffsetY, AdvanceX = g.Advance };
        }
        Raylib.SetTextureFilter(font.Texture, atlas.Pixelated ? TextureFilter.Point : TextureFilter.Bilinear);
        return font;
    }

    private static Texture2D LoadTexture(FontAtlas atlas, (int Width, int Height)? canvas)
    {
        var (w, h) = canvas ?? (atlas.Width, atlas.Height);
        int channels = canvas == null ? 2 : 4; // white and alpha, or R G B A
        var pixels = new byte[w * h * channels];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * channels;
                pixels.AsSpan(o, channels - 1).Fill(255);
                if (x < atlas.Width && y < atlas.Height) pixels[o + channels - 1] = atlas.Alpha[y * atlas.Width + x];
            }
        fixed (byte* p = pixels)
            return Raylib.LoadTextureFromImage(new Image
            {
                Data = p, Width = w, Height = h, Mipmaps = 1,
                Format = canvas == null ? PixelFormat.UncompressedGrayAlpha : PixelFormat.UncompressedR8G8B8A8,
            });
    }
}
