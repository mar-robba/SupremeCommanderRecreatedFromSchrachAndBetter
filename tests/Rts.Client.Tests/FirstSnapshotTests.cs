using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>(VK6) What the first snapshot of a game with fog tells about the enemy: nothing.</summary>
public class FirstSnapshotTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static int Arriving(bool fog, out SimSnapshot first, out int local)
    {
        var sim = GameSession.CreateSimulation(Db, new GameConfig { Seed = 3, MapSize = 256 }, out local);
        var runner = new SimRunner(sim);
        if (fog) FogRenderer.FilterFromTheStart(runner, sim, local);
        var snapshots = new SnapshotInterpolator(runner);
        first = snapshots.Current;
        var context = new GameContext
        {
            Db = Db, Terrain = sim.World.Terrain, Runner = runner, Snapshots = snapshots, Camera = new RtsCamera(sim.World.Terrain),
            TerrainRenderer = null!, Feedback = new FeedbackMarkers(), LocalArmy = local,
        };
        var deaths = new DeathAnimator(context, new ParticleSystem(sim.World.Terrain));
        deaths.Sync();
        return deaths.WarpCount;
    }

    [Fact]
    public void OnlyTheCommandersThePlayerSeesArrive()
    {
        Assert.Equal(2, Arriving(fog: false, out _, out _));
        Assert.Equal(1, Arriving(fog: true, out SimSnapshot first, out int local));
        Assert.Equal(local, first.ViewArmy);
        for (int i = 0; i < first.UnitCount; i++) Assert.Equal(local, first.Units[i].Army);
        Assert.True(first.UnitCount > 0);
    }
}
