using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M5) Overkill avoidance (Combat/Overkill): AvoidOverkill weapons do not all fire at a target one shot kills.</summary>
public class OverkillTests
{
    private static int Incoming(SimWorld w, UnitHandle target)
    {
        var p = w.Projectiles;
        int n = 0;
        for (int k = 0; k < p.AliveCount; k++) if (p.Alive[p.AliveList[k]] && p.Target[p.AliveList[k]] == target) n++;
        return n;
    }

    private static (TestWorld tw, UnitHandle[] arty, UnitHandle victim) Battery()
    {
        var tw = TestWorld.Flat(128);
        var arty = tw.Spawn("uef:artillery_t1", 6, new Vector2(40, 64));
        var victim = tw.Unit("cybran:engineer_t1", new Vector2(54, 64), 1, MathF.PI); // inside the battery's vision (18)
        Assert.True(tw.W.BpOf(arty[0].Index).Weapons[0].AvoidOverkill);
        tw.W.Units.Health[victim.Index] = 1;
        return (tw, arty, victim);
    }

    [Fact]
    public void SixArtilleryDoNotAllFireAtAOneHpUnit()
    {
        var (tw, _, victim) = Battery();
        int most = 0; // a high-arc shell flies ~9 s and may miss (Spread): the next one waits for it to land
        for (int t = 0; t < 600 && tw.IsAlive(victim); t++)
        {
            tw.Run(1);
            most = Math.Max(most, Incoming(tw.W, victim));
        }
        Assert.Equal(1, most); // one shell at a time, never a volley of six
        Assert.False(tw.IsAlive(victim));
        tw.AssertFired(Testing.CoverageEvent.OverkillAvoided);
    }

    [Fact]
    public void AnAttackOrderStillFiresEveryGun()
    {
        var (tw, arty, victim) = Battery();
        tw.Run(1, new IssueOrderCommand(0, arty, Order.AttackUnit(victim), false));
        int most = 0;
        for (int t = 0; t < 120 && tw.IsAlive(victim); t++)
        {
            tw.Run(1);
            most = Math.Max(most, Incoming(tw.W, victim));
        }
        Assert.True(most > 1, $"forced targets ignore overkill avoidance (most {most})");
    }

    [Fact]
    public void IncomingIsRebuiltAfterALoad()
    {
        var (tw, _, victim) = Battery();
        tw.W.Units.Health[victim.Index] = 1e5f; // survives: shells stay in flight across the save
        tw.Run(15);
        Assert.True(Incoming(tw.W, victim) > 0);
        tw.AssertSaveRoundTrip(40, every: 5);
    }
}
