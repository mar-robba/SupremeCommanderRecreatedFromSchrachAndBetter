using System.Text.Json;
using Raylib_cs;
using Rts.Client.UI;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(I5) Faction skins: read from data/factions (no id in code), defaults = the pre-I5 look, robust parsing.</summary>
public class UiSkinTests
{
    private static UiSkin FactionSkin(string file) =>
        UiSkin.FromFactionJson(File.ReadAllText(Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "factions", file)));

    [Fact]
    public void EveryFactionFileHasADistinctSkin()
    {
        string dir = Path.Combine(Rts.Sim.Data.DataPaths.FindDataRoot(), "factions");
        var skins = Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal).Select(f => UiSkin.FromFactionJson(File.ReadAllText(f))).ToList();
        Assert.True(skins.Count >= 2);
        Assert.All(skins, s => Assert.NotSame(UiSkin.Default, s));
        Assert.Equal(skins.Count, skins.Select(s => (s.Panel, s.Edge, s.Accent, s.Style)).Distinct().Count());
    }

    [Fact]
    public void FactionFilesKeepTheirLook()
    {
        var uef = FactionSkin("uef.json");
        var cyb = FactionSkin("cybran.json");
        Assert.Equal(FrameStyle.Bracket, uef.Style);
        Assert.Equal(FrameStyle.Angular, cyb.Style);
        Assert.True(uef.Accent.B > uef.Accent.R, "UEF: steel blue");
        Assert.True(cyb.Accent.R > cyb.Accent.B && cyb.Edge.R > cyb.Edge.G, "Cybran: red");
        Assert.True(cyb.Notch > uef.Notch, "Cybran frames are more angular");
        // The UEF panel body is the pre-I5 panel (the look players knew stays the default faction's).
        Assert.Equal(UiSkin.Default.Panel, uef.Panel);
        Assert.Equal(UiSkin.Default.Accent, uef.Accent);
    }

    [Fact]
    public void MissingOrMalformedFieldsKeepTheDefault()
    {
        Assert.Same(UiSkin.Default, UiSkin.FromFactionJson("{ \"Id\": \"x\" }"));
        var s = UiSkin.FromFactionJson("""
            { // comment
              "Skin": { "Panel": "#zz0000", "Edge": "#102030", "Accent": "#10203040", "Style": "spiky", "Notch": 99, }
            }
            """);
        Assert.Equal(UiSkin.Default.Panel, s.Panel);
        Assert.Equal(new Color(16, 32, 48, 255), s.Edge);
        Assert.Equal(new Color(16, 32, 48, 64), s.Accent);
        Assert.Equal(UiSkin.Default.Style, s.Style);
        Assert.Equal(16f, s.Notch);
        Assert.Equal(UiSkin.Default, UiSkin.Parse(JsonDocument.Parse("[]").RootElement));
    }

    [Theory]
    [InlineData("#FFFFFF", true)]
    [InlineData("#00000080", true)]
    [InlineData("FFFFFF", false)]
    [InlineData("#FFF", false)]
    [InlineData("#GG0000", false)]
    [InlineData(null, false)]
    public void HexColours(string? hex, bool ok) => Assert.Equal(ok, UiSkin.TryHex(hex, out _));

    [Fact]
    public void FrameNotchesStayInsideSmallPanels()
    {
        var cyb = FactionSkin("cybran.json");
        var (tl, tr, br, bl) = Ui.FrameNotches(new Rectangle(0, 0, 400, 200), cyb, 1.5f);
        Assert.Equal(MathF.Round(cyb.Notch * 1.5f), tl);
        Assert.Equal(tl, br);
        Assert.Equal(0, tr);
        Assert.Equal(0, bl);
        var small = Ui.FrameNotches(new Rectangle(0, 0, 400, 20), cyb, 2f);
        Assert.True(small.Tl <= 5, "a quarter of the shorter side at most");
        var uef = Ui.FrameNotches(new Rectangle(0, 0, 300, 300), FactionSkin("uef.json"), 1f);
        Assert.True(uef.Tl == 0 && uef.Br == 0 && uef.Tr > 0 && uef.Bl > 0);
    }
}
