using Raylib_cs;
using Rts.Client.UI;
using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) The letters of Rts.Platform.Media are raylib's: same glyphs, same places, same bytes, for the fonts, characters and
/// sizes the game loads. Needs no window: raylib makes the pictures on the CPU. Goes when raylib goes (VK8).
/// </summary>
public unsafe class MediaFontTests
{
    private static byte[] FontFile(bool bold) =>
        File.ReadAllBytes(Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "fonts", bold ? UiFont.BoldFile : UiFont.RegularFile));

    /// <summary>raylib's atlas of the same letters against ours; returns the number of letters compared.</summary>
    private static int Compare(byte[] file, FontAtlas ours, int size, FontType type, int padding, int packing)
    {
        int n = 0;
        GlyphInfo* glyphs;
        fixed (byte* d = file)
        fixed (int* cp = UiFont.Codepoints)
            glyphs = Raylib.LoadFontData(d, file.Length, size, cp, UiFont.Codepoints.Length, type, &n);
        Rectangle* recs = null;
        var atlas = Raylib.GenImageFontAtlas(glyphs, &recs, n, size, padding, packing);
        try
        {
            string what = $"{type} {size} px";
            Assert.Equal((what, n), (what, ours.Glyphs.Length));
            Assert.Equal((what, atlas.Width, atlas.Height), (what, ours.Width, ours.Height));
            for (int i = 0; i < n; i++)
            {
                var g = ours.Glyphs[i];
                Assert.Equal((what, glyphs[i].Value, glyphs[i].OffsetX, glyphs[i].OffsetY, glyphs[i].AdvanceX, recs[i].X, recs[i].Y, recs[i].Width, recs[i].Height),
                    (what, g.Codepoint, g.OffsetX, g.OffsetY, g.Advance, g.Rect.X, g.Rect.Y, g.Rect.Width, g.Rect.Height));
            }
            Assert.Equal(PixelFormat.UncompressedGrayAlpha, atlas.Format);
            var theirs = new ReadOnlySpan<byte>(atlas.Data, atlas.Width * atlas.Height * 2);
            int different = 0;
            for (int i = 0; i < ours.Alpha.Length; i++)
                if (theirs[2 * i] != 255 || theirs[2 * i + 1] != ours.Alpha[i]) different++;
            Assert.Equal((what, 0), (what, different));
            Assert.Contains(ours.Alpha, a => a is > 0 and < 255); // something was drawn
            return n;
        }
        finally
        {
            Raylib.UnloadImage(atlas);
            Raylib.UnloadFontData(glyphs, n);
            Raylib.MemFree(recs);
        }
    }

    /// <summary>Below SdfMinPx the interface loads one atlas per size; larger text uses them too when the shader fails.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void BitmapLettersAreRaylibs(bool bold)
    {
        var file = FontFile(bold);
        var font = TrueTypeFont.Load(file)!;
        for (int size = 9; size <= 64; size++)
            Assert.Equal(UiFont.Codepoints.Length, Compare(file, FontAtlas.Coverage(font, size, UiFont.Codepoints), size, FontType.Default, FontAtlas.CoveragePadding, 0));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void DistanceLettersAreRaylibs(bool bold)
    {
        var file = FontFile(bold);
        var font = TrueTypeFont.Load(file)!;
        foreach (int size in new[] { UiFont.SdfBaseSize, 23, 64 })
            Compare(file, FontAtlas.Distance(font, size, UiFont.Codepoints, UiFont.SdfAtlasPadding), size, FontType.Sdf, UiFont.SdfAtlasPadding, 1);
    }

    /// <summary>The fonts of the system that stand in when data/fonts is missing (those this machine has).</summary>
    [Fact]
    public void SystemFontsAreRaylibsToo()
    {
        foreach (var path in UiFont.Candidates(null, false).Concat(UiFont.Candidates(null, true)).Where(File.Exists))
        {
            var file = File.ReadAllBytes(path);
            var font = TrueTypeFont.Load(file);
            Assert.True(font != null, path);
            Compare(file, FontAtlas.Coverage(font, 15, UiFont.Codepoints), 15, FontType.Default, FontAtlas.CoveragePadding, 0);
            Compare(file, FontAtlas.Distance(font, 40, UiFont.Codepoints, UiFont.SdfAtlasPadding), 40, FontType.Sdf, UiFont.SdfAtlasPadding, 1);
        }
    }

    [Fact]
    public void WhatIsNotAFontIsNull()
    {
        Assert.Null(TrueTypeFont.Load([]));
        Assert.Null(TrueTypeFont.Load(new byte[4000]));
        Assert.Null(TrueTypeFont.Load(FontFile(false)[..3000]));
    }

    /// <summary>raylib's MeasureTextEx, bit for bit, on a font of raylib's own (it asks for a texture number, never for a window).</summary>
    [Fact]
    public void TextIsAsWideAsRaylibsToTheBit()
    {
        string[] texts =
        [
            "", " ", "A", "Massa +12,5  Energia −340", "Perché l'unità è già lì: più di 100 €", "due\nrighe", "la prima è lunga\ncorta\n", "\n", "\n\nx",
            "iiiiiiii\nMMMM", "a\0b", "\0", "中文 non c'è", "tab\tqui", "😀 fuori", "meta\uD83D", "→ • … — – ≈", new string('W', 300),
        ];
        int compared = 0;
        foreach (bool bold in new[] { false, true })
        {
            var file = FontFile(bold);
            var ttf = TrueTypeFont.Load(file)!;
            foreach (var (type, atlasSize) in new[] { (FontType.Default, 9), (FontType.Default, 13), (FontType.Default, 19), (FontType.Sdf, UiFont.SdfBaseSize) })
            {
                var ours = type == FontType.Sdf ? FontAtlas.Distance(ttf, atlasSize, UiFont.Codepoints, UiFont.SdfAtlasPadding)
                    : FontAtlas.Coverage(ttf, atlasSize, UiFont.Codepoints);
                int n = 0;
                GlyphInfo* glyphs;
                fixed (byte* d = file)
                fixed (int* cp = UiFont.Codepoints)
                    glyphs = Raylib.LoadFontData(d, file.Length, atlasSize, cp, UiFont.Codepoints.Length, type, &n);
                Rectangle* recs = null;
                Raylib.UnloadImage(Raylib.GenImageFontAtlas(glyphs, &recs, n, atlasSize, type == FontType.Sdf ? UiFont.SdfAtlasPadding : 4, type == FontType.Sdf ? 1 : 0));
                var theirs = new Font { BaseSize = atlasSize, GlyphCount = n, Texture = new Texture2D { Id = 1 }, Recs = recs, Glyphs = glyphs };
                foreach (var text in texts)
                    foreach (float size in type == FontType.Sdf ? [20, 23, 40, 71] : new float[] { atlasSize })
                        foreach (float spacing in new[] { 0, 1, 2.5f })
                        {
                            Assert.Equal((text, size, spacing, Raylib.MeasureTextEx(theirs, text, size, spacing)), (text, size, spacing, ours.Measure(text, size, spacing)));
                            compared++;
                        }
                Raylib.UnloadFontData(glyphs, n);
                Raylib.MemFree(recs);
            }
        }
        Assert.Equal(2 * (3 + 4) * 3 * texts.Length, compared);
    }

    /// <summary>raylib makes its built-in font only with a window: this is the digest of its letters, places and pixels, read from raylib 6.0
    /// (2026-12-23) in a hidden one.</summary>
    [Fact]
    public void TheBuiltInFontIsRaylibs()
    {
        var font = FontAtlas.BuiltIn;
        Assert.Equal((10, 128, 128, 224), (font.Size, font.Width, font.Height, font.Glyphs.Length));
        Assert.Equal("F9CE82BD2E2BB9E7", Digest(font));
    }

    /// <summary>One line per letter, then the alpha of the atlas.</summary>
    internal static string Digest(FontAtlas font)
    {
        var text = string.Join("\n", font.Glyphs.Select(g => FormattableString.Invariant($"{g.Codepoint} {g.OffsetX} {g.OffsetY} {g.Advance} {g.Rect.X} {g.Rect.Y} {g.Rect.Width} {g.Rect.Height}")));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([.. System.Text.Encoding.ASCII.GetBytes(text), .. font.Alpha]))[..16];
    }

    [Fact]
    public void AMissingCharacterShowsTheQuestionMark()
    {
        var atlas = FontAtlas.Coverage(TrueTypeFont.Load(FontFile(false))!, 12, UiFont.Codepoints);
        Assert.Equal('A', atlas.Glyphs[atlas.IndexOf('A')].Codepoint);
        Assert.Equal('?', atlas.Glyphs[atlas.IndexOf(0x4E2D)].Codepoint);
    }
}
