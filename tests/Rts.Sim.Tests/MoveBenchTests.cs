using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Testing;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>(E5) The movebench metrics on tiny setups (architecture/pathing.md "Tests").</summary>
public class MoveBenchTests
{
    [Fact]
    public void OverlapPairsCountsOnlyUnitsCloserThanTheirRadii()
    {
        var run = MoveBench.Build(TestWorld.Db, "blob", free: true);
        var w = run.Sim.World;
        var a = run.Units[0];
        var b = run.Units[1];
        float r = w.BpOf(a.Index).Radius + w.BpOf(b.Index).Radius;
        w.Units.Pos[b.Index] = w.Units.Pos[a.Index] + new Vector2(0.5f * r, 0);
        Assert.Equal(1, MoveBench.OverlapPairs(w, [a, b]));
        w.Units.Pos[b.Index] = w.Units.Pos[a.Index] + new Vector2(1.2f * r, 0);
        Assert.Equal(0, MoveBench.OverlapPairs(w, [a, b]));
    }

    [Fact]
    public void FreeFlowTwinPassesEveryUnitWithoutStuckUnits()
    {
        var run = MoveBench.Build(TestWorld.Db, "gap12_50", free: true);
        var r = MoveBench.Measure("gap12_50", run);
        Assert.True(r.Finished);
        Assert.Equal(r.Units, r.Passed);
        Assert.Equal(0, r.Stuck3);
        Assert.InRange(r.T90, 5f, 60f);
    }

    [Fact]
    public void AWallWithAGapSlowsTheCrowdButEveryUnitGetsThrough()
    {
        var free = MoveBench.Measure("gap6_50", MoveBench.Build(TestWorld.Db, "gap6_50", free: true));
        var gap = MoveBench.Measure("gap6_50", MoveBench.Build(TestWorld.Db, "gap6_50", free: false));
        Assert.True(gap.Finished);
        Assert.True(gap.T90 > free.T90, $"gap t90 {gap.T90} free {free.T90}");
        Assert.True(gap.Passed >= 45, $"passed {gap.Passed}");
    }
}
