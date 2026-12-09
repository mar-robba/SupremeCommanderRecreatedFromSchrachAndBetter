using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Combat;

/// <summary>
/// (M5) Player target presets (<see cref="TargetPreset"/>, <see cref="SetTargetPresetCommand"/>, per unit
/// <see cref="UnitStore.TargetPresets"/>). TargetingSystem orders candidates by
/// <c>miss × PresetSpan + TargetPriorities rank × TierSpan + tier</c>, then distance, then index: a candidate of the
/// preset's class always ranks before one outside it (the player's choice comes first, as FAF's priority buttons replace
/// the weapon's list), inside each group the weapon's blueprint TargetPriorities (M4) and the tier rule decide as before.
/// Default = no term, today's order. The preset never widens what a weapon can hit (layers, range, intel, arcs).
/// </summary>
public static class TargetPresets
{
    /// <summary>Key offset of a candidate outside the preset (above every rank × TierSpan + tier).</summary>
    public const int PresetSpan = 1 << 16;

    /// <summary>True when a unit with categories <paramref name="cats"/> belongs to the preset's class (Default: all).</summary>
    public static bool Matches(TargetPreset p, ulong cats) => p switch
    {
        TargetPreset.Commander => (cats & (ulong)UnitCategory.Commander) != 0,
        TargetPreset.Engineers => (cats & (ulong)UnitCategory.Engineer) != 0 && (cats & (ulong)UnitCategory.Commander) == 0,
        TargetPreset.Structures => (cats & (ulong)UnitCategory.Structure) != 0,
        TargetPreset.Experimentals => (cats & (ulong)UnitCategory.Experimental) != 0,
        TargetPreset.AntiAir => (cats & (ulong)UnitCategory.AntiAir) != 0,
        _ => true,
    };

    /// <summary>Key term of a candidate: 0 inside the preset (or no preset), <see cref="PresetSpan"/> outside.</summary>
    public static int Term(TargetPreset p, ulong cats) => p == TargetPreset.Default || Matches(p, cats) ? 0 : PresetSpan;

    /// <summary>CommandSystem: sets the preset of the army's own units; their weapons re-scan at once.</summary>
    public static void Apply(SimWorld w, SetTargetPresetCommand c)
    {
        if (c.Units == null || (uint)c.Preset > (uint)TargetPreset.AntiAir) return;
        var u = w.Units;
        foreach (var h in c.Units)
        {
            if (!CommandSystem.Owns(w, c.Army, h)) continue;
            if (u.TargetPresets[h.Index] == c.Preset) continue;
            u.TargetPresets[h.Index] = c.Preset;
            var ws = u.WeaponsOf(h.Index);
            for (int k = 0; k < ws.Length; k++) ws[k].RetargetTimer = 0;
        }
    }
}
