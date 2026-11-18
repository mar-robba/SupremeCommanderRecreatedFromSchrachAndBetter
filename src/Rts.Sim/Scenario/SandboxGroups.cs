using System.Text.Json;
using Rts.Sim.Data;

namespace Rts.Sim.Scenario;

/// <summary>One line of a sandbox group: a faction role (resolved per faction, skipped when the faction has none) or
/// an exact blueprint id, how many, and the formation row (0 = front).</summary>
public sealed class SandboxGroupEntry
{
    public string? Role { get; set; }
    public string? Unit { get; set; }
    public int Count { get; set; } = 1;
    public int Row { get; set; }
}

/// <summary>A ready-made set of units of the sandbox Groups tab (data/sandbox/groups.json).</summary>
public sealed class SandboxGroup
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Section { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Non-null: the group is offered for this faction only.</summary>
    public string? Faction { get; set; }
    /// <summary>Structures touch each other (no lane), so adjacency bonuses apply (economy blocks).</summary>
    public bool Packed { get; set; }
    public List<SandboxGroupEntry> Entries { get; set; } = [];

    public bool OfferedFor(string faction) => Faction == null || string.Equals(Faction, faction, StringComparison.OrdinalIgnoreCase);

    /// <summary>The entries resolved for a faction: (blueprint index, count, row); roles the faction lacks and unknown
    /// ids are skipped.</summary>
    public List<(int Blueprint, int Count, int Row)> Resolve(BlueprintDb db, string faction)
    {
        var res = new List<(int, int, int)>();
        foreach (var e in Entries)
        {
            int bp = e.Role != null ? db.Factions.RoleBlueprint(faction, e.Role) : e.Unit != null ? db.IndexOf(e.Unit) : -1;
            if (bp >= 0 && e.Count > 0) res.Add((bp, e.Count, Math.Max(0, e.Row)));
        }
        return res;
    }

    public int UnitCount(BlueprintDb db, string faction) => Resolve(db, faction).Sum(e => e.Count);

    public float MassCost(BlueprintDb db, string faction) => Resolve(db, faction).Sum(e => db[e.Blueprint].Economy.BuildCostMass * e.Count);
}

/// <summary>The groups file: <c>data/sandbox/groups.json</c> (comments and trailing commas allowed). Sections are shown
/// in the order they first appear.</summary>
public sealed class SandboxGroupFile
{
    public int Version { get; set; } = 1;
    public List<SandboxGroup> Groups { get; set; } = [];

    [Rts.Sim.Persistence.NoSave] // reader settings, never game state
    private static readonly JsonSerializerOptions Options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    public static string DefaultPath => Path.Combine(DataPaths.FindDataRoot(), "sandbox", "groups.json");

    public static SandboxGroupFile Parse(string json) => JsonSerializer.Deserialize<SandboxGroupFile>(json, Options) ?? new();

    /// <summary>Loads the file; a missing or broken file gives no groups and an error text (the sandbox still works).</summary>
    public static SandboxGroupFile Load(string path, out string? error)
    {
        error = null;
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            error = $"sandbox groups: {e.Message}";
            return new SandboxGroupFile();
        }
    }

    public List<string> Sections()
    {
        var res = new List<string>();
        foreach (var g in Groups)
            if (!res.Contains(g.Section)) res.Add(g.Section);
        return res;
    }

    public SandboxGroup? Find(string id)
    {
        foreach (var g in Groups)
            if (string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase)) return g;
        return null;
    }
}
