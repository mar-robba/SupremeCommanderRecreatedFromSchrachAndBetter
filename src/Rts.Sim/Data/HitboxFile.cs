using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Rts.Sim.Data;

/// <summary>
/// (owner session 2026-12-16) <c>data/hitboxes.json</c>: the collision boxes of every unit, generated from the drawn
/// 3D models (client <c>--export-hitboxes</c>, Rendering/HitboxFit; combat.md "Hitboxes"). Format:
/// <c>{"Version": 1, "Units": {"uef_t1_tank": [[sx, sy, sz, ox, oy, oz], ...], ...}}</c> = per blueprint id a list of
/// boxes, size then centre in model space. <see cref="BlueprintDb.LoadDirectory"/> applies it before FinalizeDb, so
/// enhancement variants (JSON copies) keep their base unit's boxes; a blueprint that lists its own
/// <c>Hitboxes</c> keeps them; ids the db does not have are ignored. Missing file = no boxes (Combat/Hitbox then
/// uses Visual.Size).
/// </summary>
public static class HitboxFile
{
    public const int Version = 1;
    public const string FileName = "hitboxes.json";

    /// <summary>data/hitboxes.json next to data/blueprints (as ArmorTable.LoadFor finds armor.json).</summary>
    public static string PathFor(string unitBlueprintDir) => Path.GetFullPath(Path.Combine(unitBlueprintDir, "..", "..", FileName));

    /// <summary>Reads the file (missing = empty). Throws InvalidDataException on a bad file.</summary>
    public static Dictionary<string, HitboxBlueprint[]> Load(string path)
    {
        if (!File.Exists(path)) return new(StringComparer.OrdinalIgnoreCase);
        try { return Parse(File.ReadAllText(path)); }
        catch (Exception e) when (e is not InvalidDataException) { throw new InvalidDataException($"Error loading '{path}': {e.Message}", e); }
    }

    public static Dictionary<string, HitboxBlueprint[]> Parse(string json)
    {
        var result = new Dictionary<string, HitboxBlueprint[]>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        if (root.TryGetProperty("Version", out var ver) && ver.GetInt32() > Version)
            throw new InvalidDataException($"hitboxes.json version {ver.GetInt32()} is newer than {Version}");
        if (!root.TryGetProperty("Units", out var units)) return result;
        Span<float> v = stackalloc float[6];
        foreach (var unit in units.EnumerateObject())
        {
            var boxes = new List<HitboxBlueprint>();
            foreach (var box in unit.Value.EnumerateArray())
            {
                if (box.GetArrayLength() != 6) throw new InvalidDataException($"hitboxes.json '{unit.Name}': a box is [sx, sy, sz, ox, oy, oz]");
                int k = 0;
                foreach (var n in box.EnumerateArray()) v[k++] = n.GetSingle();
                if (!(v[0] > 0 && v[1] > 0 && v[2] > 0)) throw new InvalidDataException($"hitboxes.json '{unit.Name}': box sizes must be > 0");
                boxes.Add(new HitboxBlueprint { Size = new Vector3(v[0], v[1], v[2]), Offset = new Vector3(v[3], v[4], v[5]) });
            }
            result[unit.Name] = [.. boxes];
        }
        return result;
    }

    /// <summary>Gives every blueprint without its own boxes the file's boxes for its id.</summary>
    public static void Apply(BlueprintDb db, IReadOnlyDictionary<string, HitboxBlueprint[]> boxes)
    {
        foreach (var bp in db.All)
            if (bp.Hitboxes.Length == 0 && boxes.TryGetValue(bp.Id, out var b))
                bp.Hitboxes = [.. b.Select(x => new HitboxBlueprint { Size = x.Size, Offset = x.Offset })];
    }

    /// <summary>The file text for <paramref name="boxes"/> (ids in ordinal order, numbers rounded to 0.01): what
    /// the client's <c>--export-hitboxes</c> writes and HitboxFitTests compares.</summary>
    public static string Write(IEnumerable<KeyValuePair<string, HitboxBlueprint[]>> boxes)
    {
        var sb = new StringBuilder();
        sb.Append("{\n  \"Version\": ").Append(Version).Append(",\n");
        sb.Append("  \"_comment\": \"Generated from the 3D models by: dotnet run --project src/Rts.Client -- --export-hitboxes. Per unit: boxes [sizeX, sizeY, sizeZ, centreX, centreY, centreZ] in model space (X right, Y up, Z forward). Do not edit by hand: set Hitboxes in a blueprint to override.\",\n");
        sb.Append("  \"Units\": {");
        bool first = true;
        foreach (var (id, list) in boxes.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            sb.Append(first ? "\n" : ",\n");
            first = false;
            sb.Append("    \"").Append(id).Append("\": [");
            for (int i = 0; i < list.Length; i++)
            {
                var b = list[i];
                if (i > 0) sb.Append(", ");
                sb.Append('[').Append(F(b.Size.X)).Append(", ").Append(F(b.Size.Y)).Append(", ").Append(F(b.Size.Z)).Append(", ")
                  .Append(F(b.Offset.X)).Append(", ").Append(F(b.Offset.Y)).Append(", ").Append(F(b.Offset.Z)).Append(']');
            }
            sb.Append(']');
        }
        sb.Append("\n  }\n}\n");
        return sb.ToString();
    }

    /// <summary>A number as the file stores it: rounded to 0.01, no trailing zeros, never "-0".</summary>
    public static string F(float v)
    {
        double r = Math.Round(v, 2, MidpointRounding.AwayFromZero);
        if (r == 0) r = 0;
        return r.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
