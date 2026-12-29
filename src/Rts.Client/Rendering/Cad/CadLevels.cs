using System.Globalization;
using System.Text.Json;

namespace Rts.Client.Rendering.Cad;

/// <summary>One level of detail of a light model: a glb in the model's folder and how far it can be from the original.</summary>
/// <param name="Number">1 = the light model itself, then coarser.</param>
/// <param name="File">The glb's file name, no folder.</param>
/// <param name="ErrorMm">How far the level can be from the original in any pose, mm (measured on samples; the motion the level
/// no longer has is added up): what a level is chosen by (against the size of a pixel).</param>
/// <param name="OutlineMm">The largest distance between the silhouettes, mm.</param>
/// <param name="Frozen">The joints and belts whose motion the level no longer has: their pieces are part of the parent's, at rest.</param>
public sealed record CadLevel(int Number, string File, int Triangles, int Bones, float ErrorMm, float OutlineMm, string[] Frozen);

/// <summary>
/// (Track C, S3) The table of levels of detail that <c>tools/models/simplify_cad.py --levels</c> writes beside a light model
/// (<c>NAME.livelli.txt</c>; rendering.md "CAD models"): tab-separated lines, <c>#</c> comments, numbers with a decimal point,
/// <code>
/// livello  N  FILE  TRIANGLES  BONES  ERROR_MM  OUTLINE_MM
/// fermo    N  JOINT_OR_BELT
/// </code>
/// Levels are numbered from 1 in order, each with fewer triangles than the one before and no smaller errors; a <c>fermo</c>
/// comes after its level. <see cref="Drawable"/> reads them for drawing (<see cref="CadMesh"/>).
/// </summary>
public static class CadLevels
{
    public const string Suffix = ".livelli.txt";

    /// <summary>The levels of the model in <paramref name="folder"/>, level 1 first; empty when it has no table.</summary>
    public static CadLevel[] Load(string folder, string name)
    {
        string path = Path.Combine(folder, name + Suffix);
        if (!System.IO.File.Exists(path)) return [];
        var levels = Parse(System.IO.File.ReadAllText(path), path);
        foreach (var l in levels)
            if (!System.IO.File.Exists(Path.Combine(folder, l.File)))
                throw new CadFormatException(path, $"level {l.Number}", $"'{l.File}' is not in the model's folder");
        return levels;
    }

    /// <summary>The levels after the first as the game draws them: each a copy of <paramref name="a"/> with the level's pieces on the nodes of
    /// <paramref name="a"/> (same sheet, manifest and skeleton contract). Empty when the model has no table, and, with one warning, when the table
    /// is broken or is not this glb's: the model is then drawn as without levels.</summary>
    public static (CadLevel Level, CadAsset Asset)[] Drawable(CadAsset a)
    {
        try
        {
            CadLevel[] table = Load(a.Folder, a.Name);
            if (table.Length == 0) return [];
            if (table[0].Triangles != a.Glb.Triangles)
                throw new CadFormatException(Path.Combine(a.Folder, a.Name + Suffix), "level 1", $"{table[0].Triangles} triangles, the model has {a.Glb.Triangles}: made from another glb");
            return table.Skip(1).Select(l => (l, a.WithPieces(GlbReader.Read(Path.Combine(a.Folder, l.File))))).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"cad: WARNING the levels of detail of '{a.Name}' cannot be read ({e.Message}); the model is drawn without them");
            return [];
        }
    }

    public static CadLevel[] Parse(string text, string file)
    {
        var levels = new List<CadLevel>();
        var frozen = new List<List<string>>();
        var lines = text.Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            string line = lines[n].TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split('\t');
            string where = $"line {n + 1}";
            CadFormatException Bad(string message) => new(file, where, message);
            int Count(string s) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : throw Bad($"'{s}' is no count");
            float Millimetres(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) && v >= 0 ? v
                : throw Bad($"'{s}' is no distance");

            switch (f[0])
            {
                case "livello":
                    if (f.Length != 7) throw Bad("livello N FILE TRIANGLES BONES ERROR_MM OUTLINE_MM expected");
                    var l = new CadLevel(Count(f[1]), f[2], Count(f[3]), Count(f[4]), Millimetres(f[5]), Millimetres(f[6]), []);
                    if (l.Number != levels.Count + 1) throw Bad($"level {levels.Count + 1} expected, not {l.Number}");
                    if (l.File.Length == 0 || l.File != Path.GetFileName(l.File) || l.File.Contains('\\')) throw Bad($"'{l.File}' is no file name");
                    if (l.Triangles == 0) throw Bad("a level without triangles");
                    if (levels.Count > 0)
                    {
                        var before = levels[^1];
                        if (l.Triangles >= before.Triangles) throw Bad("no fewer triangles than the level before");
                        if (l.ErrorMm < before.ErrorMm || l.OutlineMm < before.OutlineMm) throw Bad("errors smaller than the level before");
                    }
                    levels.Add(l);
                    frozen.Add([]);
                    break;
                case "fermo":
                    if (f.Length != 3 || f[2].Length == 0) throw Bad("fermo N JOINT_OR_BELT expected");
                    int of = Count(f[1]);
                    if (of < 1 || of > levels.Count) throw Bad($"no level {of} before this line");
                    frozen[of - 1].Add(f[2]);
                    break;
                default:
                    throw Bad($"unknown record '{f[0]}'");
            }
        }
        if (levels.Count == 0) throw new CadFormatException(file, "end", "no level");
        return levels.Select((l, i) => l with { Frozen = frozen[i].ToArray() }).ToArray();
    }
}
