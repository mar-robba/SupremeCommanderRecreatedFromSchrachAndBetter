using Rts.Sim.Data;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public static partial class SnapshotWriter
{
    /// <summary>(M2) <see cref="ArmyView.EconBreakdown"/>: the viewing army and its allies (every army when
    /// <paramref name="viewArmy"/> &lt; 0); enemies get null. One sequential pass over the alive units (after
    /// <see cref="WriteArmies"/>); no allocation once the snapshot has its per-army objects.</summary>
    private static void WriteEconBreakdown(SimWorld w, SimSnapshot s, int viewArmy)
    {
        int armies = w.Armies.Length;
        if (s.EconBreakdowns.Length != armies)
        {
            s.EconBreakdowns = new EconBreakdown[armies];
            for (int a = 0; a < armies; a++) s.EconBreakdowns[a] = new EconBreakdown();
        }
        bool any = false;
        for (int a = 0; a < armies; a++)
        {
            bool shown = viewArmy < 0 || w.IsAlly(viewArmy, a);
            s.Armies[a].EconBreakdown = shown ? s.EconBreakdowns[a] : null;
            if (!shown) continue;
            any = true;
            var b = s.EconBreakdowns[a];
            b.Clear();
            for (int p = 0; p < EcoPriorities.Count; p++)
            {
                b.MassEfficiency[p] = EconomySystem.MassEfficiencyFor(w, a, (EcoPriority)p);
                b.EnergyEfficiency[p] = EconomySystem.EnergyEfficiencyFor(w, a, (EcoPriority)p);
            }
            (b.FabricatorThreshold, b.FabricatorsOff) = FabricatorPolicy.Of(w, a);
        }
        if (!any) return;

        var u = w.Units;
        var strat = Strategic.StrategicState.Of(w);
        for (int k = 0; k < u.AliveCount; k++)
        {
            int i = u.AliveList[k];
            var b = s.Armies[u.Army[i]].EconBreakdown;
            if (b == null) continue;
            EconomySystem.RequestOf(w, strat, i, out float mass, out float energy);
            if (mass <= 0 && energy <= 0) continue;
            var bp = w.BpOf(i);
            var cat = CategoryOf(u, i, bp);
            var prio = u.Econ[i].Priority;
            int pi = (uint)prio < EcoPriorities.Count ? (int)prio : (int)EcoPriority.Normal;
            var c = new EconConsumerView { Unit = u.HandleOf(i), Bp = u.Bp[i], Category = cat, Priority = (EcoPriority)pi };
            if (mass > 0)
            {
                b.MassByCategory[(int)cat] += mass;
                b.MassByPriority[pi] += mass;
                b.MassRequest += mass;
                c.Request = mass;
                InsertTop(b.TopMass, ref b.TopMassCount, c);
            }
            if (energy > 0)
            {
                b.EnergyByCategory[(int)cat] += energy;
                b.EnergyByPriority[pi] += energy;
                b.EnergyRequest += energy;
                c.Request = energy;
                InsertTop(b.TopEnergy, ref b.TopEnergyCount, c);
            }
        }
    }

    /// <summary>(M2) The category of a consumer: what its build power does first (an upgrade, a missile stockpile,
    /// building / assisting / repairing / reclaiming / capturing: a factory or an engineer), then its blueprint
    /// (fabricator, silo, shield, other upkeep = intel / stealth), else Other.</summary>
    public static EconCategory CategoryOf(UnitStore u, int i, UnitBlueprint bp)
    {
        var mode = u.Builder[i].Mode;
        if (mode == BuilderMode.Upgrade || u.Upgrade[i].Active) return EconCategory.Upgrades;
        if (mode == BuilderMode.Stockpile) return EconCategory.Silos;
        if (bp.HasAny(UnitCategory.MassFabricator)) return EconCategory.Fabricators;
        if (mode != BuilderMode.None)
            return bp.HasAny(UnitCategory.Factory) ? EconCategory.Factories : EconCategory.Engineers;
        if (!u.Factory[i].Current.IsNone) return EconCategory.Factories;
        if (bp.Silo != null) return EconCategory.Silos;
        if (bp.Shield != null) return EconCategory.Shields;
        if (bp.Economy.MaintenanceEnergy > 0) return EconCategory.Intel;
        return EconCategory.Other;
    }

    /// <summary>Inserts <paramref name="c"/> into the sorted top list (largest request first, ties by unit index).</summary>
    private static void InsertTop(EconConsumerView[] top, ref int count, in EconConsumerView c)
    {
        int pos = count;
        while (pos > 0 && (c.Request > top[pos - 1].Request
                           || (c.Request == top[pos - 1].Request && c.Unit.Index < top[pos - 1].Unit.Index))) pos--;
        if (pos >= top.Length) return;
        for (int j = Math.Min(count, top.Length - 1); j > pos; j--) top[j] = top[j - 1];
        top[pos] = c;
        if (count < top.Length) count++;
    }
}
