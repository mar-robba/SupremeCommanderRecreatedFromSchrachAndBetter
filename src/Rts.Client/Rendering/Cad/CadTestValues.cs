using System.Numerics;
using System.Text.Json;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, G1b) The test values of a CAD model: what a unit made from it can do in a simulation (sandbox only). The
/// optional file <c>test.json</c> beside the glb, every field optional. A file of its own, not a part of
/// <c>model.json</c>: that one says what the model IS and goes with it into the game, this one only what a trial of it
/// should be like, and most models have no <c>model.json</c>. A field that is not given comes from <see cref="Default"/>.
/// </summary>
public sealed record CadTestValues
{
    public const string FileName = "test.json";

    public float Health;
    /// <summary>Per shot of one weapon.</summary>
    public float Damage;
    /// <summary>World units.</summary>
    public float Range;
    /// <summary>Seconds between two shots of a weapon.</summary>
    public float Reload;
    /// <summary>World units a second.</summary>
    public float Speed;
    /// <summary>Degrees a second.</summary>
    public float TurnRate;
    public int Weapons = 1;

    /// <summary>
    /// The one rule of the defaults, the same for every model, from its box as drawn (world units): L = the longest side,
    /// V = the volume. Health 600 · V^(2/3) (a bigger model has more skin to break), a reload of 0.5 + L / 4 s, the damage
    /// that kills its equal in 20 s of fire from all its weapons, range 12 + 2 L, speed 4 / (1 + L / 10), turn 90 / (1 + L / 6).
    /// So in size health, damage, range and reload grow, speed and turn fall. Not balance: numbers that make a fight readable.
    /// </summary>
    public static CadTestValues Default(Vector3 box, int weapons)
    {
        float l = MathF.Max(box.X, MathF.Max(box.Y, box.Z)), v = MathF.Max(0.01f, box.X * box.Y * box.Z);
        float health = 600 * MathF.Pow(v, 2f / 3), reload = 0.5f + l / 4;
        return new CadTestValues
        {
            Health = health, Reload = reload, Damage = health / 20 * reload / Math.Max(1, weapons), Range = 12 + 2 * l,
            Speed = 4 / (1 + l / 10), TurnRate = 90 / (1 + l / 6), Weapons = weapons,
        };
    }

    /// <summary>The values of the folder <paramref name="dir"/>: its <c>test.json</c> over the defaults.</summary>
    public static CadTestValues Load(string dir, Vector3 box, int weapons)
    {
        string path = System.IO.Path.Combine(dir, FileName);
        return File.Exists(path) ? Parse(File.ReadAllText(path), path, box, weapons) : Default(box, weapons);
    }

    /// <summary>Refuses, naming file and key, an unknown or repeated key and a value that is not a finite number in its range.</summary>
    public static CadTestValues Parse(string json, string file, Vector3 box, int weapons)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }); }
        catch (JsonException e) { throw new CadFormatException(file, "JSON", e.Message); }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new CadFormatException(file, "JSON", "an object { ... } expected");
            var given = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Name is not ("health" or "damage" or "range" or "reload" or "speed" or "turnRate" or "weapons"))
                    throw new CadFormatException(file, p.Name, "unknown key (health, damage, range, reload, speed, turnRate, weapons)");
                if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetSingle(out float v) || !float.IsFinite(v))
                    throw new CadFormatException(file, p.Name, $"'{p.Value.GetRawText()}' is not a finite number");
                if (v < 0) throw new CadFormatException(file, p.Name, $"{p.Value.GetRawText()} is negative");
                if (v == 0 && p.Name is ("health" or "range" or "reload")) throw new CadFormatException(file, p.Name, "must be more than 0");
                if (p.Name == "weapons" && (v != MathF.Floor(v) || v > Rts.Sim.World.UnitStore.MaxWeapons))
                    throw new CadFormatException(file, p.Name, $"a whole number from 0 to {Rts.Sim.World.UnitStore.MaxWeapons} expected");
                if (!given.TryAdd(p.Name, v)) throw new CadFormatException(file, p.Name, "given twice");
            }
            var d = Default(box, given.TryGetValue("weapons", out float w) ? (int)w : weapons);
            float Of(string key, float dflt) => given.TryGetValue(key, out float v) ? v : dflt;
            return d with
            {
                Health = Of("health", d.Health), Damage = Of("damage", d.Damage), Range = Of("range", d.Range),
                Reload = Of("reload", d.Reload), Speed = Of("speed", d.Speed), TurnRate = Of("turnRate", d.TurnRate),
            };
        }
    }
}
