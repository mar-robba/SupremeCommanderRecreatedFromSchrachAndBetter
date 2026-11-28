using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>Adjacency bonus one structure (the giver) grants another (the receiver): fractional mass / energy
/// production bonus, energy-use and mass-use reductions (FA buff values, summed over every adjacent giver).</summary>
public readonly record struct AdjacencyEffect(float MassProd, float EnergyProd, float EnergyUse, float MassUse = 0)
{
    public bool IsZero => MassProd == 0 && EnergyProd == 0 && EnergyUse == 0 && MassUse == 0;
}

/// <summary>
/// SupCom / FA adjacency table (FAF <c>lua/sim/AdjacencyBuffs.lua</c> @3810). Every structure sharing a footprint edge
/// with the receiver counts once, whole, whatever the length of the shared edge; its value depends on the giver's kind
/// and the receiver's size class (footprint side: 2 = SIZE4, 3 = SIZE8, 4-5 = SIZE12, 6-7 = SIZE16, 8+ = SIZE20). Values
/// of all givers add up; reductions are capped at 100% (FA: <c>max(0, cost × (1 - Σ))</c>, no other cap).
/// <list type="bullet">
/// <item>Power generators (T1, T2 / hydrocarbon, T3) cut the energy use of "active" receivers (structures that build,
///   upgrade or stockpile missiles: FA EnergyActive) or else the upkeep of maintenance users (EnergyMaint).</item>
/// <item>Mass extractors (T1-T3) and mass fabricators (T2 = FA's T1MassFab table, T3) cut the mass use of active
///   receivers (MassActive).</item>
/// <item>Mass storage raises the mass production of extractors and fabricators (MassProduction); energy storage the
///   energy production of power generators (EnergyProduction).</item>
/// </list>
/// FA's weapon buffs (EnergyWeapon, RateOfFire) are not modelled.
/// </summary>
public static class AdjacencyRules
{
    /// <summary>Cap of the summed energy-use / mass-use reduction (FA floors the cost at 0: 100%).</summary>
    public const float MaxEnergyUseReduction = 1f;

    // Values by receiver size class (SIZE4, SIZE8, SIZE12, SIZE16, SIZE20), FAF AdjacencyBuffs.lua @3810.
    private static readonly float[] T1PgenActive = [0.0625f, 0.03125f, 0.0208f, 0.01563f, 0.0025f];
    private static readonly float[] T1PgenMaint = [0.0625f, 0.03125f, 0.0208f, 0.01563f, 0.0125f];
    private static readonly float[] T2Pgen = [0.125f, 0.125f, 0.125f, 0.125f, 0.125f]; // Active = Maint (and hydrocarbon)
    private static readonly float[] T3PgenActive = [0.1875f, 0.1875f, 0.1875f, 0.1562f, 0.05f];
    private static readonly float[] T3PgenMaint = [0.1875f, 0.1875f, 0.1875f, 0.1875f, 0.1875f];
    private static readonly float[] T1Mex = [0.1f, 0.05f, 0.0333f, 0.075f, 0.075f];
    private static readonly float[] T2Mex = [0.15f, 0.075f, 0.05f, 0.1f, 0.1f];
    private static readonly float[] T3Mex = [0.2f, 0.1f, 0.0667f, 0.125f, 0.125f];
    private static readonly float[] T1MassFab = [0.025f, 0.0125f, 0.008333f, 0.0125f, 0.0075f];
    private static readonly float[] T3MassFab = [0.2f, 0.2f, 0.125f, 0.2f, 0.0375f];
    private static readonly float[] EnergyStorageProd = [0.25f, 0.125f, 0.083334f, 0.0625f, 0.05f];
    private static readonly float[] MassStorageProd = [0.125f, 0.0625f, 0.03f, 0.03125f, 0.025f];

    /// <summary>FA size class of a structure (0 = SIZE4 ... 4 = SIZE20) from its footprint side.</summary>
    public static int SizeClass(UnitBlueprint bp)
    {
        int side = Math.Max(bp.FootprintX, bp.FootprintZ);
        return side <= 2 ? 0 : side == 3 ? 1 : side <= 5 ? 2 : side <= 7 ? 3 : 4;
    }

    /// <summary>FA "active" consumer: builds (BuildRate), upgrades in place, or stockpiles missiles.</summary>
    public static bool IsActiveUser(UnitBlueprint bp) =>
        bp.IsStructure && (bp.Economy.BuildRate > 0 || bp.Silo != null || bp.UpgradesToIndex >= 0);

    /// <summary>Receives the power generators' energy-use reduction (active users and upkeep users, not power generators).</summary>
    public static bool UsesEnergy(UnitBlueprint bp) =>
        bp.IsStructure && !bp.Has(UnitCategory.PowerGenerator) && (IsActiveUser(bp) || bp.Economy.MaintenanceEnergy > 0);

    /// <summary>Takes part in adjacency at all (as a giver or a receiver).</summary>
    public static bool Participates(UnitBlueprint bp) =>
        bp.IsStructure && (bp.HasAny(UnitCategory.PowerGenerator | UnitCategory.MassStorage | UnitCategory.EnergyStorage
                                     | UnitCategory.MassExtractor | UnitCategory.MassFabricator) || UsesEnergy(bp) || IsActiveUser(bp));

    /// <summary>Length (in grid cells) of the edge shared by two footprints, 0 if they do not touch along an edge.</summary>
    public static int SharedEdge(UnitBlueprint a, Vector2 pa, UnitBlueprint b, Vector2 pb)
    {
        var (ax0, az0, ax1, az1) = OccupancyGrid.Footprint(a, pa);
        var (bx0, bz0, bx1, bz1) = OccupancyGrid.Footprint(b, pb);
        if (ax1 + 1 == bx0 || bx1 + 1 == ax0)
            return Math.Max(0, Math.Min(az1, bz1) - Math.Max(az0, bz0) + 1);
        if (az1 + 1 == bz0 || bz1 + 1 == az0)
            return Math.Max(0, Math.Min(ax1, bx1) - Math.Max(ax0, bx0) + 1);
        return 0;
    }

    private static float[]? EnergyUseTable(UnitBlueprint pgen, bool active)
    {
        if (!pgen.Has(UnitCategory.PowerGenerator)) return null;
        if (pgen.Has(UnitCategory.HydroCarbon) || pgen.Tech == 2) return T2Pgen;
        if (pgen.Tech >= 3) return active ? T3PgenActive : T3PgenMaint;
        return active ? T1PgenActive : T1PgenMaint;
    }

    private static float[]? MassUseTable(UnitBlueprint g)
    {
        if (g.Has(UnitCategory.MassExtractor)) return g.Tech >= 3 ? T3Mex : g.Tech == 2 ? T2Mex : T1Mex;
        if (g.Has(UnitCategory.MassFabricator)) return g.Tech >= 3 ? T3MassFab : T1MassFab;
        return null;
    }

    /// <summary>Bonus <paramref name="giver"/> grants <paramref name="receiver"/> when they share an edge of
    /// <paramref name="edge"/> cells (any length counts whole).</summary>
    public static AdjacencyEffect Effect(UnitBlueprint giver, UnitBlueprint receiver, int edge)
    {
        if (edge <= 0 || !giver.IsStructure || !receiver.IsStructure) return default;
        int size = SizeClass(receiver);
        bool active = IsActiveUser(receiver);
        float mass = 0, energy = 0, use = 0, massUse = 0;
        if (UsesEnergy(receiver) && EnergyUseTable(giver, active) is { } et) use = et[size];
        if (active && MassUseTable(giver) is { } mt) massUse = mt[size];
        if (giver.Has(UnitCategory.MassStorage) && receiver.Economy.ProductionMass > 0) mass = MassStorageProd[size];
        if (giver.Has(UnitCategory.EnergyStorage) && receiver.Economy.ProductionEnergy > 0) energy = EnergyStorageProd[size];
        return new AdjacencyEffect(mass, energy, use, massUse);
    }

    public static AdjacencyEffect Effect(UnitBlueprint giver, Vector2 pg, UnitBlueprint receiver, Vector2 pr) =>
        Effect(giver, receiver, SharedEdge(giver, pg, receiver, pr));
}
