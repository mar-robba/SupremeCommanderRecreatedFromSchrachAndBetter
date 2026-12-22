using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(Track C, G1b) Blueprints made in memory (<see cref="BlueprintDb.LoadDirectory"/>'s <c>extra</c>, the client's CAD
/// test units) fight like the files' ones, with the same result at any thread count.</summary>
public class ExtraBlueprintTests
{
    private static UnitBlueprint Unit(string id, float health, bool hullAimed) => new()
    {
        Id = id, Name = id, Categories = ["Mobile", "Land", "DirectFire", "Tech1"], MaxHealth = health, Radius = 1.5f,
        Economy = new EconomyBlueprint { BuildCostMass = health / 6, BuildTime = 10 },
        Movement = new MovementBlueprint { Layer = MotionLayer.Land, MaxSpeed = 3, TurnRate = 60 },
        Intel = new IntelBlueprint { VisionRadius = 24 },
        Weapons = [new WeaponBlueprint { Range = 20, Damage = 60, HullAimed = hullAimed, YawMin = hullAimed ? -10 : -180, YawMax = hullAimed ? 10 : 180, Muzzles = [new Vector3(0, 1, 2)] }],
        Hitboxes = [new HitboxBlueprint { Size = new Vector3(2, 1.5f, 4), Offset = new Vector3(0, 0.75f, 0) }],
        Visual = new VisualBlueprint { Size = new Vector3(2, 1.5f, 4) },
    };

    private static (ulong Hash, int Alive) Run(int threads)
    {
        int was = Par.MaxThreads;
        Par.MaxThreads = threads;
        try
        {
            var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: [Unit("cadtest_a", 1500, false), Unit("cadtest_b", 700, true)]);
            var heights = new float[65 * 65];
            Array.Fill(heights, 10f);
            var terrain = new Terrain(64, 64, heights, 0f, [], [new Vector2(10, 10), new Vector2(54, 54)], 1);
            var sim = new Simulation(new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 }], 7, unitCapacity: 512, projectileCapacity: 2048));
            for (int k = 0; k < 6; k++)
            {
                sim.World.SpawnUnit(db.IndexOf("cadtest_a"), 0, new Vector2(20, 12 + 7 * k), 0);
                sim.World.SpawnUnit(db.IndexOf("cadtest_b"), 1, new Vector2(36, 12 + 7 * k), 1);
            }
            for (int t = 0; t < 400; t++) sim.Step([]);
            return (sim.StateHash(), sim.World.Units.AliveCount);
        }
        finally { Par.MaxThreads = was; }
    }

    [Fact]
    public void ExtraBlueprintsFightTheSameAtOneAndEightThreads()
    {
        var one = Run(1);
        Assert.InRange(one.Alive, 1, 11);
        Assert.Equal(one, Run(8));
    }
}
