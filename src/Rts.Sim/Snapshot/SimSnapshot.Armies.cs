using System.Numerics;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public struct ArmyView
{
    public int Index;
    public int Team;
    public uint Color;
    /// <summary>Faction id (BlueprintDb.Factions).</summary>
    public string Faction;
    /// <summary>Display name (lobby/setup name; immutable string, shared with the army).</summary>
    public string Name;
    public bool Defeated;
    public int UnitCount;
    /// <summary>(6b) Max live units of the army (GameOptions.UnitCap; lifted in sandbox).</summary>
    public int UnitCap;
    /// <summary>(6b, G6) Current score (<see cref="World.ArmyStats.Score(float, float, int, int)"/>).</summary>
    public int Score;
    public float Mass, MassMax, MassIncome, MassDemand, MassEfficiency;
    public float Energy, EnergyMax, EnergyIncome, EnergyDemand, EnergyEfficiency;
    /// <summary>(M2) Who eats the economy (SimSnapshot.Economy.cs); null for an enemy of the viewing army.</summary>
    public EconBreakdown? EconBreakdown;
}

/// <summary>Per-army state (economy, score, cap) and the sandbox status of the snapshot (SnapshotWriter.Armies.cs).</summary>
public sealed partial class SimSnapshot
{
    public ArmyView[] Armies = [];
    /// <summary>Sandbox mode settings (cheat toggles, AI per army); null outside sandbox. Immutable, see SandboxSystem.</summary>
    public Systems.SandboxStatus? Sandbox;
}
