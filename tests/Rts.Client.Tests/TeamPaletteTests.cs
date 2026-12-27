using Rts.Platform;
using Rts.Client.UI;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>
/// (I5) The colour-blind team palette stays distinguishable: every pair of its 8 colours is at least
/// <see cref="MinDeltaE"/> apart in CIE Lab (ΔE76, D65) for normal vision and under simulated deuteranopia and
/// protanopia (Machado, Oliveira and Fernandes 2009, severity 1.0, applied in linear sRGB). Measured: normal 26.4,
/// deuteranopia 14.6 (reddish purple vs grey), protanopia 20.7.
/// </summary>
public class TeamPaletteTests
{
    private const double MinDeltaE = 12;

    private static readonly double[,] Deuteranopia =
        { { 0.367322, 0.860646, -0.227968 }, { 0.280085, 0.672501, 0.047413 }, { -0.011820, 0.042940, 0.968881 } };
    private static readonly double[,] Protanopia =
        { { 0.152286, 1.052583, -0.204868 }, { 0.114503, 0.786281, 0.099216 }, { -0.003882, -0.048116, 1.051998 } };

    private static double Linear(byte c)
    {
        double v = c / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static double[] Simulate(double[,]? m, Colour c)
    {
        double[] rgb = [Linear(c.R), Linear(c.G), Linear(c.B)];
        if (m == null) return rgb;
        var o = new double[3];
        for (int i = 0; i < 3; i++) o[i] = Math.Clamp(m[i, 0] * rgb[0] + m[i, 1] * rgb[1] + m[i, 2] * rgb[2], 0, 1);
        return o;
    }

    private static (double L, double A, double B) Lab(double[] rgb)
    {
        double x = 0.4124 * rgb[0] + 0.3576 * rgb[1] + 0.1805 * rgb[2];
        double y = 0.2126 * rgb[0] + 0.7152 * rgb[1] + 0.0722 * rgb[2];
        double z = 0.0193 * rgb[0] + 0.1192 * rgb[1] + 0.9505 * rgb[2];
        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116;
        double fx = F(x / 0.95047), fy = F(y), fz = F(z / 1.08883);
        return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    private static double MinPairwise(double[,]? m)
    {
        var labs = TeamPalette.OkabeIto.Select(c => Lab(Simulate(m, c))).ToArray();
        double min = double.MaxValue;
        for (int i = 0; i < labs.Length; i++)
            for (int j = i + 1; j < labs.Length; j++)
            {
                var (a, b) = (labs[i], labs[j]);
                min = Math.Min(min, Math.Sqrt((a.L - b.L) * (a.L - b.L) + (a.A - b.A) * (a.A - b.A) + (a.B - b.B) * (a.B - b.B)));
            }
        return min;
    }

    [Fact]
    public void EightColoursStayApartForNormalDeuteranAndProtanVision()
    {
        Assert.Equal(8, TeamPalette.OkabeIto.Length);
        Assert.True(MinPairwise(null) >= MinDeltaE, $"normal {MinPairwise(null):F1}");
        Assert.True(MinPairwise(Deuteranopia) >= MinDeltaE, $"deuteranopia {MinPairwise(Deuteranopia):F1}");
        Assert.True(MinPairwise(Protanopia) >= MinDeltaE, $"protanopia {MinPairwise(Protanopia):F1}");
    }

    [Fact]
    public void LobbyKeepsColoursAndColourBlindRemapsByArmy()
    {
        var lobby = new Colour(1, 2, 3, 255);
        Assert.Equal(lobby, TeamPalette.ArmyColor(TeamPalette.Lobby, 3, lobby));
        Assert.Equal(TeamPalette.OkabeIto[3], TeamPalette.ArmyColor(TeamPalette.ColourBlind, 3, lobby));
        Assert.Equal(TeamPalette.OkabeIto[1], TeamPalette.ArmyColor(TeamPalette.ColourBlind, 9, lobby));
        Assert.Equal(lobby, TeamPalette.ArmyColor(TeamPalette.ColourBlind, -1, lobby));
    }

    [Fact]
    public void AlliesShareADotShape()
    {
        Assert.Equal(TeamPalette.MarkOf(0, 2), TeamPalette.MarkOf(5, 2));
        Assert.NotEqual(TeamPalette.MarkOf(0, 1), TeamPalette.MarkOf(1, 2));
        Assert.Equal(DotMark.Circle, TeamPalette.MarkOf(0, 0));
        Assert.Equal(DotMark.Square, TeamPalette.MarkOf(1, 0));
        Assert.Equal(DotMark.Circle, TeamPalette.MarkOf(4, 0));
    }

    [Fact]
    public void HudPaletteAndUiGalleryOptionsParse()
    {
        var o = ClientOptions.Parse(["--ui-gallery", "x.png", "--hud", "palette=cvd"]);
        Assert.Equal("x.png", o.UiGallery);
        Assert.Equal(StartScreen.MainMenu, o.StartScreen); // the gallery never starts a game
        var s = new Menus.AppSettings();
        UiLayout.ApplySpec(s, "palette=cvd");
        Assert.Equal(TeamPalette.ColourBlind, s.TeamPalette);
        UiLayout.ApplySpec(s, "palette=lobby");
        Assert.Equal(TeamPalette.Lobby, s.TeamPalette);
        Assert.Throws<ArgumentException>(() => UiLayout.ApplySpec(s, "palette=pink"));
    }
}
