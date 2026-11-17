using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Snapshot;

public static partial class SnapshotWriter
{
    private static void WriteArmies(SimWorld w, SimSnapshot s)
    {
        if (s.Armies.Length != w.Armies.Length) s.Armies = new ArmyView[w.Armies.Length];
        for (int a = 0; a < w.Armies.Length; a++)
        {
            var ar = w.Armies[a];
            var e = ar.Eco;
            s.Armies[a] = new ArmyView
            {
                Index = a, Team = ar.Team, Color = ar.Color, Faction = ar.Faction, Name = ar.Name, Defeated = ar.Defeated, UnitCount = ar.UnitCount, UnitCap = ar.UnitCap,
                Score = ar.Stats.Score(),
                Mass = e.Mass, MassMax = e.MassMax, MassIncome = e.MassIncome, MassDemand = e.MassDemand, MassEfficiency = e.MassEfficiency,
                Energy = e.Energy, EnergyMax = e.EnergyMax, EnergyIncome = e.EnergyIncome, EnergyDemand = e.EnergyDemand, EnergyEfficiency = e.EnergyEfficiency,
            };
        }
    }
}
