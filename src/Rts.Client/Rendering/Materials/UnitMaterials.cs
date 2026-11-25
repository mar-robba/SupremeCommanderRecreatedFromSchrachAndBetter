using System.Numerics;

namespace Rts.Client.Rendering.Materials;

/// <summary>(V3) Look family of a unit model: picks the detail layers of its automatic skin.</summary>
public enum MaterialStyle : byte { Uef, Cybran }

/// <summary>(V3) What a face is made of, from its vertex colour (material tag in alpha, then the colour value).</summary>
public enum MaterialKind : byte { Metal, DarkMetal, Team, Glow, Glass, Tread }

/// <summary>(V3) Orientation class of a face in model space.</summary>
public enum Facing : byte { Top, Side, Bottom }

/// <summary>(V3) The automatic skin of a face: detail layer name ("" = none), its fallback when the atlas lacks it,
/// the triplanar tile (world units per repeat) and the surface class (index into <see cref="UnitMaterials.Surface"/>).</summary>
public readonly record struct AutoSkin(string Layer, string Fallback, float Tile, int Class);

/// <summary>
/// (V3) Unit materials, pure (no GL): the table (style, kind, facing, face size) → automatic skin of every face without
/// a hand skin, the surface classes (roughness, metalness) of the PBR-lite lobe, and the appended material tags.
/// Tags in vertex alpha: 255 metal, 0 team, 128 glow (<see cref="Mat"/>); appended values are above 191, so every
/// older shader that bins alpha (team &lt; 0.25 &lt; glow &lt; 0.75 &lt; metal) still reads them as metal.
/// Big panels scale with the model (<see cref="PanelTile"/>: two to three plates along the longest side), fine
/// detail (grain, grime, rivets) keeps a fixed world density: detail at two scales.
/// </summary>
public static class UnitMaterials
{
    /// <summary>Appended tags (never re-assign the old values).</summary>
    public const byte TagDark = 200, TagGlass = 210, TagTread = 220;

    /// <summary>Surface classes per style (Class = style * ClassesPerStyle + kind).</summary>
    public const int ClassesPerStyle = 6;
    public const int ClassCount = 2 * ClassesPerStyle;

    public static MaterialStyle StyleOf(string faction, string shape) =>
        faction.Equals("cybran", StringComparison.OrdinalIgnoreCase) || shape.StartsWith("cy_", StringComparison.Ordinal)
            ? MaterialStyle.Cybran : MaterialStyle.Uef;

    /// <summary>Kind of a vertex colour: the tag, then (plain metal) its value: a dark metal tagged as metal stays
    /// dark metal, so models without the new tags still get their dark parts right.</summary>
    public static MaterialKind KindOf(byte r, byte g, byte b, byte a)
    {
        if (a < 64) return MaterialKind.Team;
        if (a < 192) return MaterialKind.Glow;
        if (a == TagDark) return MaterialKind.DarkMetal;
        if (a == TagGlass) return MaterialKind.Glass;
        if (a == TagTread) return MaterialKind.Tread;
        float lum = 0.3f * r + 0.59f * g + 0.11f * b;
        return lum < 62f ? MaterialKind.DarkMetal : MaterialKind.Metal;
    }

    public static Facing FacingOf(Vector3 n) => n.Y > 0.75f ? Facing.Top : n.Y < -0.75f ? Facing.Bottom : Facing.Side;

    /// <summary>Tile of the big panels for a model whose longest side is <paramref name="maxDim"/> world units.</summary>
    public static float PanelTile(float maxDim) => Math.Clamp(maxDim * 0.55f, 0.6f, 4.5f);

    /// <summary>The automatic skin of a face of <paramref name="area"/> (world units²) on a model of longest side
    /// <paramref name="maxDim"/>. A face is "large" from 4 % of maxDim².</summary>
    public static AutoSkin For(MaterialStyle s, MaterialKind k, Facing f, float area, float maxDim)
    {
        int cls = (int)s * ClassesPerStyle + (int)k;
        float pt = PanelTile(maxDim);
        bool large = area >= 0.04f * maxDim * maxDim;
        bool cy = s == MaterialStyle.Cybran;
        if (f == Facing.Bottom && k != MaterialKind.Glow) return new("metal_grain", "", 1.5f, cls);
        return k switch
        {
            MaterialKind.Team => large ? new(cy ? "angular_plates" : "panels_large", "panels_large", pt, cls)
                                       : new("paint_wear", "", 1.2f, cls),
            MaterialKind.Metal when cy => large ? new("angular_plates", "octa_panels", pt, cls)
                                                : new("octa_panels", "panels_fine", pt * 0.5f, cls),
            MaterialKind.Metal => f == Facing.Top && large ? new("plates_photo", "panels_large", pt * 1.2f, cls)
                                : large ? new("panels_large", "", pt, cls) : new("panels_fine", "", pt * 0.45f, cls),
            MaterialKind.DarkMetal => cy ? new("ribbed", "louvres", pt * 0.4f, cls)
                                    : large ? new("louvres", "", pt * 0.35f, cls) : new("metal_grain", "", 1.5f, cls),
            MaterialKind.Tread => new("track_links", "deck_tread", MathF.Max(0.3f, pt * 0.4f), cls),
            MaterialKind.Glow => cy ? new("circuit", "", 1.0f, cls) : new("", "", 1f, cls),
            _ => new("", "", 1f, cls), // glass: smooth, no layer
        };
    }

    /// <summary>Roughness and metalness of a surface class (the GGX lobe; bare steel where paint wears off is
    /// metal 1 in the shader). UEF hulls are painted (low metal), Cybran gunmetal is bare (high metal).</summary>
    public static (float Rough, float Metal) Surface(int cls)
    {
        var s = (MaterialStyle)(cls / ClassesPerStyle);
        var k = (MaterialKind)(cls % ClassesPerStyle);
        bool cy = s == MaterialStyle.Cybran;
        return k switch
        {
            MaterialKind.Metal => cy ? (0.38f, 0.75f) : (0.48f, 0.25f),
            MaterialKind.DarkMetal => cy ? (0.32f, 0.85f) : (0.42f, 0.7f),
            MaterialKind.Team => cy ? (0.40f, 0.15f) : (0.45f, 0.1f),
            MaterialKind.Glow => (0.6f, 0f),
            MaterialKind.Glass => (0.08f, 0f),
            _ => (0.75f, 0.6f), // tread
        };
    }
}
