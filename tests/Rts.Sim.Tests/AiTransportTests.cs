using Rts.Sim.Map;
using Rts.Sim.Persistence;
using Rts.Sim.World;
using static Rts.Sim.Tests.AiNavyTests;

namespace Rts.Sim.Tests;

/// <summary>Skirmish AI drops (AiTransport): on an island map the land army is ferried to the enemy island, and a
/// save in the middle of the drops continues identically.</summary>
public class AiTransportTests
{
    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void IslandAiDropsLandUnitsOnEnemyIsland()
    {
        var sim = NewGame(MapPreset.Archipelago, 1);
        RunTo(sim, 9 * 60 * SimWorld.TicksPerSecond);
        int drops = 0, landed = 0;
        for (int a = 0; a < 2; a++)
        {
            var b = Brain(sim, a);
            Assert.True(b.Transport.Island, $"army {a}: not in island mode");
            Assert.True(b.Transport.TransportsOrdered > 0, $"army {a}: no transport ordered");
            drops += b.Stats.Drops;
            landed += b.Transport.UnitsLanded;
        }
        Assert.True(drops > 0 && landed > 0, $"no drop (drops {drops}, landed {landed})");
    }

    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void DropGameContinuesIdenticallyAfterSaveLoad()
    {
        var tw = TestWorld.Of(NewGame(MapPreset.Archipelago, 1));
        const int saveAt = 6 * 60 * SimWorld.TicksPerSecond + 300, endAt = 8 * 60 * SimWorld.TicksPerSecond;
        tw.RunTo(saveAt).ContinueBoth(tw.SaveAndLoad(), endAt - saveAt, every: 300); // hash every 300 ticks, bytes at the end
    }
}
