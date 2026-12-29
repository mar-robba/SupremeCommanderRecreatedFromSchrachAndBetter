using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(I6a) What the client's rectangle drag sends (one queued Build order per copy, split among the engineers)
/// builds every copy: the sim needs nothing new for it.</summary>
public class BuildRectangleTests
{
    [Theory]
    [InlineData("uef", 1)]
    [InlineData("cybran", 3)]
    public void ThreeByFourRectangleBuildsTwelveStructures(string faction, int engineers)
    {
        var t = TestWorld.Flat(128).Army(faction).Army("uef");
        var w = t.W;
        int pgen = w.Blueprints.Factions.RoleBlueprint(faction, FactionRoles.PgenT1);
        int eng = w.Blueprints.Factions.RoleBlueprint(faction, FactionRoles.EngineerT1);
        var bp = w.Blueprints[pgen];
        var units = t.Spawn(w.Blueprints[eng].Id, engineers, new Vector2(40, 40), spacing: 3);
        t.Unit(w.Blueprints[w.Blueprints.Factions.CommanderOf(faction)].Id, new Vector2(20, 20)); // its storage: a bare world has none
        int before = t.Alive(0, bp.Id);

        var orders = new List<Command>();
        for (int k = 0; k < 12; k++)
        {
            var at = OccupancyGrid.SnapStructure(bp, new Vector2(50 + k % 4 * (bp.FootprintX + 1), 50 + k / 4 * (bp.FootprintZ + 1)));
            orders.Add(new IssueOrderCommand(0, [units[k % engineers]], Order.BuildAt(pgen, at), true));
        }
        t.Run(1, orders.ToArray());
        int Built() => t.UnitsOf(0, bp.Id).Count(i => w.Units.IsComplete(i));
        for (int tick = 0; tick < 12000 && Built() < before + 12; tick += 10)
        {
            var a = w.Armies[0];
            a.Eco.Mass = a.Eco.MassMax;
            a.Eco.Energy = a.Eco.EnergyMax;
            t.Run(10);
        }
        Assert.Equal(before + 12, Built());
        Assert.All(units, u => Assert.Equal(0, w.Units.Orders[u.Index].Count));
    }
}
