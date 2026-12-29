using Rts.Sim.Data;

namespace Rts.Client.Input;

/// <summary>(I6a) The structure families of the Hotbuild scheme, one key each.</summary>
public enum BuildFamily : byte { Extractor, Power, Storage, Factory, Turret, AntiAir, Shield, Launcher, Intel, Wall, Experimental }

/// <summary>
/// (I6a) The Hotbuild scheme (FAF): one key per structure family; the same key again takes the next structure of the
/// family the selected builders can build (highest tier first). Families come from <see cref="UnitCategory"/> only, so
/// both factions and new units fall into them without a list. Pure: the build menu places what <see cref="Next"/> says.
/// </summary>
public static class Hotbuild
{
    /// <summary>The key of each family, in <see cref="BuildFamily"/> order.</summary>
    public static readonly Hotkey[] Keys =
    [
        Hotkeys.HotExtractor, Hotkeys.HotPower, Hotkeys.HotStorage, Hotkeys.HotFactory, Hotkeys.HotTurret,
        Hotkeys.HotAntiAir, Hotkeys.HotShield, Hotkeys.HotLauncher, Hotkeys.HotIntel, Hotkeys.HotWall, Hotkeys.HotExperimental,
    ];

    public static Hotkey KeyOf(BuildFamily f) => Keys[(int)f];

    /// <summary>The family of something a builder places, or null when no rule covers it.</summary>
    public static BuildFamily? FamilyOf(UnitBlueprint bp)
    {
        bool Is(UnitCategory c) => bp.HasAny(c);
        if (Is(UnitCategory.Experimental)) return BuildFamily.Experimental;
        if (Is(UnitCategory.Wall)) return BuildFamily.Wall;
        if (Is(UnitCategory.MassExtractor)) return BuildFamily.Extractor;
        if (Is(UnitCategory.PowerGenerator)) return BuildFamily.Power;
        if (Is(UnitCategory.Factory)) return BuildFamily.Factory;
        if (Is(UnitCategory.AntiAir)) return BuildFamily.AntiAir;
        if (Is(UnitCategory.Shield)) return BuildFamily.Shield;
        if (Is(UnitCategory.Strategic | UnitCategory.Artillery | UnitCategory.IndirectFire)) return BuildFamily.Launcher;
        if (Is(UnitCategory.Radar | UnitCategory.Sonar)) return BuildFamily.Intel;
        if (Is(UnitCategory.DirectFire | UnitCategory.AntiNaval)) return BuildFamily.Turret;
        if (Is(UnitCategory.Intel)) return BuildFamily.Shield; // intel without radar or sonar: the stealth field
        if (Is(UnitCategory.Defense)) return BuildFamily.Launcher; // defense without a gun or a shield: missile defense
        if (Is(UnitCategory.Economy | UnitCategory.Air)) return BuildFamily.Storage; // storage, fabricator, stations, air staging
        return null;
    }

    /// <summary>The family's structures among <paramref name="buildable"/> (blueprint indices in build-list order), in
    /// cycling order: tier high to low, experimentals last, then build-list order.</summary>
    public static List<int> Cycle(IReadOnlyList<int> buildable, BlueprintDb db, BuildFamily family) =>
        buildable.Where(b => FamilyOf(db[b]) == family).OrderBy(b => db[b].Tech >= 4 ? 0 : -db[b].Tech).ToList();

    /// <summary>What the family key places now (<paramref name="placing"/> = the blueprint being placed, -1 none):
    /// the one after it in the cycle, else the first; -1 when the cycle is empty.</summary>
    public static int Next(IReadOnlyList<int> cycle, int placing)
    {
        if (cycle.Count == 0) return -1;
        for (int i = 0; i < cycle.Count; i++)
            if (cycle[i] == placing) return cycle[(i + 1) % cycle.Count];
        return cycle[0];
    }
}
