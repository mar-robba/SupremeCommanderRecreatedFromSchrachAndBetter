using Rts.Sim.Core;

namespace Rts.Sim.Orders;

/// <summary>
/// SupCom pause button: Paused=true stops factories, engineers, upgrades, missile silos and mass fabricators (and
/// switches off upkeep users such as shields/radar): they stop consuming and progressing until unpaused. A paused
/// structure with an in-place upgrade in progress only pauses the upgrade (it keeps producing). Executed by
/// <see cref="Systems.PauseSystem"/>.
/// </summary>
public sealed record SetPausedCommand(int Army, UnitHandle[] Units, bool Paused) : Command(Army);

/// <summary>Missile silos (TML, nuke, anti-nuke): Auto=false stops starting new missiles (the one in progress is
/// finished; launches still work), true resumes (FA's silo auto-build toggle, default on). Executed by
/// <see cref="Strategic.SiloSystem"/>; other units ignore it.</summary>
public sealed record SetSiloAutoCommand(int Army, UnitHandle[] Units, bool Auto) : Command(Army);

/// <summary>Submarines: Submerged=true dives, false surfaces (SupCom dive toggle). Executed by
/// <see cref="Naval.Submarines"/>; other units ignore it.</summary>
public sealed record SetSubmergedCommand(int Army, UnitHandle[] Units, bool Submerged) : Command(Army);

/// <summary>(M2) Economy priority of the army's own consumers (High / Normal / Low): in a stall the economy serves
/// High first, then Normal, then Low (<see cref="Systems.EconomySystem"/>). Units that cannot pause ignore it.
/// Executed by <see cref="Systems.EcoPriorities.Apply"/>.</summary>
public sealed record SetEcoPriorityCommand(int Army, UnitHandle[] Units, Systems.EcoPriority Priority) : Command(Army);

/// <summary>(M2) Mass fabricator auto-toggle of the army: Threshold (0..1 of energy storage) &gt; 0 pauses the army's
/// fabricators when stored energy falls below it and resumes them above it plus a hysteresis band; 0 = off (the
/// default: fabricators run until paused by hand). Executed by <see cref="Systems.FabricatorPolicy.Set"/>.</summary>
public sealed record SetFabricatorPolicyCommand(int Army, float Threshold) : Command(Army);
