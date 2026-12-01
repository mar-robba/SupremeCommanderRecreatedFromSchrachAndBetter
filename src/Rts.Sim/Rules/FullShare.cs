using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Rules;

/// <summary>
/// (M8) Share condition <see cref="ShareCondition.FullShare"/> (FAF lobby "Full Share"): when an army is defeated by
/// its commander's death (assassination), its units and stored resources go to the strongest living ally (highest
/// <see cref="ArmyStats.Score()"/>, ties to the lowest army index; FAF gives them to the ally with the highest score
/// or rating: the score part is what we keep). Units go over the heir's unit cap (as FAF). Other commander-category
/// units of the army die. No living ally = nothing happens (the caller destroys the units). Sequential (CleanupSystem).
/// </summary>
public static class FullShare
{
    /// <summary>The ally that inherits <paramref name="army"/> (-1 = none).</summary>
    public static int Heir(SimWorld w, int army)
    {
        int best = -1, bestScore = int.MinValue;
        for (int a = 0; a < w.Armies.Length; a++)
        {
            if (a == army || w.Armies[a].Defeated || !w.IsAlly(army, a)) continue;
            int s = w.Armies[a].Stats.Score();
            if (s > bestScore) { best = a; bestScore = s; }
        }
        return best;
    }

    /// <summary>Gives the units and stored resources of the defeated <paramref name="army"/> to its heir. False = no heir.</summary>
    public static bool Give(SimWorld w, int army)
    {
        int heir = Heir(w, army);
        if (heir < 0) return false;
        var u = w.Units;
        for (int i = 0; i < u.Capacity; i++)
        {
            if (!u.Alive[i] || u.Army[i] != army || (u.Flags[i] & UnitFlags.Dead) != 0) continue;
            if (w.BpOf(i).Has(UnitCategory.Commander)) w.KillUnit(i, UnitHandle.None); // commanders never change hands
            else UnitTransfer.Transfer(w, i, heir);
        }
        // Stored resources, clamped to the heir's free storage.
        var from = w.Armies[army];
        var to = w.Armies[heir];
        float m = MathF.Max(0, MathF.Min(from.Eco.Mass, to.Eco.MassMax - to.Eco.Mass));
        float e = MathF.Max(0, MathF.Min(from.Eco.Energy, to.Eco.EnergyMax - to.Eco.Energy));
        to.Eco.Mass += m; to.Eco.Energy += e;
        from.Eco.Mass -= m; from.Eco.Energy -= e;
        from.Stats.MassGiven += m; from.Stats.EnergyGiven += e;
        to.Stats.MassReceived += m; to.Stats.EnergyReceived += e;
        Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FullShareTransfer);
        return true;
    }
}
