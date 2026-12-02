using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;
using Rts.Sim.Strategic;
using Rts.Sim.Transport;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The Forged Alliance units of 12b-1 in play: Continental hold and shield, Wailer radar stealth, Brick
/// weapons on land / on the seabed, Megalith production on land and on the seabed.</summary>
public class FaUnitsTests
{
    private static UnitHandle Spawn(Simulation sim, string bp, int army, float x, float z, float heading = 0) =>
        CybranTestWorld.Spawn(sim, bp, army, x, z, heading);

    /// <summary>128 map, land at height 10, a north-south channel x 40..88 (bottom 2 = 4 deep at water level 6).</summary>
    private static Simulation ChannelWorld()
    {
        const int size = 128;
        var heights = new float[(size + 1) * (size + 1)];
        for (int z = 0; z <= size; z++)
        for (int x = 0; x <= size; x++)
            heights[z * (size + 1) + x] = x < 40 ? 10 : x < 56 ? 10 - (x - 40) * 0.5f : x <= 72 ? 2 : x < 88 ? 2 + (x - 72) * 0.5f : 10;
        var terrain = new Map.Terrain(size, size, heights, 6f, [], [new Vector2(20, 20), new Vector2(108, 108)], 1);
        var armies = new[] { new Army { Index = 0, Team = 0, Name = "A0" }, new Army { Index = 1, Team = 1, Name = "A1" } };
        return new Simulation(new SimWorld(TestUtil.Db, terrain, armies, 1, unitCapacity: 512, projectileCapacity: 4096));
    }

    [Fact]
    public void ContinentalCarries28SmallUnitsAndRefusesThe29th()
    {
        var sim = CybranTestWorld.Flat(TestUtil.Db, 128);
        var w = sim.World;
        var cont = Spawn(sim, "uef_t3_transport", 0, 64, 64);
        var tanks = new List<UnitHandle>();
        for (int k = 0; k < 29; k++) tanks.Add(Spawn(sim, "uef_t1_tank", 0, 30 + (k % 10) * 3, 30 + (k / 10) * 3));
        sim.Step();
        Assert.Equal(1, w.BpOf(tanks[0].Index).CargoSize);
        for (int k = 0; k < 28; k++)
        {
            Assert.True(TransportSystem.CanCarry(w, cont.Index, tanks[k].Index), $"tank {k} fits");
            TransportSystem.Board(w, cont.Index, tanks[k].Index);
        }
        Assert.False(TransportSystem.CanCarry(w, cont.Index, tanks[28].Index), "the hold is full at 28 small units");
        // A C-14 takes less than half of that.
        Assert.True(w.BpOf(cont.Index).Cargo!.Capacity > 2 * w.Blueprints["uef_t2_transport"].Cargo!.Capacity);
    }

    [Fact]
    public void ContinentalShieldIsUpAtFlightAltitude()
    {
        var sim = CybranTestWorld.Flat(TestUtil.Db, 128);
        var w = sim.World;
        // pgens enough for the Continental's upkeep (FAF 3810: 400 E/s) at 20 E/s each
        CybranTestWorld.Power(sim, 0, (int)(TestUtil.Db["uef_t3_transport"].Economy.MaintenanceEnergy / 20f) + 2);
        var cont = Spawn(sim, "uef_t3_transport", 0, 64, 64);
        sim.Step([new IssueOrderCommand(0, [cont], Order.MoveTo(new Vector2(64, 100)), false)]);
        CybranTestWorld.Run(sim, 80);
        int i = cont.Index;
        Assert.True(ShieldSystem.IsUp(w, i), "the personal shield is up while flying");
        var sb = w.BpOf(i).Shield!;
        const float ground = 10f; // the flat map's height
        Assert.True(ShieldSystem.CenterOf(w, i, sb).Y > ground + 5f, "the bubble follows the aircraft's altitude");
    }

    [Fact]
    public void WailerIsHiddenFromRadarButNotFromVision()
    {
        var sim = CybranTestWorld.Flat(TestUtil.Db, 256);
        var w = sim.World;
        CybranTestWorld.Power(sim, 1, 3);
        Spawn(sim, "uef_t1_radar", 1, 40, 128);
        var wailer = Spawn(sim, "cybran_t3_heavy_gunship", 0, 120, 128);
        var plain = Spawn(sim, "cybran_t2_gunship", 0, 120, 150);
        CybranTestWorld.Run(sim, 3);
        Assert.True(w.Intel.IsBlip(1, plain.Index), "a T2 gunship in radar range is a blip");
        Assert.False(w.Intel.IsDetected(1, wailer.Index), "the Wailer is radar stealthed");
    }

    [Fact]
    public void BrickFiresItsLaserOnLandAndOnlyTorpedoesOnTheSeabed()
    {
        // On land, next to the channel: the laser fires at a frigate, the torpedo is held (no water under the Brick).
        var sim = ChannelWorld();
        var w = sim.World;
        var brick = Spawn(sim, "cybran_t3_armored_assault_bot", 0, 34, 64);
        var frigate = Spawn(sim, "uef_t1_frigate", 1, 58, 64, heading: MathF.PI);
        sim.Step([new SetFireStateCommand(1, [frigate], FireState.HoldFire)]);
        bool laser = false, torpedo = false;
        for (int t = 0; t < 60; t++)
        {
            sim.Step();
            var ws = w.Units.WeaponsOf(brick.Index);
            laser |= ws[0].Cooldown > 0;
            torpedo |= ws[1].Cooldown > 0 || !ws[1].Target.IsNone;
        }
        Assert.False(Naval.Submarines.IsOnSeabed(w, brick.Index));
        Assert.True(laser, "the pulse laser fires from land");
        Assert.False(torpedo, "torpedoes are held on dry ground");

        // On the channel bottom: torpedoes only.
        sim = ChannelWorld();
        w = sim.World;
        brick = Spawn(sim, "cybran_t3_armored_assault_bot", 0, 64, 64);
        frigate = Spawn(sim, "uef_t1_frigate", 1, 64, 80, heading: -MathF.PI / 2);
        sim.Step([new SetFireStateCommand(1, [frigate], FireState.HoldFire)]);
        laser = torpedo = false;
        for (int t = 0; t < 60; t++)
        {
            sim.Step();
            var ws = w.Units.WeaponsOf(brick.Index);
            laser |= ws[0].Cooldown > 0 || !ws[0].Target.IsNone;
            torpedo |= ws[1].Cooldown > 0;
        }
        Assert.True(Naval.Submarines.IsOnSeabed(w, brick.Index), "the Brick walks on the seabed");
        Assert.True(torpedo, "torpedoes fire from the seabed");
        Assert.False(laser, "the laser is silent under water");
    }

    private static int CompleteUnits(SimWorld w, int army, int bp)
    {
        int n = 0;
        foreach (int j in w.Units.AliveList)
            if (w.Units.Army[j] == army && w.Units.Bp[j] == bp && w.Units.IsComplete(j)) n++;
        return n;
    }

    [Fact]
    public void MegalithBuildsLandUnitsAshoreAndHoldsThemOnTheSeabed()
    {
        var sim = ChannelWorld();
        var w = sim.World;
        Spawn(sim, "cybran_commander", 0, 20, 100); // storage + some income
        var meg = Spawn(sim, "cybran_x_megalith", 0, 64, 64); // channel bottom
        int tank = w.Blueprints.Factions.RoleBlueprint("cybran", FactionRoles.TankT1);
        Assert.Equal(MotionLayer.Land, w.Blueprints[tank].Movement.Layer);
        Assert.Contains(tank, w.BpOf(meg.Index).BuildIndices); // BuildListFrom: the T3 land factory's list
        sim.Step([new FactoryEnqueueCommand(0, [meg], tank, 1)]);
        var eco = w.Armies[0].Eco;
        Assert.True(eco.MassMax >= w.Blueprints[tank].Economy.BuildCostMass);
        eco.Mass = eco.MassMax; // full storage: on land the tank would be done in ~3 s (BuildRate 90)
        eco.Energy = eco.EnergyMax;
        CybranTestWorld.Run(sim, 80);
        Assert.True(Naval.Submarines.IsOnSeabed(w, meg.Index));
        var cur = w.Units.Factory[meg.Index].Current;
        Assert.False(cur.IsNone, "the tank was started");
        Assert.False(w.Units.IsComplete(cur.Index), "a land unit is not finished on the seabed");
        Assert.Equal(0, CompleteUnits(w, 0, tank));

        // Ashore (x < 40 is dry land): production goes on and the tank comes out.
        w.Units.Pos[meg.Index] = new Vector2(24, 64);
        eco.Mass = eco.MassMax;
        eco.Energy = eco.EnergyMax;
        Assert.False(Naval.Submarines.IsOnSeabed(w, meg.Index));
        for (int t = 0; t < 300 && CompleteUnits(w, 0, tank) == 0; t++) sim.Step();
        Assert.Equal(1, CompleteUnits(w, 0, tank));
        Assert.True(w.Units.Factory[meg.Index].Current.IsNone);
    }
}
