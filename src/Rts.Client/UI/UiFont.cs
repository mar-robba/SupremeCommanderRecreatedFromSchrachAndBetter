namespace Rts.Client.UI;

/// <summary>
/// (I5) Pure rules of the interface font (no raylib, unit-tested): which file is loaded (the DejaVu Sans shipped in
/// <c>data/fonts/</c> first, system TrueType fonts only as a fallback), which text sizes use the SDF atlas, and the
/// marker size of the SDF atlas textures that the text shader recognises (<see cref="Rendering.Shaders.UiTextFs"/>).
/// </summary>
public static class UiFont
{
    public const string RegularFile = "DejaVuSans.ttf";
    public const string BoldFile = "DejaVuSans-Bold.ttf";

    /// <summary>Text this many real pixels high or more (titles, big menu entries, everything at large UI scales) is
    /// drawn from the SDF atlas; smaller text from a bitmap atlas rasterised at its exact size (sharper when small).</summary>
    public const int SdfMinPx = 20;

    /// <summary>Glyph size of the SDF atlas (one atlas per weight serves every size from <see cref="SdfMinPx"/> up).</summary>
    public const int SdfBaseSize = 40;

    /// <summary>Space between glyphs in the SDF atlas (bilinear sampling never reads a neighbour).</summary>
    public const int SdfAtlasPadding = 2;

    /// <summary>At most this many bitmap atlases (size × weight) are kept; beyond it the cache is rebuilt.</summary>
    public const int MaxBitmapFonts = 48;

    public static bool UsesSdf(int px) => px >= SdfMinPx;

    /// <summary>The canvas both SDF atlases (regular, bold) are padded to: the larger width and height, the height made
    /// odd. The text shader treats a texture of exactly this size as a distance field; raylib atlases, render targets
    /// and the game's own textures are power-of-two or even sized, so no other texture matches.</summary>
    public static (int W, int H) SdfCanvas(int w0, int h0, int w1, int h1)
    {
        int w = Math.Max(1, Math.Max(w0, w1)), h = Math.Max(1, Math.Max(h0, h1));
        return (w, h | 1);
    }

    /// <summary>Font files to try in order: the shipped one under <paramref name="dataRoot"/>/fonts, then system fonts.</summary>
    public static IEnumerable<string> Candidates(string? dataRoot, bool bold)
    {
        if (dataRoot != null) yield return Path.Combine(dataRoot, "fonts", bold ? BoldFile : RegularFile);
        foreach (var p in bold ? SystemBold : SystemRegular) yield return p;
    }

    private static readonly string[] SystemRegular =
    [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/TTF/DejaVuSans.ttf",
        "/usr/share/fonts/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/dejavu-sans-fonts/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
        @"C:\Windows\Fonts\segoeui.ttf",
        @"C:\Windows\Fonts\arial.ttf",
        "/System/Library/Fonts/Supplemental/Arial.ttf",
    ];

    private static readonly string[] SystemBold =
    [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/TTF/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/dejavu-sans-fonts/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
        "/usr/share/fonts/truetype/noto/NotoSans-Bold.ttf",
        @"C:\Windows\Fonts\segoeuib.ttf",
        @"C:\Windows\Fonts\arialbd.ttf",
        "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
    ];

    /// <summary>ASCII + Latin-1 + the typographic symbols the HUD uses (… — – ≈ → •).</summary>
    public static readonly int[] Codepoints = Enumerable.Range(32, 95).Concat(Enumerable.Range(160, 96))
        .Concat([0x2026, 0x2014, 0x2013, 0x2248, 0x2192, 0x2022]).ToArray();
}
