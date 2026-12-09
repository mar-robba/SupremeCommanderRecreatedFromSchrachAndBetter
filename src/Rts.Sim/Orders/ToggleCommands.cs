using Rts.Sim.Core;

namespace Rts.Sim.Orders;

/// <summary>(M6) A switchable ability of a unit (FAF blueprint <c>General.ToggleCaps</c>). The blueprint lists the kinds a
/// unit has (<see cref="Data.UnitBlueprint.Toggles"/>); each is switched by <see cref="SetToggleCommand"/> and acts
/// beside Pause, which still switches everything off (<see cref="Systems.Toggles"/>). FAF's WeaponToggle is not here: FAF
/// uses it for the Salem's land mode and our Salem is amphibious by its layer; holding fire is the fire state.
/// Append new values at the END (the value is the bit index of <see cref="ToggleMask"/>).</summary>
public enum ToggleKind : byte
{
    /// <summary>Shield generators, mobile shields, personal shields: the shield drops and costs nothing.</summary>
    Shield,
    /// <summary>Radar / sonar / omni sensors: they stop sensing.</summary>
    Intel,
    /// <summary>Radar jammers (false blips).</summary>
    Jamming,
    /// <summary>Radar / sonar stealth and stealth fields.</summary>
    Stealth,
    /// <summary>Cloak (the Cybran T1 land scout).</summary>
    Cloak,
    /// <summary>Production: mass extractors and fabricators stop producing (and paying upkeep); engineering
    /// stations stop working.</summary>
    Production,
}

/// <summary>(M6) Per-unit toggle state (<see cref="World.UnitStore.ToggleOff"/>): a set bit = that ability switched off.
/// <see cref="Dormant"/> is derived: every upkeep-using ability of the unit is switched off, so it pays no upkeep.</summary>
[Flags]
public enum ToggleMask : byte
{
    None = 0,
    Shield = 1,
    Intel = 2,
    Jamming = 4,
    Stealth = 8,
    Cloak = 16,
    Production = 32,
    /// <summary>Derived (set by <see cref="Systems.Toggles.Apply"/>): no upkeep, no production.</summary>
    Dormant = 1 << 7,
}

/// <summary>(M6) Switches one toggle of the army's units on or off; units whose blueprint lacks the toggle are skipped.
/// Executed by <see cref="Systems.Toggles.Apply"/>. The UI shows a toggle as on, off or mixed over a selection (I2) from
/// <see cref="Snapshot.UnitView.ToggleOff"/>.</summary>
public sealed record SetToggleCommand(int Army, UnitHandle[] Units, ToggleKind Kind, bool On) : Command(Army);
