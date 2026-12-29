using System.Numerics;
using Rts.Sim.Data;
using Rts.Sim.Naval;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>
/// The merge tier's quick stand-in (tools/test/tiers.py) for
/// UpgradeTests.EveryTechBlueprintSpawnsCompleteThroughDebugSpawn, which builds a skirmish per blueprint (~50 s): here
/// every T2+ blueprint is spawned in one world, half land and half deep water, and lives 20 ticks complete and unhurt.
/// </summary>
public class LeanBlueprintSpawnTests
{
    [Fact]
    public void EveryTechBlueprintSpawnsCompleteInOneWorld()
    {
        const int Size = 1024, Spacing = 32, PerRow = 30;
        var tw = TestWorld.Flat(Size).Water(0, 600, Size, Size, depth: 6f);
        var w = tw.W;
        var commands = new List<Command>();
        var expected = new List<int>();
        int land = 0, water = 0;
        for (int b = 0; b < w.Blueprints.Count; b++)
        {
            var bp = w.Blueprints[b];
            if (bp.Tech < 2) continue;
            bool wet = NavalRules.IsWaterStructure(bp) || (bp.IsMobile && bp.Movement.Layer is MotionLayer.Water or MotionLayer.Sub);
            int slot = wet ? water++ : land++;
            var at = new Vector2(20 + slot % PerRow * Spacing, (wet ? 630 : 20) + slot / PerRow * Spacing);
            Assert.True(at.Y < (wet ? Size - 8 : 590), $"no room left in the test world for {bp.Id}");
            commands.Add(new DebugSpawnCommand(0, b, at, 1));
            expected.Add(b);
        }
        Assert.True(expected.Count >= 30, $"only {expected.Count} T2/T3 blueprints");

        tw.Run(20, commands.ToArray());

        var alive = tw.UnitsOf(0);
        foreach (int b in expected)
        {
            var bp = w.Blueprints[b];
            int i = alive.FindIndex(u => w.Units.Bp[u] == b);
            Assert.True(i >= 0, $"{bp.Id} did not spawn");
            i = alive[i];
            Assert.True((w.Units.Flags[i] & UnitFlags.UnderConstruction) == 0, $"{bp.Id} spawned unfinished");
            Assert.Equal(bp.MaxHealth, w.Units.Health[i], 1);
        }
    }
}
