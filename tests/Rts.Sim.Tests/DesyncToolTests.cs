using Rts.Sim.Core;
using Rts.Sim.Persistence;

namespace Rts.Sim.Tests;

/// <summary>(E12) The desync tools: per-system sub-hashes (<see cref="StateHashParts"/>) and the field diff of two
/// state dumps (<see cref="StateDiff"/>, what <c>Rts.Bench -- desync a b</c> prints).</summary>
public class DesyncToolTests
{
    private static Simulation Copy(Simulation sim) =>
        SaveGame.Decode(SaveGame.Encode(SaveGame.Capture(sim, new GameInfo(), null, "dump")), TestUtil.Db).Sim;

    private static Simulation Played(int ticks)
    {
        var sim = PersistenceTestUtil.NewRich();
        PersistenceTestUtil.RunTo(sim, ticks);
        return sim;
    }

    [Fact]
    [Trait("Category", "slow")] // (A7) >= 1 s: not in check.py fast
    public void TwoDumpsOfOneTickAreIdentical()
    {
        var sim = Played(300);
        var a = Copy(sim);
        var b = Copy(sim);
        var r = StateDiff.Compare(a, b);
        Assert.True(r.Identical, string.Join("\n", r.Lines));
        // The sub-hashes only see saved state: the live world and a loaded copy agree part by part.
        Assert.Equal(StateHashParts.Compute(sim), StateHashParts.Compute(a));
        Assert.Equal(StateHashParts.Compute(a), StateHashParts.Compute(b));
        Assert.Equal(StateHashParts.Names.Length, StateHashParts.Compute(a).Length);
    }

    [Fact]
    [Trait("Category", "slow")] // (A7) >= 1 s: not in check.py fast
    public void OneChangedFieldIsNamedBySystemAndPath()
    {
        var sim = Played(120);
        var a = Copy(sim);
        var b = Copy(sim);
        var props = b.World.Props.AliveList;
        int p = props[props.Length - 1];
        b.World.Props.Mass[p] += 1f;
        Assert.Equal("props", StateHashParts.Differing(StateHashParts.Compute(a), StateHashParts.Compute(b)));
        var r = StateDiff.Compare(a, b);
        Assert.Equal(1, r.Differences);
        Assert.Contains(r.Lines, l => l.Contains($"Props.Mass[{p}]"));

        int u = b.World.Units.AliveList[0];
        b.World.Units.Pos[u].X += 0.25f;
        Assert.Equal("units, props", StateHashParts.Differing(StateHashParts.Compute(a), StateHashParts.Compute(b)));
        r = StateDiff.Compare(a, b);
        Assert.Equal(2, r.Differences);
        Assert.Contains(r.Lines, l => l.Contains($"Units.Pos[{u}]"));
    }
}
