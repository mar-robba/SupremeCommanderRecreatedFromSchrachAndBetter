using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Materials;

namespace Rts.Client.Tests;

/// <summary>(V3) The unit material table (<see cref="UnitMaterials"/>): appended tags stay "metal" for older shaders,
/// kinds from tag and value, style by faction, two detail scales, sane surface classes.</summary>
public class UnitMaterialsTests
{
    [Fact]
    public void AppendedTagsReadAsMetalInOlderShaders()
    {
        foreach (byte t in new[] { UnitMaterials.TagDark, UnitMaterials.TagGlass, UnitMaterials.TagTread })
        {
            Assert.True(t / 255f >= 0.75f, $"tag {t} must bin as metal (>= 0.75)");
            Assert.NotEqual(Mat.Metal, t);
        }
        Assert.Equal(MaterialKind.Team, UnitMaterials.KindOf(215, 215, 215, Mat.Team));
        Assert.Equal(MaterialKind.Glow, UnitMaterials.KindOf(255, 70, 50, Mat.Glow));
        Assert.Equal(MaterialKind.Metal, UnitMaterials.KindOf(116, 122, 131, Mat.Metal));
        Assert.Equal(MaterialKind.DarkMetal, UnitMaterials.KindOf(46, 49, 54, Mat.Metal)); // dark by value
        Assert.Equal(MaterialKind.Glass, UnitMaterials.KindOf(40, 62, 84, UnitMaterials.TagGlass));
        Assert.Equal(MaterialKind.Tread, UnitMaterials.KindOf(32, 33, 36, UnitMaterials.TagTread));
    }

    [Fact]
    public void StyleFollowsFactionOrCybranShape()
    {
        Assert.Equal(MaterialStyle.Cybran, UnitMaterials.StyleOf("cybran", "tank"));
        Assert.Equal(MaterialStyle.Cybran, UnitMaterials.StyleOf("", "cy_gunship"));
        Assert.Equal(MaterialStyle.Uef, UnitMaterials.StyleOf("uef", "tank"));
    }

    [Fact]
    public void BigPanelsScaleWithTheModelFineDetailDoesNot()
    {
        var tank = UnitMaterials.For(MaterialStyle.Uef, MaterialKind.Metal, Facing.Side, 0.5f, 1.4f);
        var factory = UnitMaterials.For(MaterialStyle.Uef, MaterialKind.Metal, Facing.Side, 10f, 6f);
        Assert.Equal("heavy_plates", tank.Layer);
        Assert.True(factory.Tile > tank.Tile * 2f);
        var small = UnitMaterials.For(MaterialStyle.Uef, MaterialKind.Metal, Facing.Side, 0.01f, 1.4f);
        Assert.Equal("panels_fine", small.Layer);
        Assert.True(small.Tile < tank.Tile);
        Assert.Equal(UnitMaterials.For(MaterialStyle.Uef, MaterialKind.Metal, Facing.Bottom, 1f, 1.4f).Tile,
                     UnitMaterials.For(MaterialStyle.Uef, MaterialKind.Metal, Facing.Bottom, 40f, 6f).Tile);
        Assert.Equal(Facing.Top, UnitMaterials.FacingOf(Vector3.UnitY));
        Assert.Equal(Facing.Side, UnitMaterials.FacingOf(Vector3.UnitX));
    }

    [Fact]
    public void SurfaceClassesAreInRangeAndCybranIsBareMetal()
    {
        for (int c = 0; c < UnitMaterials.ClassCount; c++)
        {
            var (r, m) = UnitMaterials.Surface(c);
            Assert.InRange(r, 0.05f, 1f);
            Assert.InRange(m, 0f, 1f);
        }
        int uefMetal = (int)MaterialStyle.Uef * UnitMaterials.ClassesPerStyle + (int)MaterialKind.Metal;
        int cyMetal = (int)MaterialStyle.Cybran * UnitMaterials.ClassesPerStyle + (int)MaterialKind.Metal;
        Assert.True(UnitMaterials.Surface(cyMetal).Metal > UnitMaterials.Surface(uefMetal).Metal);
        Assert.Equal(cyMetal, UnitMaterials.For(MaterialStyle.Cybran, MaterialKind.Metal, Facing.Side, 1f, 2f).Class);
        Assert.Equal("", UnitMaterials.For(MaterialStyle.Uef, MaterialKind.Glass, Facing.Side, 1f, 2f).Layer);
        Assert.Equal("circuit", UnitMaterials.For(MaterialStyle.Cybran, MaterialKind.Glow, Facing.Side, 1f, 2f).Layer);
    }

    /// <summary>(V13) The faction palette rule: UEF hull grey turns navy-grey (blue above red), its light tone a near
    /// white panel; Cybran metal is gunmetal (no violet cast); Cybran glows join the red family at their own
    /// brightness; team faces, UEF glows, glass and treads and every material tag are kept.</summary>
    [Fact]
    public void FactionPaletteRuleIsGenericPerKind()
    {
        var hull = UnitMaterials.Tone(MaterialStyle.Uef, 116, 122, 131, 255);
        Assert.True(hull.B > hull.R + 20 && hull.B < 160, $"navy-grey hull {hull}");
        var panel = UnitMaterials.Tone(MaterialStyle.Uef, 146, 152, 160, 255);
        Assert.True(panel.R > 180 && panel.G > 185 && panel.B > 190, $"white panel {panel}");
        var cy = UnitMaterials.Tone(MaterialStyle.Cybran, 76, 72, 82, 255);
        Assert.True(cy.B >= cy.R && cy.G >= cy.R - 1 && cy.R < 90, $"gunmetal {cy}");
        var green = UnitMaterials.Tone(MaterialStyle.Cybran, 120, 255, 110, 128);
        Assert.True(green.R > 200 && green.G < 100, $"red emissive {green}");
        Assert.Equal(((byte)215, (byte)215, (byte)215), UnitMaterials.Tone(MaterialStyle.Uef, 215, 215, 215, 0));
        Assert.Equal(((byte)205, (byte)205, (byte)205), UnitMaterials.Tone(MaterialStyle.Cybran, 205, 205, 205, 0));
        Assert.Equal(((byte)120, (byte)220, (byte)255), UnitMaterials.Tone(MaterialStyle.Uef, 120, 220, 255, 128));
        Assert.Equal(((byte)40, (byte)62, (byte)84), UnitMaterials.Tone(MaterialStyle.Uef, 40, 62, 84, UnitMaterials.TagGlass));
        Assert.Equal(((byte)32, (byte)33, (byte)36), UnitMaterials.Tone(MaterialStyle.Uef, 32, 33, 36, UnitMaterials.TagTread));
    }
}
