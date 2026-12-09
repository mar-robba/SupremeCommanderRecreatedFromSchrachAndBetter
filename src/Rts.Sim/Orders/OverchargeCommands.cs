using Rts.Sim.Core;

namespace Rts.Sim.Orders;

/// <summary>ACU Overcharge toggle (SupCom): On=true arms Overcharge (stays armed until toggled off), false disarms it
/// (a held charge goes back to storage). Only units with an Overcharge weapon react; executed by
/// <see cref="Combat.OverchargeSystem.Apply"/>.</summary>
public sealed record SetOverchargeCommand(int Army, UnitHandle[] Units, bool On) : Command(Army);

/// <summary>(M5) Auto-Overcharge toggle (FAF's right-click on the Overcharge button): while on, the ACU charges an
/// Overcharge shot by itself whenever it is engaged, off reload, not building / repairing / reclaiming / upgrading and its
/// army stores at least MinEnergy, and the shot goes to the best target of FAF's AutoOverCharge priorities. Executed by
/// <see cref="Combat.OverchargeSystem.ApplyAuto"/> (flag <see cref="World.UnitFlags.AutoOvercharge"/>).</summary>
public sealed record SetAutoOverchargeCommand(int Army, UnitHandle[] Units, bool On) : Command(Army);
