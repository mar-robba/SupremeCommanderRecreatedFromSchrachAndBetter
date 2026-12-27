using System.Numerics;
using Rts.Client;
using Rts.Client.Menus;
using Rts.Sim;
using Rts.Sim.Data;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(R1) The crowds the renderer is measured on: the same units on the same places every run.</summary>
public class CrowdSceneTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static (Simulation Sim, GameConfig Cfg) Make(string scene, params string[] more)
    {
        var cfg = GameConfig.FromOptions(ClientOptions.Parse(["--scene", scene, .. more]));
        return (GameSession.CreateSimulation(Db, cfg, out _), cfg);
    }

    [Theory]
    [InlineData("crowd", 512, 5000)]
    [InlineData("crowd:fight", 512, 5000)]
    [InlineData("crowd:16k", 1024, 16000)]
    [InlineData("crowd:16k:fight", 1024, 16000)]
    [InlineData("crowd:5k:corner", 512, 5000)]
    public void EveryRunHasTheSameUnitsOfBothFactions(string scene, int map, int count)
    {
        var (sim, cfg) = Make(scene);
        Assert.Equal(map, sim.World.Terrain.Width);
        var u = sim.World.Units;
        var alive = Enumerable.Range(0, u.Capacity).Where(i => u.Alive[i]).ToList();
        Assert.InRange(alive.Count, count + 2, count + 40); // + the two bases
        Assert.InRange(alive.Count(i => u.Army[i] == 0), count * 2 / 5, count * 3 / 5);
        Assert.NotEqual(sim.World.Armies[0].Faction, sim.World.Armies[1].Faction);
        Assert.NotNull(cfg.SceneCamera);
        Assert.Equal(sim.StateHash(), Make(scene).Sim.StateHash());
    }

    [Fact]
    public void TheMarchWalksTheFightFightsAndTheCornerStands()
    {
        double Moved(string scene, out int hurt)
        {
            var sim = Make(scene).Sim;
            var u = sim.World.Units;
            var before = Enumerable.Range(0, u.Capacity).Where(i => u.Alive[i]).ToDictionary(i => i, i => u.Pos[i]);
            for (int t = 0; t < 150; t++) sim.Step([]);
            hurt = before.Keys.Count(i => !u.Alive[i] || u.Health[i] < Db[u.Bp[i]].MaxHealth * 0.999f);
            return before.Where(b => u.Alive[b.Key]).Average(b => Vector2.Distance(b.Value, u.Pos[b.Key]));
        }
        Assert.InRange(Moved("crowd:march", out int hurt), 15, 80);
        Assert.Equal(0, hurt); // two armies side by side, weapons held
        Assert.InRange(Moved("crowd:corner", out hurt), 0, 1);
        Assert.Equal(0, hurt);
        Moved("crowd:fight", out hurt);
        Assert.InRange(hurt, 100, 5000);
    }

    [Fact]
    public void AnUnknownWordIsAnError() => Assert.Throws<ArgumentException>(() => CrowdScene.Parse("crowd:9k"));
}
