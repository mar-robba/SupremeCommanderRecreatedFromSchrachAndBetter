using Rts.Sim.Core;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>Save/load in the middle of an AI-vs-AI fight (armies assembled and attacking, focus fire, raids,
/// reinforcements): the loaded game continues exactly like the uninterrupted one.</summary>
public class AiSaveLoadTests
{
    [Fact]
    [Trait("Category", "slow")] // (A4) >= 1 s: not in check.py fast
    public void AiBattleContinuesIdenticallyAfterSaveLoad()
    {
        var tw = TestWorld.Skirmish(new SkirmishSettings { Seed = 4, MapSize = 256, Players = 2, AiPlayers = [true, true] })
            .Ai(0, AiDifficulty.Hard).Ai(1, AiDifficulty.Normal);
        const int saveAt = 5 * 60 * SimWorld.TicksPerSecond, endAt = 7 * 60 * SimWorld.TicksPerSecond;
        // StateHash every 300 ticks after the save, the serialized state at the end.
        tw.RunTo(saveAt).ContinueBoth(tw.SaveAndLoad(), endAt - saveAt, every: 300);
    }
}
