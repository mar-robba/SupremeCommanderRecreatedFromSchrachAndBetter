using System.Text.Json;

namespace Rts.Sim.Data;

/// <summary>
/// (U1) Damage type × armour class → damage multiplier (SupCom armour definitions), loaded from <c>data/armor.json</c>
/// by <see cref="BlueprintDb.LoadDirectory"/> (a db built in code gets <see cref="Default"/>, the same numbers).
/// Format: <c>{"Armor": ["Normal", ...], "DamageTypes": {"Normal": {}, "Overcharge": {"Structure": 0.5}}}</c>;
/// a missing cell = 1. Armour class index = position in "Armor"; damage type index = order in "DamageTypes"
/// ("Normal" must be first: index 0 is the default of every damage event). Immutable, read from any thread.
/// </summary>
public sealed class ArmorTable
{
    public const string NormalName = "Normal";
    public const string OverchargeName = "Overcharge";

    public readonly string[] Classes;
    public readonly string[] DamageTypes;
    private readonly float[] _mult; // [type * Classes.Length + class]
    private readonly bool[] _identity; // per damage type: every multiplier is 1

    /// <summary>Index of the "Overcharge" damage type (ACU Overcharge shots, Combat/OverchargeSystem).</summary>
    public readonly byte OverchargeType;

    public ArmorTable(string[] classes, IReadOnlyList<(string Type, Dictionary<string, float> Mult)> types)
    {
        if (classes.Length == 0 || classes[0] != NormalName) throw new InvalidDataException("armor: \"Armor\" must start with \"Normal\"");
        if (types.Count == 0 || types[0].Type != NormalName) throw new InvalidDataException("armor: \"DamageTypes\" must start with \"Normal\"");
        if (types.Count > 255) throw new InvalidDataException("armor: at most 255 damage types");
        Classes = classes;
        DamageTypes = types.Select(t => t.Type).ToArray();
        _mult = new float[types.Count * classes.Length];
        _identity = new bool[types.Count];
        for (int t = 0; t < types.Count; t++)
        {
            bool id = true;
            for (int c = 0; c < classes.Length; c++)
            {
                float m = types[t].Mult.TryGetValue(classes[c], out var v) ? v : 1f;
                _mult[t * classes.Length + c] = m;
                if (m != 1f) id = false;
            }
            foreach (var k in types[t].Mult.Keys)
                if (Array.IndexOf(classes, k) < 0) throw new InvalidDataException($"armor: damage type '{types[t].Type}' names unknown armour '{k}'");
            _identity[t] = id;
        }
        int oc = Array.IndexOf(DamageTypes, OverchargeName);
        OverchargeType = (byte)Math.Max(0, oc);
    }

    /// <summary>The built-in table (equal to data/armor.json): Overcharge deals half damage to structures.</summary>
    public static ArmorTable Default { get; } = new(["Normal", "Commander", "Experimental", "Structure"],
        [(NormalName, new()), (OverchargeName, new() { ["Structure"] = 0.5f })]);

    public float Mult(byte damageType, byte armor) => _identity[damageType] ? 1f : _mult[damageType * Classes.Length + armor];

    public bool IsIdentity(byte damageType) => _identity[damageType];

    public float Mult(string damageType, string armor) =>
        Mult((byte)Array.IndexOf(DamageTypes, damageType), (byte)Array.IndexOf(Classes, armor));

    public int ClassIndex(string name) => Array.IndexOf(Classes, name);
    public int TypeIndex(string name) => Array.IndexOf(DamageTypes, name);

    public static ArmorTable Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var classes = root.GetProperty("Armor").EnumerateArray().Select(e => e.GetString() ?? "").ToArray();
        var types = new List<(string, Dictionary<string, float>)>();
        foreach (var p in root.GetProperty("DamageTypes").EnumerateObject())
        {
            var m = new Dictionary<string, float>();
            foreach (var c in p.Value.EnumerateObject()) m[c.Name] = c.Value.GetSingle();
            types.Add((p.Name, m));
        }
        return new ArmorTable(classes, types);
    }

    /// <summary>data/armor.json next to data/blueprints (missing file = <see cref="Default"/>).</summary>
    public static ArmorTable LoadFor(string unitBlueprintDir)
    {
        var path = Path.GetFullPath(Path.Combine(unitBlueprintDir, "..", "..", "armor.json"));
        if (!File.Exists(path)) return Default;
        try { return Parse(File.ReadAllText(path)); }
        catch (Exception e) when (e is not InvalidDataException) { throw new InvalidDataException($"Error loading '{path}': {e.Message}", e); }
    }

    /// <summary>Armour class a blueprint gets when its ArmorType is "": Structure / Commander / Experimental by
    /// category, else Normal.</summary>
    public static string DerivedClass(UnitBlueprint bp) =>
        bp.IsStructure ? "Structure" : bp.Has(UnitCategory.Commander) ? "Commander" : bp.Has(UnitCategory.Experimental) ? "Experimental" : NormalName;
}
