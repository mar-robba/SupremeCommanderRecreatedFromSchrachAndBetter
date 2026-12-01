using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Rules;

/// <summary>
/// (M8) Lobby unit restrictions (SupCom / FAF "Unit Restrictions"): each flag bans a group of blueprints, mapped to
/// blueprint categories and faction roles (never unit ids, hard rule 10). Append-only.
/// </summary>
[Flags]
public enum UnitRestrictions : uint
{
    None = 0,
    /// <summary>Strategic missile launchers (silos of kind Strategic: nuke launchers and nuke subs).</summary>
    NoNukes = 1 << 0,
    /// <summary>Tactical missile launchers (silos of kind Tactical).</summary>
    NoTacticalMissiles = 1 << 1,
    /// <summary>Everything in category Air (aircraft, air factories, air staging).</summary>
    NoAir = 1 << 2,
    /// <summary>Everything in category Naval (ships, subs, naval factories).</summary>
    NoNaval = 1 << 3,
    /// <summary>Tech 3 (and so experimentals' builders: T3 engineers, T3 factories).</summary>
    NoT3 = 1 << 4,
    /// <summary>Category Experimental.</summary>
    NoExperimentals = 1 << 5,
    /// <summary>Category Artillery (mobile artillery, artillery installations).</summary>
    NoArtillery = 1 << 6,
    /// <summary>Category Shield (shield generators, mobile shields).</summary>
    NoShields = 1 << 7,
    /// <summary>Support commanders (faction role Scu); the quantum gateway goes with them (it builds nothing else).</summary>
    NoSupportCommanders = 1 << 8,
    /// <summary>Category Transport (air transports).</summary>
    NoTransports = 1 << 9,
}

/// <summary>
/// (M8) Which blueprints a game's <see cref="GameOptions.Restrictions"/> ban. Every build path asks
/// <see cref="Allowed"/>: engineer / factory build orders (<c>CommandSystem</c>), factory queues and starts
/// (<c>FactorySystem</c>), structure upgrades (<c>UpgradeSystem</c>), the AI rosters (a banned role reads -1) and the
/// sandbox / debug spawns. No restriction = one compare, nothing else (the reference values do not change).
/// A factory whose mobile build list is all banned (e.g. the quantum gateway without SCUs) is banned too.
/// </summary>
public static class Restrictions
{
    /// <summary>The spec / UI names of the flags in order (lowercase in specs).</summary>
    public static readonly UnitRestrictions[] All =
    [
        UnitRestrictions.NoNukes, UnitRestrictions.NoTacticalMissiles, UnitRestrictions.NoAir, UnitRestrictions.NoNaval,
        UnitRestrictions.NoT3, UnitRestrictions.NoExperimentals, UnitRestrictions.NoArtillery, UnitRestrictions.NoShields,
        UnitRestrictions.NoSupportCommanders, UnitRestrictions.NoTransports,
    ];

    /// <summary>May blueprint <paramref name="bp"/> be built / spawned in this world?</summary>
    public static bool Allowed(SimWorld w, int bp) =>
        w.Options.Restrictions == UnitRestrictions.None || (uint)bp >= (uint)w.Blueprints.Count || !Mask(w.Blueprints, w.Options)[bp];

    /// <summary><see cref="Allowed"/> for the sim's build paths: a refusal counts as a coverage event.</summary>
    public static bool Check(SimWorld w, int bp)
    {
        if (Allowed(w, bp)) return true;
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.RestrictedBuildRefused);
        return false;
    }

    /// <summary>Banned flags per blueprint index (null when nothing is restricted). Cached on the options object.</summary>
    public static bool[]? MaskOrNull(BlueprintDb db, GameOptions o) =>
        o.Restrictions == UnitRestrictions.None ? null : Mask(db, o);

    private static bool[] Mask(BlueprintDb db, GameOptions o)
    {
        if (o.RestrictedCache is { } c && c.Length == db.Count) return c;
        return o.RestrictedCache = Build(db, o.Restrictions); // options are immutable in a game; a race builds the same array
    }

    /// <summary>Computes the banned blueprints of <paramref name="r"/> (pure: tests and the client use it too).</summary>
    public static bool[] Build(BlueprintDb db, UnitRestrictions r)
    {
        var m = new bool[db.Count];
        if (r == UnitRestrictions.None) return m;
        var scu = new bool[db.Count];
        foreach (var f in db.Factions.All)
        {
            int s = f.Role(FactionRoles.Scu);
            if ((uint)s < (uint)db.Count) scu[s] = true;
        }
        for (int i = 0; i < db.Count; i++) m[i] = Banned(db[i], r, scu[i]);
        // Factories whose mobile build list is entirely banned go too (fixpoint: a few passes at most).
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < db.Count; i++)
            {
                var bp = db[i];
                if (m[i] || !bp.IsStructure || !bp.Has(UnitCategory.Factory)) continue;
                int mobile = 0, banned = 0;
                foreach (int b in bp.BuildIndices)
                {
                    if ((uint)b >= (uint)db.Count || db[b].IsStructure) continue;
                    mobile++;
                    if (m[b]) banned++;
                }
                if (mobile > 0 && banned == mobile) { m[i] = true; changed = true; }
            }
        }
        return m;
    }

    private static bool Banned(UnitBlueprint bp, UnitRestrictions r, bool isScu)
    {
        if (bp.Has(UnitCategory.Commander)) return false; // armies always keep their commander
        if ((r & UnitRestrictions.NoNukes) != 0 && bp.Silo is { Kind: SiloKind.Strategic }) return true;
        if ((r & UnitRestrictions.NoTacticalMissiles) != 0 && bp.Silo is { Kind: SiloKind.Tactical }) return true;
        if ((r & UnitRestrictions.NoAir) != 0 && bp.Has(UnitCategory.Air)) return true;
        if ((r & UnitRestrictions.NoNaval) != 0 && bp.Has(UnitCategory.Naval)) return true;
        if ((r & UnitRestrictions.NoT3) != 0 && bp.Has(UnitCategory.Tech3)) return true;
        if ((r & UnitRestrictions.NoExperimentals) != 0 && bp.Has(UnitCategory.Experimental)) return true;
        if ((r & UnitRestrictions.NoArtillery) != 0 && bp.Has(UnitCategory.Artillery)) return true;
        if ((r & UnitRestrictions.NoShields) != 0 && bp.Has(UnitCategory.Shield)) return true;
        if ((r & UnitRestrictions.NoSupportCommanders) != 0 && isScu) return true;
        if ((r & UnitRestrictions.NoTransports) != 0 && bp.Has(UnitCategory.Transport)) return true;
        return false;
    }

    /// <summary>Spec form: "nonukes+noair" ("none" = no restriction).</summary>
    public static string ToSpec(UnitRestrictions r)
    {
        if (r == UnitRestrictions.None) return "none";
        var parts = new List<string>();
        foreach (var f in All) if ((r & f) != 0) parts.Add(f.ToString().ToLowerInvariant());
        return string.Join("+", parts);
    }

    /// <summary>Parses <see cref="ToSpec"/> ("+" separated flag names, case-insensitive, "none").</summary>
    public static UnitRestrictions Parse(string val)
    {
        var r = UnitRestrictions.None;
        foreach (var raw in val.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
            bool ok = false;
            foreach (var f in All)
                if (string.Equals(f.ToString(), raw, StringComparison.OrdinalIgnoreCase)) { r |= f; ok = true; break; }
            if (!ok) throw new FormatException($"Bad restriction '{raw}' (choices: none, {string.Join(", ", All.Select(f => f.ToString().ToLowerInvariant()))}; join with +)");
        }
        return r;
    }

    /// <summary>Short label for menus, e.g. "No nukes".</summary>
    public static string Label(UnitRestrictions f) => f switch
    {
        UnitRestrictions.NoNukes => "No nukes",
        UnitRestrictions.NoTacticalMissiles => "No tactical missiles",
        UnitRestrictions.NoAir => "No air",
        UnitRestrictions.NoNaval => "No naval",
        UnitRestrictions.NoT3 => "No T3",
        UnitRestrictions.NoExperimentals => "No experimentals",
        UnitRestrictions.NoArtillery => "No artillery",
        UnitRestrictions.NoShields => "No shields",
        UnitRestrictions.NoSupportCommanders => "No support commanders",
        UnitRestrictions.NoTransports => "No transports",
        _ => f.ToString(),
    };
}
