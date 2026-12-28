using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(Track C, G6) A weapon that rides another's mount (WeaponBlueprint.RidesWeapon): it points where that mount points and
/// fires only when this is at its own target; an idle mount serves the rider's target.</summary>
public class RidingWeaponTests
{
    private const float Deg = MathF.PI / 180, Tolerance = 3 * Deg;

    private static UnitBlueprint Unit(string id, params WeaponBlueprint[] guns) => new()
    {
        Id = id, Name = id, Tech = 1, Categories = ["Mobile", "Land", "DirectFire", "Tech1"],
        MaxHealth = 1e6f, Radius = 0.5f, FootprintX = 1, FootprintZ = 1,
        Economy = new EconomyBlueprint { BuildCostMass = 1, BuildCostEnergy = 1, BuildTime = 1 },
        Movement = new MovementBlueprint { Layer = MotionLayer.Land, MaxSpeed = 2, Acceleration = 2, TurnRate = 90 },
        Intel = new IntelBlueprint { VisionRadius = 30 },
        Weapons = guns,
        Hitboxes = [new HitboxBlueprint { Size = Vector3.One, Offset = new Vector3(0, 0.5f, 0) }],
        Visual = new VisualBlueprint { Size = Vector3.One, Icon = "land_direct" },
    };

    /// <summary><paramref name="arc"/> under 180 = a turret of ± that, the hull aims for the rest.</summary>
    private static WeaponBlueprint Gun(int rides = -1, float arc = 180, float range = 20, float min = 0) => new()
    {
        Name = "gun", Range = range, MinRange = min, Damage = 1, RateOfFire = 2, MuzzleVelocity = 40, TurretTurnRate = 90, FiringTolerance = 3,
        TargetLayers = ["Land"], Muzzles = [new Vector3(0, 0.6f, 0.5f)], RidesWeapon = rides, HullAimed = arc < 180, YawMin = -arc, YawMax = arc,
    };

    private static (Simulation Sim, UnitHandle Me, UnitHandle[] Foes) Setup(UnitBlueprint gunner, params Vector2[] offsets)
    {
        var foe = Unit("rider_foe", Gun());
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir, extra: [gunner, foe]);
        const int size = 64;
        var mid = new Vector2(32, 32);
        var heights = new float[(size + 1) * (size + 1)];
        Array.Fill(heights, 10);
        var terrain = new Terrain(size, size, heights, 0f, [], [mid, mid + offsets[0]], 1);
        var world = new SimWorld(db, terrain, [new Army { Index = 0, Team = 0 }, new Army { Index = 1, Team = 1 }], 7, unitCapacity: 16, projectileCapacity: 256);
        var sim = new Simulation(world);
        var me = world.SpawnUnit(db.IndexOf(gunner.Id), 0, mid, 0);
        var them = offsets.Select(o => world.SpawnUnit(db.IndexOf(foe.Id), 1, mid + o, 0)).ToArray();
        sim.Step([new SetFireStateCommand(1, them, FireState.HoldFire)]);
        return (sim, me, them);
    }

    private static float Heading(Simulation sim, UnitHandle me, int k) => sim.World.Units.Weapons[me.Index * UnitStore.MaxWeapons + k].TurretHeading;

    /// <summary>Steps once and returns the weapons that fired.</summary>
    private static List<int> Step(Simulation sim, HashSet<int> seen)
    {
        sim.Step([]);
        var p = sim.World.Projectiles;
        var fired = new List<int>();
        for (int n = 0; n < p.AliveCount; n++)
        {
            int i = p.AliveList[n];
            if (p.Army[i] == 0 && seen.Add(p.Id[i])) fired.Add(p.WeaponIndex[i]);
        }
        return fired;
    }

    private static float Off(Simulation sim, UnitHandle me, int k, UnitHandle at) =>
        MathF.Abs(DMath.AngleDiff(Heading(sim, me, k), DMath.HeadingOf(sim.World.Units.Pos[at.Index] - sim.World.Units.Pos[me.Index])));

    /// <summary>Both weapons at one target behind: the rider shoots only when the mount has come round, and both do in the end. The
    /// mount may be the later number.</summary>
    [Theory]
    [InlineData(0, 180)]
    [InlineData(1, 180)]
    [InlineData(0, 20)]
    public void TheRiderWaitsForTheMount(int mount, float arc)
    {
        var guns = mount == 0 ? new[] { Gun(arc: arc), Gun(0, arc) } : [Gun(1, arc), Gun(arc: arc)];
        var (sim, me, foes) = Setup(Unit("rider_gun", guns), new Vector2(-10, 0.1f));
        var seen = new HashSet<int>();
        var shots = new int[2];
        for (int t = 0; t < 60; t++)
        {
            foreach (int k in Step(sim, seen))
            {
                Assert.True(Off(sim, me, k, foes[0]) <= Tolerance, $"t{t} w{k} off {Off(sim, me, k, foes[0]) / Deg}");
                shots[k]++;
            }
            Assert.Equal(Heading(sim, me, mount), Heading(sim, me, 1 - mount));
            if (t < 5) Assert.Equal([0, 0], shots);
        }
        Assert.True(shots[0] > 0 && shots[1] > 0);
    }

    /// <summary>The mount has a target of its own that the rider cannot reach, and the other way round: the rider is silent while the
    /// mount points elsewhere; once the mount's target is gone, the mount turns to the rider's.</summary>
    [Fact]
    public void TwoTargetsTheMountServesItsOwnThenTheRiders()
    {
        var (sim, me, foes) = Setup(Unit("rider_gun", Gun(range: 8), Gun(0, min: 10)), new Vector2(6, 0), new Vector2(0, 15));
        var seen = new HashSet<int>();
        int mine = 0;
        for (int t = 0; t < 40; t++)
        {
            foreach (int k in Step(sim, seen)) { Assert.Equal(0, k); mine++; }
            Assert.True(Off(sim, me, 0, foes[0]) <= Tolerance);
        }
        Assert.True(mine > 0);
        sim.World.KillUnit(foes[0].Index, UnitHandle.None);
        int riders = 0;
        for (int t = 0; t < 40; t++)
            foreach (int k in Step(sim, seen))
            {
                Assert.Equal(1, k);
                Assert.True(Off(sim, me, 1, foes[1]) <= Tolerance);
                riders++;
            }
        Assert.True(riders > 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void SaveHalfWayAndThreadCountsGiveTheSameGame(int threads)
    {
        ulong Play(bool reload) => TestWorld.WithThreads(threads, () =>
        {
            // only the rider can reach it: the idle mount and the hull come round for it
            var (sim, me, foes) = Setup(Unit("rider_gun", Gun(arc: 20, range: 5), Gun(0, arc: 20)), new Vector2(-10, 0.1f));
            var seen = new HashSet<int>();
            for (int t = 0; t < 8; t++) Assert.Empty(Step(sim, seen));
            Assert.True(Off(sim, me, 1, foes[0]) > 3 * Tolerance); // still on its way
            if (reload) sim = WorldState.Restore(WorldState.Capture(sim), sim.World.Blueprints, sim.World.Terrain);
            int shots = 0;
            for (int t = 0; t < 40; t++) shots += Step(sim, seen).Count;
            Assert.True(shots > 0);
            return sim.StateHash();
        });
        ulong one = TestWorld.WithThreads(1, () => Play(false));
        Assert.Equal(one, Play(false));
        Assert.Equal(one, Play(true));
    }
}
