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

    [Fact]
    public void AMissingCharacterShowsTheQuestionMark()
    {
        var atlas = FontAtlas.Coverage(TrueTypeFont.Load(FontFile(false))!, 12, UiFont.Codepoints);
        Assert.Equal('A', atlas.Glyphs[atlas.IndexOf('A')].Codepoint);
        Assert.Equal('?', atlas.Glyphs[atlas.IndexOf(0x4E2D)].Codepoint);
    }
}
