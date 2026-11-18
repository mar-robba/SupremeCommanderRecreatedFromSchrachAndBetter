using Rts.Client.UI;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(I5) Interface font rules: the shipped file comes first and exists, SDF from 20 px, the atlas marker size.</summary>
public class UiFontTests
{
    [Fact]
    public void ShippedFontIsFirstCandidateAndExistsWithItsLicence()
    {
        string root = Rts.Sim.Data.DataPaths.FindDataRoot();
        foreach (bool bold in new[] { false, true })
        {
            string first = UiFont.Candidates(root, bold).First();
            Assert.StartsWith(Path.Combine(root, "fonts"), first);
            Assert.True(File.Exists(first), first);
        }
        Assert.True(File.Exists(Path.Combine(root, "fonts", "LICENSE-DejaVu.txt")));
        Assert.DoesNotContain(UiFont.Candidates(null, false), p => p.Contains(Path.Combine("data", "fonts")));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(75, true)]
    public void SdfFromTwentyPixels(int px, bool sdf) => Assert.Equal(sdf, UiFont.UsesSdf(px));

    [Theory]
    [InlineData(512, 256, 512, 512, 512, 513)]
    [InlineData(1024, 513, 512, 256, 1024, 513)]
    [InlineData(0, 0, 0, 0, 1, 1)]
    public void SdfCanvasCoversBothAtlasesWithAnOddHeight(int w0, int h0, int w1, int h1, int w, int h)
    {
        var c = UiFont.SdfCanvas(w0, h0, w1, h1);
        Assert.Equal((w, h), c);
        Assert.Equal(1, c.H % 2);
    }

    [Fact]
    public void CodepointsCoverAsciiLatin1AndHudSymbols()
    {
        Assert.Contains('A', UiFont.Codepoints);
        Assert.Contains(0xE9, UiFont.Codepoints); // é
        Assert.Contains(0x2026, UiFont.Codepoints); // …
        Assert.Equal(UiFont.Codepoints.Length, UiFont.Codepoints.Distinct().Count());
    }
}
