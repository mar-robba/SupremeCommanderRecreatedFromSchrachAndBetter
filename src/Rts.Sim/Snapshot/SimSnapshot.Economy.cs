using Rts.Sim.Core;
using Rts.Sim.Systems;

namespace Rts.Sim.Snapshot;

/// <summary>(M2) What a consumer's request is for: the rows of the stall panel (<see cref="EconBreakdown"/>).
/// Append-only. Chosen per unit by <c>SnapshotWriter.CategoryOf</c> from what its build power does and its blueprint.</summary>
public enum EconCategory : byte
{
    Factories,
    Engineers,
    Upgrades,
    Shields,
    Intel,
    Silos,
    Fabricators,
    Other,
}

/// <summary>(M2) One of an army's top consumers of a resource.</summary>
public struct EconConsumerView
{
    public UnitHandle Unit;
    /// <summary>Blueprint index of the unit.</summary>
    public int Bp;
    /// <summary>Request per second of this resource (<see cref="EconomySystem.RequestOf"/>), before efficiency.</summary>
    public float Request;
    public EconCategory Category;
    public EcoPriority Priority;
}

/// <summary>
/// (M2) Who eats an army's economy: the requests per category and per priority class, the top consumers of each
/// resource, the efficiency each class got in the last economy step and the fabricator policy. Built by
/// <c>SnapshotWriter.WriteEconBreakdown</c> for the viewing army and its allies only (an enemy's
/// <see cref="ArmyView.EconBreakdown"/> is null); every army without fog. Requests are the ones the next economy
/// step pays (so their sum can differ from <see cref="ArmyView.MassDemand"/>, the last step's demand, by one tick).
/// Preallocated per snapshot and army; reused, never allocated per tick.
/// </summary>
public sealed class EconBreakdown
{
    /// <summary>Number of <see cref="EconCategory"/> values (the length of the per-category arrays).</summary>
    public const int Categories = 8;
    /// <summary>Length of the top-consumer lists.</summary>
    public const int Top = 5;

    /// <summary>Requests per second by <see cref="EconCategory"/>.</summary>
    public readonly float[] MassByCategory = new float[Categories];
    public readonly float[] EnergyByCategory = new float[Categories];
    /// <summary>Requests per second by priority class (indexed by the <see cref="EcoPriority"/> value).</summary>
    public readonly float[] MassByPriority = new float[EcoPriorities.Count];
    public readonly float[] EnergyByPriority = new float[EcoPriorities.Count];
    /// <summary>Efficiency (0..1) each priority class got in the last economy step (indexed by the enum value).</summary>
    public readonly float[] MassEfficiency = new float[EcoPriorities.Count];
    public readonly float[] EnergyEfficiency = new float[EcoPriorities.Count];
    /// <summary>The largest requests, largest first; equal requests by unit index. Valid entries: the counts.</summary>
    public readonly EconConsumerView[] TopMass = new EconConsumerView[Top];
    public readonly EconConsumerView[] TopEnergy = new EconConsumerView[Top];
    public int TopMassCount, TopEnergyCount;
    /// <summary>Sums of the requests (all categories).</summary>
    public float MassRequest, EnergyRequest;
    /// <summary>Fabricator policy (<see cref="FabricatorPolicy"/>): energy-storage threshold (0 = none) and whether it
    /// holds the fabricators paused now.</summary>
    public float FabricatorThreshold;
    public bool FabricatorsOff;

    internal void Clear()
    {
        Array.Clear(MassByCategory);
        Array.Clear(EnergyByCategory);
        Array.Clear(MassByPriority);
        Array.Clear(EnergyByPriority);
        TopMassCount = TopEnergyCount = 0;
        MassRequest = EnergyRequest = 0;
    }
}

/// <summary>(M2) The economy breakdowns of the snapshot (SnapshotWriter.Economy.cs).</summary>
public sealed partial class SimSnapshot
{
    /// <summary>One preallocated breakdown per army; <see cref="ArmyView.EconBreakdown"/> points here or is null.</summary>
    public EconBreakdown[] EconBreakdowns = [];
}
