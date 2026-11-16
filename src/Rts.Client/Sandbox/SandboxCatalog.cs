using Rts.Sim.Data;

namespace Rts.Client.Sandbox;

/// <summary>Kind of a unit in the sandbox catalog (Units tab). Every non-variant blueprint has exactly one.</summary>
public enum CatalogKind { Commanders, Land, Air, Naval, Economy, Factories, Defense, Strategic, Experimental }

/// <summary>
/// Pure catalog of the sandbox Units tab (no raylib): classifies every non-variant blueprint into one
/// <see cref="CatalogKind"/> and one tier (1-3, 4 = experimental) from its data alone (categories, shield / silo /
/// missile defense blocks), so blueprints added later fall into place, and answers filtered queries.
/// </summary>
public sealed class SandboxCatalog
{
    public static readonly CatalogKind[] Kinds = Enum.GetValues<CatalogKind>();

    /// <summary>Every non-variant blueprint, sorted by kind, tier, engineers first, name, id.</summary>
    public readonly IReadOnlyList<UnitBlueprint> All;

    public SandboxCatalog(BlueprintDb db)
    {
        All = db.All.Where(b => !b.IsVariant) // generated enhancement combinations: spawn them by exact id (console)
            .OrderBy(b => (int)KindOf(b)).ThenBy(TierOf)
            .ThenBy(b => b.Has(UnitCategory.Engineer) ? 0 : 1)
            .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ThenBy(b => b.Id, StringComparer.Ordinal)
            .ToList();
    }

    public static string KindLabel(CatalogKind k) => k switch
    {
        CatalogKind.Commanders => "Cmd/Eng",
        CatalogKind.Factories => "Factory",
        CatalogKind.Strategic => "Strat",
        CatalogKind.Experimental => "Exp",
        CatalogKind.Economy => "Eco",
        _ => k.ToString(),
    };

    public static string KindTip(CatalogKind k) => k switch
    {
        CatalogKind.Commanders => "Commanders, SCUs and engineers",
        CatalogKind.Land => "Land units",
        CatalogKind.Air => "Aircraft",
        CatalogKind.Naval => "Ships and submarines",
        CatalogKind.Economy => "Power, extractors, fabricators, storage",
        CatalogKind.Factories => "Factories and gateways",
        CatalogKind.Defense => "Point defense, anti-air, torpedo, walls, intel and other structures",
        CatalogKind.Strategic => "Shields, missile silos, missile defense, artillery installations",
        _ => "Experimentals",
    };

    /// <summary>1-3 = T1-T3, 4 = experimental.</summary>
    public static int TierOf(UnitBlueprint b) =>
        b.Tech >= 4 || b.Has(UnitCategory.Experimental) ? 4 : Math.Clamp(b.Tech, 1, 3);

    public static string TierLabel(int tier) => tier >= 4 ? "EXP" : $"T{tier}";

    /// <summary>Strategic structures: shields, silos (TML, nuke, anti-nuke), missile defense, artillery installations.</summary>
    public static bool IsStrategic(UnitBlueprint b) =>
        b.IsStructure && (b.Shield != null || b.Silo != null || b.MissileDefense != null || b.Has(UnitCategory.Artillery));

    private const UnitCategory EconomyCats = UnitCategory.Economy | UnitCategory.MassExtractor | UnitCategory.MassFabricator
        | UnitCategory.PowerGenerator | UnitCategory.MassStorage | UnitCategory.EnergyStorage | UnitCategory.HydroCarbon;

    public static CatalogKind KindOf(UnitBlueprint b)
    {
        if (b.Has(UnitCategory.Commander) || (!b.IsStructure && b.Has(UnitCategory.Engineer))) return CatalogKind.Commanders;
        if (TierOf(b) == 4) return CatalogKind.Experimental;
        if (b.IsStructure)
        {
            if (IsStrategic(b)) return CatalogKind.Strategic;
            if (b.Has(UnitCategory.Factory)) return CatalogKind.Factories;
            if ((b.CategoryFlags & EconomyCats) != 0) return CatalogKind.Economy;
            return CatalogKind.Defense;
        }
        if (b.Has(UnitCategory.Air)) return CatalogKind.Air;
        if (b.Has(UnitCategory.Naval) && !b.Has(UnitCategory.Land)) return CatalogKind.Naval;
        return CatalogKind.Land;
    }

    /// <summary>Every whitespace-separated word of the text must occur in the name or the id (case-insensitive).</summary>
    public static bool MatchesText(UnitBlueprint b, string text)
    {
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (!b.Name.Contains(word, StringComparison.OrdinalIgnoreCase) && !b.Id.Contains(word, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    /// <summary>The blueprints matching every filter given (null / 0 / empty = no filter), in catalog order.</summary>
    public List<UnitBlueprint> Query(string? faction, CatalogKind? kind, int tier, string? text)
    {
        var res = new List<UnitBlueprint>();
        foreach (var b in All)
        {
            if (faction != null && !string.Equals(b.Faction, faction, StringComparison.OrdinalIgnoreCase)) continue;
            if (kind != null && KindOf(b) != kind) continue;
            if (tier > 0 && TierOf(b) != tier) continue;
            if (!string.IsNullOrWhiteSpace(text) && !MatchesText(b, text)) continue;
            res.Add(b);
        }
        return res;
    }
}
