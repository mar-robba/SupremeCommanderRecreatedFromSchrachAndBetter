using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(Track C, G6) The wait after aiming (WeaponBlueprint.AimDelay, held in WeaponState.SalvoTimer): a game saved in the
/// middle of it goes on the same, with 1 and with several threads.</summary>
public class AimDelayTests
{
    /// <summary>Enough gunners for more than one chunk of <c>WeaponSystem</c> (128).</summary>
    private const int Pairs = 150, Delay = 10, Wait = 25, Ticks = 60;

    private static UnitBlueprint Unit(string id, float delay) => new()
    {
        Id = id, Name = id, Tech = 1, Categories = ["Mobile", "Land", "DirectFire", "Tech1"],
        MaxHealth = 1e6f, Radius = 0.5f, FootprintX = 1, FootprintZ = 1,
        Economy = new EconomyBlueprint { BuildCostMass = 1, BuildCostEnergy = 1, BuildTime = 1 },
        Movement = new MovementBlueprint { Layer = MotionLayer.Land, MaxSpeed = 2, Acceleration = 2, TurnRate = 90 },
        Intel = new IntelBlueprint { VisionRadius = 30 },
        Weapons = [new WeaponBlueprint
        {
            Name = "gun", Range = 12, Damage = 1, RateOfFire = 2, MuzzleVelocity = 40, TurretTurnRate = 90, FiringTolerance = 3,
            TargetLayers = ["Land"], Muzzles = [new Vector3(0, 0.6f, 0.5f)], AimDelay = delay,
        }],
        Hitboxes = [new HitboxBlueprint { Size = Vector3.One, Offset = new Vector3(0, 0.5f, 0) }],
        Visual = new VisualBlueprint { Size = Vector3.One, Icon = "land_direct" },
    };

    /// <summary>Gunners looking along +x, each with a unit that holds fire 10 behind it.</summary>
    private static (Simulation Sim, UnitHandle[] Gunners) Setup()
    {
        var gun = Unit("delay_gun", Delay * SimWorld.Dt);
        var foe = Unit("delay_foe", 0);
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: [gun, foe]);
        const int size = 512;
        var heights = new float[(size + 1) * (size + 1)];
        Array.Fill(heights, 10);
        var terrain = new Terrain(size, size, heights, 0f, [], [new Vector2(40, 20), new Vector2(200, 20)], 1);
        var world = new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 }], 7, unitCapacity: 2 * Pairs, projectileCapacity: 4096);
        var sim = new Simulation(world);
        var gunners = new UnitHandle[Pairs];
        var foes = new UnitHandle[Pairs];
        for (int n = 0; n < Pairs; n++)
        {
            var at = new Vector2(40 + 40 * (n % 2), 20 + 6 * n / 2);
            gunners[n] = world.SpawnUnit(db.IndexOf(gun.Id), 0, at, 0);
            foes[n] = world.SpawnUnit(db.IndexOf(foe.Id), 1, at - new Vector2(10, 0), 0);
        }
        sim.Step([new SetFireStateCommand(1, foes, FireState.HoldFire)]);
        return (sim, gunners);
    }

    private static int Shots(SimWorld w)
    {
        var p = w.Projectiles;
        int n = 0;
        for (int k = 0; k < p.AliveCount; k++) if (p.Army[p.AliveList[k]] == 0) n++;
        return n;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void SaveInTheMiddleOfTheWaitAndThreadCountsGiveTheSameGame(int threads)
    {
        List<(ulong, int)> Play(bool reload, int n) => TestWorld.WithThreads(n, () =>
        {
            var (sim, gunners) = Setup();
            for (int t = 0; t < Wait; t++) sim.Step([]);
            var w = sim.World;
            // every turret is round and counting down, none has fired
            Assert.All(gunners, g =>
            {
                var ws = w.Units.Weapons[g.Index * UnitStore.MaxWeapons];
                Assert.True(MathF.Abs(DMath.AngleDiff(ws.TurretHeading, DMath.Pi)) < 0.06f, $"heading {ws.TurretHeading}");
                Assert.InRange(ws.SalvoTimer, SimWorld.Dt, Delay * SimWorld.Dt);
            });
            Assert.Equal(0, Shots(w));
            if (reload) sim = WorldState.Restore(WorldState.Capture(sim), sim.World.Blueprints, sim.World.Terrain);
            var log = new List<(ulong, int)>();
            for (int t = 0; t < Ticks; t++)
            {
                sim.Step([]);
                log.Add((sim.StateHash(), Shots(sim.World)));
            }
            Assert.Contains(log, l => l.Item2 >= Pairs);
            return log;
        });
        var one = Play(false, 1);
        Assert.Equal(one, Play(false, threads));
        Assert.Equal(one, Play(true, threads));
    }
}
