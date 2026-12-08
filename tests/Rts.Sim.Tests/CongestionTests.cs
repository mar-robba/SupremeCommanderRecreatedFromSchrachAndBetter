using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Pathfinding;
using Rts.Sim.Persistence;
using Rts.Sim.Testing;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(E5) Congestion cost: jammed units per sector, detour solves, rebuilt from saved state.</summary>
public class CongestionTests
{
    /// <summary>The movebench two-gap wall (gaps z 126-130 and 150-154 at x 126-130), a probe tank at (90, 112) and,
    /// when <paramref name="jam"/>, 24 tanks standing jammed (a move order, stuck 2 s) in front of the first gap.</summary>
    static (Simulation Sim, UnitHandle Probe, List<UnitHandle> Jam) World(bool jam)
    {
        var db = TestWorld.Db;
        static bool Open(int z) => z > 125 && z < 131 || z > 149 && z < 155;
        var sim = MoveBench.World(db, 1, (x, z) => x >= 126 && x <= 130 && !Open(z) ? 40f : 10f, 0f, 32);
        var w = sim.World;
        int tank = db.Factions.RoleBlueprint("uef", FactionRoles.TankT1);
        var probe = w.SpawnUnit(tank, 0, new Vector2(90, 112), 0f, complete: true); // off the gap's axis: no line of sight to the goal
        var list = new List<UnitHandle>();
        if (jam)
            for (int k = 0; k < 24; k++) // 12 below the gap's line (sector row 7), 12 above it (row 8)
                list.Add(w.SpawnUnit(tank, 0, new Vector2(114 + (k % 4) * 2.5f, (k < 12 ? 116 : 132) + (k % 12 / 4) * 2.5f), 0f, complete: true));
        sim.Step();
        if (jam)
        {
            sim.Step([new IssueOrderCommand(0, list.ToArray(), Order.MoveTo(new Vector2(170, 128)), false)]);
            foreach (var h in list) w.Units.Move[h.Index].StuckTime = 2f; // standing jammed
        }
        return (sim, probe, list);
    }

    static bool ThroughSecondGap(Simulation sim, UnitHandle probe)
    {
        sim.Step([new IssueOrderCommand(0, [probe], Order.MoveTo(new Vector2(170, 128)), false)]);
        for (int t = 0; t < 5 && sim.World.Paths.PathOf(probe.Index).Length == 0; t++) sim.Step();
        var pts = sim.World.Paths.PathOf(probe.Index);
        Assert.True(pts.Length > 0, "the probe got no path");
        foreach (var p in pts) if (p.Y > 146f) return true;
        return false;
    }

    [Fact]
    public void JammedUnitsMakeTheirSectorPacked()
    {
        var (sim, _, _) = World(jam: true);
        var cong = Congestion.Of(sim.World);
        cong.Rebuild(sim.World);
        Assert.True(cong.Active);
        Assert.True(cong.IsPacked(cong.SectorOf(new Vector2(118, 120))));
        Assert.True(cong.IsPacked(cong.SectorOf(new Vector2(118, 134))));
        Assert.False(cong.IsPacked(cong.SectorOf(new Vector2(90, 112))));
    }

    [Fact]
    public void APackedChokeSendsALaterSolveThroughTheSecondGap()
    {
        var free = World(jam: false);
        Assert.False(ThroughSecondGap(free.Sim, free.Probe), "free choke: the straight gap");
        var (sim, probe, _) = World(jam: true);
        Assert.True(ThroughSecondGap(sim, probe), "packed choke: the detour");
        Assert.True(Congestion.Of(sim.World).Reroutes > 0);
    }

    [Fact]
    public void CongestionIsRebuiltFromSavedStateAfterALoad()
    {
        var (sim, probe, jam) = World(jam: true);
        sim.Step([new IssueOrderCommand(0, [probe], Order.MoveTo(new Vector2(170, 128)), false)]);
        for (int t = 0; t < 20; t++) sim.Step();
        var loaded = WorldState.Restore(WorldState.Capture(sim), sim.World.Blueprints, sim.World.Terrain, out _);
        for (int t = 0; t < 30; t++) { sim.Step(); loaded.Step(); }
        Assert.Equal(Congestion.Of(sim.World).PackedSectors, Congestion.Of(loaded.World).PackedSectors);
        Assert.Equal(WorldState.FullHash(sim), WorldState.FullHash(loaded));
    }
}
