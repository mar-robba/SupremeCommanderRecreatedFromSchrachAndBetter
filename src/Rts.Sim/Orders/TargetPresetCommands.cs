using Rts.Sim.Core;

namespace Rts.Sim.Orders;

/// <summary>(M5) What a unit's weapons shoot first (per unit, <see cref="World.UnitStore.TargetPresets"/>; FAF's target
/// priority buttons). A candidate of the preset's class ranks before every other one, then the weapon's blueprint
/// TargetPriorities and the tier rule decide (<see cref="Combat.TargetPresets"/>). Append new values at the END.</summary>
public enum TargetPreset : byte
{
    /// <summary>No preset: the weapon's TargetPriorities and the tier rule alone.</summary>
    Default,
    /// <summary>Commanders (ACUs) first.</summary>
    Commander,
    /// <summary>Engineers (not commanders) first.</summary>
    Engineers,
    /// <summary>Structures first.</summary>
    Structures,
    /// <summary>Experimentals first.</summary>
    Experimentals,
    /// <summary>Units with anti-air weapons (mobile AA, SAM sites, AA ships) first.</summary>
    AntiAir,
}

/// <summary>(M5) Sets the target preset of the army's armed units. Executed by <see cref="Combat.TargetPresets.Apply"/>.</summary>
public sealed record SetTargetPresetCommand(int Army, UnitHandle[] Units, TargetPreset Preset) : Command(Army);
