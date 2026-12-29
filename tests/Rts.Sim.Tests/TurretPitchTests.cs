using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(Track C, G6) Optional elevation limits and speed of a weapon (WeaponBlueprint.PitchMin / PitchMax / TurretPitchRate):
/// the shot waits for the barrel, a target outside the arc is not fired at, a hull-aimed weapon out of its arc is silent.</summary>
public class TurretPitchTests
{
    private const float Deg = MathF.PI / 180, Ground = 10, Muzzle = 0.6f, Rate = 20;

    private static UnitBlueprint Unit(string id, float min = -90, float max = 90, float rate = 0, bool hull = false) => new()
    {
        Id = id, Name = id, Tech = 1, Categories = ["Mobile", "Land", "DirectFire", "Tech1"],
        MaxHealth = 1e6f, Radius = 0.5f, FootprintX = 1, FootprintZ = 1,
        Economy = new EconomyBlueprint { BuildCostMass = 1, BuildCostEnergy = 1, BuildTime = 1 },
        Movement = new MovementBlueprint { Layer = MotionLayer.Land, MaxSpeed = 2, Acceleration = 2, TurnRate = 90 },
        Intel = new IntelBlueprint { VisionRadius = 30 },
        Weapons = [new WeaponBlueprint
        {
            Name = "gun", Range = 20, Damage = 1, RateOfFire = 2, MuzzleVelocity = 40, TurretTurnRate = 90, FiringTolerance = 3,
            TargetLayers = ["Land"], Muzzles = [new Vector3(0, Muzzle, 0.5f)], HullAimed = hull, YawMin = hull ? 0 : -180, YawMax = hull ? 0 : 180,
            PitchMin = min, PitchMax = max, TurretPitchRate = rate,
        }],
        Hitboxes = [new HitboxBlueprint { Size = Vector3.One, Offset = new Vector3(0, 0.5f, 0) }],
        Visual = new VisualBlueprint { Size = new Vector3(1, 1, 1), Icon = "land_direct" },
    };

    /// <summary>The gun at the centre looking along +x, a unit that holds fire 10 away (behind = -x), on ground
    /// <paramref name="height"/> above the gun's.</summary>
    private static (Simulation Sim, UnitHandle Me) Setup(float height, UnitBlueprint gun, bool behind = false)
    {
        var foe = Unit("pitch_foe");
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: [gun, foe]);
        const int size = 64;
        var mid = new Vector2(32, 32);
        var at = mid + new Vector2(behind ? -10 : 10, 0);
        var heights = new float[(size + 1) * (size + 1)];
        for (int z = 0; z <= size; z++)
            for (int x = 0; x <= size; x++)
                heights[z * (size + 1) + x] = Ground + height * Math.Clamp((x - mid.X) / (at.X - mid.X), 0, 1); // an even slope: no ridge in the way
        var terrain = new Terrain(size, size, heights, 0f, [], [mid, at], 1);
        var world = new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 }], 7, unitCapacity: 16, projectileCapacity: 256);
        var sim = new Simulation(world);
        var me = world.SpawnUnit(db.IndexOf(gun.Id), 0, mid, 0);
        var them = world.SpawnUnit(db.IndexOf(foe.Id), 1, at, 0);
        sim.Step([new SetFireStateCommand(1, [them], FireState.HoldFire)]);
        return (sim, me);
    }

    private static float Pitch(Simulation sim, UnitHandle me) => sim.World.Units.Weapons[me.Index * UnitStore.MaxWeapons].TurretPitch;
    private static int Shots(Simulation sim)
    {
        var p = sim.World.Projectiles;
        int n = 0;
        for (int k = 0; k < p.AliveCount; k++) if (p.Army[p.AliveList[k]] == 0) n++;
        return n;
    }

    /// <summary>The elevation of the target's centre as the weapon sees it.</summary>
    private static float Wanted(float height) => MathF.Atan2(height + 0.5f - Muzzle, 10);

    [Theory]
    [InlineData(4)]
    [InlineData(-4)]
    public void TheShotWaitsForTheElevation(float height)
    {
        var (sim, me) = Setup(height, Unit("pitch_gun", -45, 45, Rate));
        float first = -1;
        for (int t = 0; t < 40 && first < 0; t++)
        {
            float before = Pitch(sim, me);
            Assert.True(MathF.Abs(before) <= MathF.Abs(Wanted(height)) + 3 * Deg);
            sim.Step([]);
            Assert.True(MathF.Abs(Pitch(sim, me) - before) <= Rate * Deg * SimWorld.Dt + 1e-4f);
            if (Shots(sim) > 0) first = MathF.Abs(Pitch(sim, me));
        }
        Assert.True(first >= 0, "no shot");
        Assert.InRange(first, MathF.Abs(Wanted(height)) - 4 * Deg, MathF.Abs(Wanted(height)) + 3 * Deg);
    }

    [Theory]
    [InlineData(8, -45, 15)] // too high
    [InlineData(-6, -5, 45)] // too low
    public void ATargetOutsideTheArcIsNotFiredAt(float height, float min, float max)
    {
        var (sim, me) = Setup(height, Unit("pitch_gun", min, max, Rate));
        for (int t = 0; t < 60; t++)
        {
            sim.Step([]);
            Assert.Equal(0, Shots(sim));
            Assert.InRange(Pitch(sim, me), min * Deg - 1e-4f, max * Deg + 1e-4f);
        }
        Assert.NotEqual(0, Pitch(sim, me)); // it did try
    }

    [Fact]
    public void UnderAMoveOrderAHullAimedWeaponOutOfItsArcIsSilent()
    {
        var (sim, me) = Setup(0, Unit("pitch_gun", hull: true), behind: true);
        sim.Step([new FormationMoveCommand(0, [me], OrderType.Move, new Vector2(52, 32), new Vector2(52, 32), Vector2.UnitX, false)]);
        for (int t = 0; t < 30; t++)
        {
            sim.Step([]);
            Assert.True(Shots(sim) == 0, $"t{t} at {sim.World.Units.Pos[me.Index]} hull {sim.World.Units.Heading[me.Index]} turret {sim.World.Units.Weapons[me.Index * UnitStore.MaxWeapons].TurretHeading}");
        }
        Assert.True(sim.World.Units.Pos[me.Index].X > 33, "it drove");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void SaveHalfWayAndThreadCountsGiveTheSameGame(int threads)
    {
        ulong Play(bool reload) => TestWorld.WithThreads(threads, () =>
        {
            var (sim, me) = Setup(4, Unit("pitch_gun", -45, 45, Rate, hull: true), behind: true);
            for (int t = 0; t < 5; t++) sim.Step([]);
            Assert.InRange(Pitch(sim, me), 1 * Deg, Wanted(4) - 3 * Deg); // still on its way
            if (reload) sim = WorldState.Restore(WorldState.Capture(sim), sim.World.Blueprints, sim.World.Terrain);
            for (int t = 0; t < 40; t++) sim.Step([]);
            Assert.True(Shots(sim) > 0);
            return sim.StateHash();
        });
        ulong one = TestWorld.WithThreads(1, () => Play(false));
        Assert.Equal(one, Play(false));
        Assert.Equal(one, Play(true));
    }
}
