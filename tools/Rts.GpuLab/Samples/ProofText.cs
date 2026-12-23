using System.Numerics;
using System.Runtime.InteropServices;

namespace Rts.GpuLab.Samples;

/// <summary>A letter of a line as proof-text.vert reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct GlyphRow(Vector4 Place, Vector4 InAtlas);

/// <summary>The letters of the proof scene, by hand: five by seven points. The game's own fonts are VK4's.</summary>
static class ProofText
{
    const int CellWidth = 6;
    public const int CellHeight = 8;

    static readonly (char Letter, string Points)[] Letters =
    [
        ('A', "01110 10001 10001 11111 10001 10001 10001"), ('F', "11111 10000 10000 11110 10000 10000 10000"), ('K', "10001 10010 10100 11000 10100 10010 10001"),
        ('L', "10000 10000 10000 10000 10000 10000 11111"), ('N', "10001 11001 10101 10101 10011 10001 10001"), ('O', "01110 10001 10001 10001 10001 10001 01110"),
        ('P', "11110 10001 10001 11110 10000 10000 10000"), ('R', "11110 10001 10001 11110 10100 10010 10001"), ('U', "10001 10001 10001 10001 10001 10001 01110"),
        ('V', "10001 10001 10001 10001 10001 01010 00100"),
    ];

    /// <summary>The atlas (white where a letter is, else black) and a row for each letter of the line.</summary>
    public static (byte[] Pixels, int Width, GlyphRow[] Rows) Line(string text)
    {
        int width = Letters.Length * CellWidth;
        var pixels = new byte[width * CellHeight * 4];
        for (int letter = 0; letter < Letters.Length; letter++)
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 5; x++)
                    if (Letters[letter].Points[y * 6 + x] == '1') pixels.AsSpan((y * width + letter * CellWidth + x) * 4, 4).Fill(255);
        var rows = new List<GlyphRow>();
        for (int i = 0; i < text.Length; i++)
            if (Array.FindIndex(Letters, l => l.Letter == text[i]) is var letter and >= 0)
                rows.Add(new GlyphRow(new Vector4(4 + i * CellWidth, 4, CellWidth, CellHeight), new Vector4(letter / (float)Letters.Length, 0, 1f / Letters.Length, 1)));
        return (pixels, width, [.. rows]);
    }
}
