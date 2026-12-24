using Rts.Client.Menus;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Sim;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Tests;

/// <summary>(VK6) What the first snapshot of a game with fog tells about the enemy: nothing.</summary>
public class FirstSnapshotTests
{
    private static readonly BlueprintDb Db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);

    private static int Arriving(out SimSnapshot first, out int local, FogMode fog = FogMode.Normal, bool noFog = false, bool replay = false, bool observer = false) =>
        Commanders(out first, out local, fog, noFog, replay, observer).WarpCount;

    private static DeathAnimator Commanders(out SimSnapshot first, out int local, FogMode fog = FogMode.Normal, bool noFog = false, bool replay = false, bool observer = false)
    {
        var options = GameOptions.SetupDefaults();
        options.Fog = fog;
        var sim = GameSession.CreateSimulation(Db, new GameConfig { Seed = 3, MapSize = 256, Options = options }, out local);
        var (runner, snapshots) = GameSession.Watch(sim, local, new ClientOptions { NoFog = noFog }, replay, observer);
        first = snapshots.Current;
        var context = new GameContext
        {
            Db = Db, Terrain = sim.World.Terrain, Runner = runner, Snapshots = snapshots, Camera = new RtsCamera(sim.World.Terrain),
            TerrainRenderer = null!, Feedback = new FeedbackMarkers(), LocalArmy = local,
        };
        var deaths = new DeathAnimator(context, new ParticleSystem(sim.World.Terrain));
        deaths.Sync();
        return deaths;
    }

    /// <summary>(R5) On Vulkan a commander is drawn once in every frame: by the lists of the tick or by the frame's own table, also when it begins or ends to
    /// arrive between two ticks. Over in the middle of one, it stands there whole.</summary>
    [Fact]
    public void WhoArrivesIsDrawnOnceInEveryFrame() => UnitGpu.Run(device =>
    {
        DeathAnimator arriving = Commanders(out SimSnapshot first, out _);
        DeathAnimator? deaths = null; // the first tick knows of no arrival, its frames do
        using var stage = new UnitPassTests.Stage(device);
        stage.Units.Selection.WarpsIn = (unit, gen) => deaths != null && deaths.WarpFrac(unit, gen, out _);
        int holograms = 0, whole = 0;
        for (int i = 0; i < 100; i++) // three seconds, a tick every four frames; the hologram ends in the third of one
        {
            if (i % 4 == 0)
            {
                first.Tick++; // else the table and the lists stay as they are
                stage.Poses.Build(first, null);
                stage.Units.Update(stage.Poses, first);
                deaths = arriving;
            }
            SpecialUnits.Collect(stage.Units, stage.Poses, null, first, 1, 0, null, deaths);
            Assert.Equal((i, first.UnitCount), (i, stage.Units.Selection.Count + stage.Units.OfFrame.Count));
            foreach (UnitRow row in stage.Units.OfFrame.Rows) _ = row.Built < 1 ? holograms++ : whole++;
            deaths!.Update(0.03f);
        }
        Assert.InRange(holograms, 50, 62);
        Assert.InRange(whole, 1, 3);
    });

    [Fact]
    public void OnlyTheCommandersThePlayerSeesArrive()
    {
        Assert.Equal(1, Arriving(out SimSnapshot first, out int local));
        Assert.Equal(local, first.ViewArmy);
        for (int i = 0; i < first.UnitCount; i++) Assert.Equal(local, first.Units[i].Army);
        Assert.True(first.UnitCount > 0);
    }

    [Fact]
    public void WhoeverSeesEverythingSeesAllCommandersArrive()
    {
        Assert.Equal(2, Arriving(out _, out _, noFog: true));
        Assert.Equal(2, Arriving(out _, out _, fog: FogMode.None));
        Assert.Equal(2, Arriving(out _, out _, replay: true));
        Assert.Equal(2, Arriving(out SimSnapshot first, out _, observer: true));
        Assert.Equal(-1, first.ViewArmy);
    }
}
