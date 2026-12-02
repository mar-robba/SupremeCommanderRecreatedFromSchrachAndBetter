using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Systems;

namespace Rts.Sim.Tests;

/// <summary>(E8) Aircraft flight: bomber runs, fighter passes, gunship hover at a standoff ring, air groups.</summary>
public class AirFlightTests
{
    private static Vector2 Pos(Simulation sim, UnitHandle h) => sim.World.Units.Pos[h.Index];
    private static byte Phase(Simulation sim, UnitHandle h) => sim.World.Units.Move[h.Index].AirPhase;

    [Fact]
    public void FlightRolesAreDerivedFromCategoriesAndWeapons()
    {
        var db = TestUtil.Db;
        Assert.Equal(AirRole.Fighter, db["uef_t1_interceptor"].FlightRole);
        Assert.Equal(AirRole.Fighter, db["cybran_t1_air_scout"].FlightRole);
        Assert.Equal(AirRole.Bomber, db["uef_t1_bomber"].FlightRole);
        Assert.Equal(AirRole.Bomber, db["uef_t2_fighter_bomber"].FlightRole);
        Assert.Equal(AirRole.Bomber, db["cybran_t2_torpedo_bomber"].FlightRole);
        Assert.Equal(AirRole.Gunship, db["cybran_t2_gunship"].FlightRole);
        Assert.Equal(AirRole.Gunship, db["cybran_x_soul_ripper"].FlightRole);
        Assert.Equal(AirRole.Transport, db["uef_t1_transport"].FlightRole);
        Assert.Equal(AirRole.None, db["uef_t1_tank"].FlightRole);
        Assert.True(MovementSystem.BomberRunLength(db["uef_t1_bomber"].Movement) > 2f * MovementSystem.MinTurnRadius(db["uef_t1_bomber"].Movement));
    }

    [Fact]
    public void BomberFliesSeparateRunsOnAStructureAndHits()
    {
        var sim = CombatWorld.Flat(256);
        var target = CombatWorld.Spawn(sim, "cybran_t3_power_generator", 1, 140, 128); // survives several runs
        var bomber = CombatWorld.Spawn(sim, "uef_t1_bomber", 0, 60, 128);
        sim.Step([new IssueOrderCommand(0, [bomber], Order.AttackUnit(target), false)]);
        float run = MovementSystem.BomberRunLength(TestUtil.Db["uef_t1_bomber"].Movement);
        var hitTicks = new List<int>();
        int turns = 0;
        float hp = CombatWorld.Health(sim, target), farSinceHit = 0;
        byte last = Phase(sim, bomber);
        for (int t = 0; t < 900; t++)
        {
            sim.Step();
            byte ph = Phase(sim, bomber);
            if (ph == MovementSystem.AirTurnBack && last != ph) turns++;
            last = ph;
            farSinceHit = MathF.Max(farSinceHit, Vector2.Distance(Pos(sim, bomber), Pos(sim, target)));
            float h = CombatWorld.Health(sim, target);
            if (h < hp - 1f && (hitTicks.Count == 0 || farSinceHit > 0.8f * run)) { hitTicks.Add(t); farSinceHit = 0; }
            hp = h;
        }
        Assert.True(turns >= 2, $"bomber should turn back after its runs (turns {turns}, hp {hp}, phase {last}, at {Vector2.Distance(Pos(sim, bomber), Pos(sim, target)):F1})");
        Assert.True(hitTicks.Count >= 2, $"bomber should hit on at least two separate runs (hits at {string.Join(",", hitTicks)})");
    }

    [Fact]
    public void GunshipCirclesItsTargetInsideTheStandoffRing()
    {
        var sim = CombatWorld.Flat(256);
        var target = CombatWorld.Spawn(sim, "uef_t1_power_generator", 1, 128, 128);
        sim.World.Units.Health[target.Index] = 1e5f;
        var gun = CombatWorld.Spawn(sim, "cybran_t2_gunship", 0, 90, 128);
        sim.Step([new IssueOrderCommand(0, [gun], Order.AttackUnit(target), false)]);
        float rs = MovementSystem.GunshipStandoff(TestUtil.Db["cybran_t2_gunship"]);
        int k = 0;
        for (; k < 400 && Phase(sim, gun) != MovementSystem.AirCircling; k++) sim.Step();
        Assert.Equal(MovementSystem.AirCircling, Phase(sim, gun));
        float hp0 = CombatWorld.Health(sim, target), swept = 0;
        var c = Pos(sim, target);
        float lastAng = MathF.Atan2(Pos(sim, gun).Y - c.Y, Pos(sim, gun).X - c.X);
        for (int t = 0; t < 200; t++)
        {
            sim.Step();
            var rel = Pos(sim, gun) - c;
            float d = rel.Length();
            Assert.True(MathF.Abs(d - rs) <= 0.3f * rs, $"tick {t}: gunship {d:F1} from target, ring {rs:F1}");
            float ang = MathF.Atan2(rel.Y, rel.X), da = ang - lastAng;
            if (da > MathF.PI) da -= 2 * MathF.PI;
            if (da < -MathF.PI) da += 2 * MathF.PI;
            swept += MathF.Abs(da);
            lastAng = ang;
        }
        Assert.True(swept > MathF.PI, $"gunship should circle its target (swept {swept:F2} rad in 20 s)");
        Assert.True(CombatWorld.Health(sim, target) < hp0, "gunship should fire while circling");
    }

    [Fact]
    public void FighterGroupsExchangePasses()
    {
        var sim = CombatWorld.Flat(256);
        var a = new UnitHandle[3];
        var b = new UnitHandle[3];
        for (int k = 0; k < 3; k++)
        {
            a[k] = CombatWorld.Spawn(sim, "uef_t1_interceptor", 0, 60, 116 + 12 * k);
            b[k] = CombatWorld.Spawn(sim, "cybran_t1_interceptor", 1, 196, 116 + 12 * k);
            sim.World.Units.Health[a[k].Index] = 1e5f; // survive several passes
            sim.World.Units.Health[b[k].Index] = 1e5f;
        }
        sim.Step([new IssueOrderCommand(0, a, Order.AttackUnit(b[1]), false), new IssueOrderCommand(1, b, Order.AttackUnit(a[1]), false)]);
        int passesA = 0, passesB = 0;
        var lastA = new byte[3];
        var lastB = new byte[3];
        for (int t = 0; t < 600; t++)
        {
            sim.Step();
            for (int k = 0; k < 3; k++)
            {
                byte pa = Phase(sim, a[k]), pb = Phase(sim, b[k]);
                if (pa == MovementSystem.AirOvershoot && lastA[k] != pa) passesA++;
                if (pb == MovementSystem.AirOvershoot && lastB[k] != pb) passesB++;
                lastA[k] = pa;
                lastB[k] = pb;
            }
        }
        Assert.True(passesA >= 6 && passesB >= 6, $"both groups should fly repeated passes (UEF {passesA}, Cybran {passesB})");
        Assert.True(CombatWorld.Health(sim, a[1]) < 1e5f && CombatWorld.Health(sim, b[1]) < 1e5f, "both sides should hit");
    }

    [Fact]
    public void AirGroupArrivesTogether()
    {
        var sim = CombatWorld.Flat(256);
        var units = new[]
        {
            CombatWorld.Spawn(sim, "uef_t1_bomber", 0, 40, 128),
            CombatWorld.Spawn(sim, "uef_t1_interceptor", 0, 40, 116),
            CombatWorld.Spawn(sim, "uef_t1_interceptor", 0, 40, 140),
        };
        sim.Step([new IssueOrderCommand(0, units, Order.MoveTo(new Vector2(210, 128)), false)]);
        int gid = sim.World.Units.Move[units[0].Index].GroupId;
        Assert.NotEqual(0, gid);
        Assert.All(units, h => Assert.Equal(gid, sim.World.Units.Move[h.Index].GroupId));
        var arrived = new int[3];
        for (int t = 1; t <= 400 && arrived.Min() == 0; t++)
        {
            sim.Step();
            for (int k = 0; k < 3; k++)
                if (arrived[k] == 0 && !sim.World.Units.Move[units[k].Index].HasGoal) arrived[k] = t;
        }
        Assert.True(arrived.Min() > 0, "all should arrive");
        Assert.True(arrived.Max() - arrived.Min() <= 20, $"the group should arrive together (ticks {string.Join(",", arrived)})");
    }

    [Fact]
    public void FightersFlyAboveBombersAboveGunships()
    {
        var sim = CombatWorld.Flat(256);
        var f = CombatWorld.Spawn(sim, "uef_t1_interceptor", 0, 60, 128);
        var b = CombatWorld.Spawn(sim, "uef_t1_bomber", 0, 60, 100);
        var g = CombatWorld.Spawn(sim, "uef_t2_gunship", 0, 60, 156);
        TestUtil.Run(sim, 150);
        var el = sim.World.Units.Elevation;
        Assert.True(el[f.Index] > el[b.Index] && el[b.Index] > el[g.Index], $"fighter {el[f.Index]:F1}, bomber {el[b.Index]:F1}, gunship {el[g.Index]:F1}");
    }
}
