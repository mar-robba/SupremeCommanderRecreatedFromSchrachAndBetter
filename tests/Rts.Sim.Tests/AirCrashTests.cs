using System.Numerics;
using Rts.Sim.Combat;
using Rts.Sim.Core;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>
/// (M3) Air crashes (Combat/AirCrash): a killed aircraft falls along its velocity under gravity; its DeathImpact
/// (Soul Ripper: 5000 within 8, FAF 3810 URA0401) hurts what it lands on, not what was under it when it died, and its
/// wreck lands there. The dead unit takes no orders; the snapshot carries the falling body.
/// </summary>
public class AirCrashTests
{
    private const string Bomber = "cybran_x_soul_ripper";
    private const string Tank = "uef_t1_tank";

    private static (Simulation sim, UnitHandle plane, Vector2 deathAt, Vector3 impact, int ticks) Setup(float speed)
    {
        var sim = TestUtil.NewSkirmish(seed: 42, mapSize: 256);
        var w = sim.World;
        TestUtil.ClearMapProps(w);
        var c = new Vector2(w.Terrain.Width, w.Terrain.Height) * 0.5f;
        foreach (var a in w.Armies)
            Assert.True(Vector2.Distance(w.Units.Pos[a.Commander.Index], c) > 60, "start commander too close to the test area");
        var plane = TestUtil.Spawn(sim, Bomber, 0, c);
        int i = plane.Index;
        w.Units.Elevation[i] = w.Terrain.GetSurfaceHeight(c) + 20f;
        w.Units.Heading[i] = 0;
        w.Units.Move[i].Velocity = new Vector2(speed, 0);
        int ticks = AirCrash.FallTicks(w.Terrain, new Vector3(c.X, w.Units.Elevation[i], c.Y), new Vector3(speed, 0, 0), AirCrash.MaxFallTicks, out var impact);
        return (sim, plane, c, impact, ticks);
    }

    [Fact]
    public void CrashDamagesTheImpactPointNotTheDeathPoint()
    {
        var (sim, plane, deathAt, impact, ticks) = Setup(speed: 30f);
        var w = sim.World;
        var impactXZ = new Vector2(impact.X, impact.Z);
        Assert.True(Vector2.Distance(impactXZ, deathAt) > 16f, $"the crash drifted only {Vector2.Distance(impactXZ, deathAt)}");
        var under = TestUtil.Spawn(sim, Tank, 1, deathAt);
        var hit = TestUtil.Spawn(sim, Tank, 1, impactXZ);
        float full = w.Units.Health[under.Index];
        w.KillUnit(plane.Index, UnitHandle.None);
        Assert.False(w.Units.IsActive(plane));
        Assert.Single(AirCrashState.Of(w).Falling);
        Assert.DoesNotContain(w.Props.AliveList.ToArray(), p => w.Props.Kind[p] == PropKind.Wreck); // no wreck at the death point
        for (int t = 0; t < ticks + 2; t++) sim.Step();
        Assert.Empty(AirCrashState.Of(w).Falling);
        Assert.False(w.Units.IsActive(hit), "the tank under the impact survived");
        Assert.True(w.Units.IsActive(under));
        Assert.Equal(full, w.Units.Health[under.Index]);
        // the wreck lies at the impact point
        var wrecks = w.Props.AliveList.ToArray().Where(p => w.Props.Kind[p] == PropKind.Wreck && w.Props.BlueprintIndex[p] == TestUtil.Db.IndexOf(Bomber)).ToArray();
        Assert.Single(wrecks);
        Assert.True(Vector2.Distance(w.Props.Pos[wrecks[0]], impactXZ) < 0.01f);
    }

    [Fact]
    public void FallingBodyTakesNoOrdersAndShowsInTheSnapshot()
    {
        var (sim, plane, _, _, ticks) = Setup(speed: 10f);
        var w = sim.World;
        w.KillUnit(plane.Index, UnitHandle.None);
        float y0 = AirCrashState.Of(w).Falling[0].Pos.Y;
        sim.Step([new IssueOrderCommand(0, [plane], Order.MoveTo(new Vector2(20, 20)), false)]);
        Assert.False(w.Units.IsActive(plane));
        var body = AirCrashState.Of(w).Falling[0];
        Assert.True(body.Pos.Y < y0, "the body does not fall");
        Assert.True(body.Vel.X > 0 && body.Vel.X < 10f, "the body does not keep (and lose) its speed");
        var snap = new SimSnapshot();
        SnapshotWriter.Write(w, snap, -1);
        Assert.Equal(1, snap.CrashCount);
        Assert.Equal(plane.Index, snap.Crashes[0].Index);
        Assert.Equal(plane.Generation, snap.Crashes[0].Gen);
        Assert.Equal(body.Pos, snap.Crashes[0].Pos);
        // the client's path (FallTicks from the snapshot state) ends on the sim's impact tick
        int left = AirCrash.FallTicks(w.Terrain, snap.Crashes[0].Pos, snap.Crashes[0].Vel, AirCrash.MaxFallTicks, out _);
        for (int t = 0; t < left - 1; t++) sim.Step();
        Assert.Single(AirCrashState.Of(w).Falling);
        sim.Step();
        Assert.Empty(AirCrashState.Of(w).Falling);
        Assert.True(left + 1 == ticks, $"{left} + 1 != {ticks}");
    }
}
