using Rts.Sim.Data;

namespace Rts.Sim.Combat;

/// <summary>
/// (M4) FA <c>TargetPriorities</c> (<see cref="WeaponBlueprint.TargetPriorities"/>) compiled once per weapon into
/// category masks (<see cref="CombatCatalog"/>, <see cref="WeaponInfo.PrioRequire"/> / <see cref="WeaponInfo.PrioExclude"/>):
/// entry k = the categories a target must all have and the ones it must not have. The rank of a target is the first entry
/// it matches (0 = most wanted), a target that matches none ranks after every entry. TargetingSystem orders candidates by
/// rank first, then by its own tier rule, then by distance (FA: the first priority with a valid target wins, the nearest
/// in it is taken). No list = rank 0 for every target = the tier rule alone.
/// </summary>
public static class TargetPriorities
{
    /// <summary>Candidates are ordered by <c>rank × TierSpan + tier</c> (tiers are 0..5).</summary>
    public const int TierSpan = 8;

    /// <summary>Parses the entries ("Tech3 Bomber", "Air -Transport", "All"); null for an empty list. Throws on an
    /// unknown category name.</summary>
    public static (ulong[] Require, ulong[] Exclude)? Compile(string bpId, string[] entries)
    {
        if (entries == null || entries.Length == 0) return null;
        var req = new ulong[entries.Length];
        var exc = new ulong[entries.Length];
        for (int k = 0; k < entries.Length; k++)
        {
            foreach (var raw in entries[k].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                bool not = raw[0] == '-';
                var name = not ? raw[1..] : raw;
                if (name.Equals("All", StringComparison.OrdinalIgnoreCase) || name.Equals("AllUnits", StringComparison.OrdinalIgnoreCase)) continue;
                if (!Enum.TryParse<UnitCategory>(name, true, out var c) || c == UnitCategory.None)
                    throw new InvalidDataException($"Blueprint '{bpId}': unknown category '{name}' in TargetPriorities entry '{entries[k]}'");
                if (not) exc[k] |= (ulong)c;
                else req[k] |= (ulong)c;
            }
        }
        return (req, exc);
    }

    /// <summary>Rank of a target with categories <paramref name="cats"/>: the first entry it matches, else the entry count.</summary>
    public static int Rank(ulong[] require, ulong[] exclude, ulong cats)
    {
        for (int k = 0; k < require.Length; k++)
            if ((cats & require[k]) == require[k] && (cats & exclude[k]) == 0) return k;
        return require.Length;
    }
}
