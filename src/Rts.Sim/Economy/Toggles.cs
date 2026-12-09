using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (M6) Separate toggles (SupCom / FAF <c>ToggleCaps</c>): <see cref="SetToggleCommand"/> switches one ability of a unit
/// (<see cref="ToggleKind"/>) that its blueprint declares (<see cref="UnitBlueprint.Toggles"/>); the state is
/// <see cref="UnitStore.ToggleOff"/> (a set bit = off, plain saved field, every toggle on for an old save). Pause
/// (<see cref="PauseSystem"/>) still switches everything off, as before. Readers: ShieldSystem (Shield: the shield is
/// down), IntelSystem (Intel: no radar / sonar / omni), JammerSystem (Jamming), StealthSystem (Stealth: radar / sonar
/// stealth and fields; Cloak), EconomySystem.IsActiveProducer (Production, or <see cref="ToggleMask.Dormant"/>: no
/// production, no upkeep), StationSystem (Production: the station stops). <see cref="ToggleMask.Dormant"/> is set when
/// every upkeep-using ability of the unit (<see cref="UnitBlueprint.ToggleAbilities"/>) is off: a blueprint has one
/// upkeep number, so a unit with one ability still on (the frigate's radar beside its jammer) pays all of it.
/// </summary>
public static class Toggles
{
    public static ToggleMask Bit(ToggleKind k) => (ToggleMask)(1 << (int)k);

    /// <summary>Is the toggle of <paramref name="kind"/> switched off on unit <paramref name="i"/>? (Pause not included.)</summary>
    public static bool IsOff(UnitStore u, int i, ToggleMask kind) => (u.ToggleOff[i] & kind) != 0;

    /// <summary>StealthSystem: the unit's stealth bits (<see cref="UnitStatus"/>) without the ones switched off.</summary>
    public static byte StealthBits(UnitStore u, int i, byte bits)
    {
        var off = u.ToggleOff[i];
        if (off == ToggleMask.None) return bits;
        if ((off & ToggleMask.Stealth) != 0) bits &= unchecked((byte)~(StealthSystem.RadarBit | StealthSystem.SonarBit | StealthSystem.FieldBit));
        if ((off & ToggleMask.Cloak) != 0) bits &= unchecked((byte)~StealthSystem.CloakBit);
        return bits;
    }

    /// <summary>CommandSystem: switches the toggle on the army's own units that have it.</summary>
    public static void Apply(SimWorld w, SetToggleCommand c)
    {
        if (c.Units == null || (uint)c.Kind > (uint)ToggleKind.Production) return;
        var u = w.Units;
        var bit = Bit(c.Kind);
        foreach (var h in c.Units)
        {
            if (!CommandSystem.Owns(w, c.Army, h)) continue;
            var bp = w.BpOf(h.Index);
            if ((bp.ToggleMask & bit) == 0) continue;
            var old = u.ToggleOff[h.Index];
            var off = c.On ? old & ~bit : old | bit;
            off &= ~ToggleMask.Dormant;
            var abilities = bp.ToggleAbilities;
            if (abilities != ToggleMask.None && (abilities & ~off) == ToggleMask.None) off |= ToggleMask.Dormant;
            if (off == old) continue;
            u.ToggleOff[h.Index] = off;
            Testing.SimCoverage.Hit(w, Testing.CoverageEvent.ToggleChanged);
        }
    }
}
