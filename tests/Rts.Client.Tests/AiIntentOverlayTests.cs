using Raylib_cs;
using Rts.Client.UI;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(A8) The AI intent overlay: its cards stay inside their band and never overlap, the recent rows shrink before
/// a second column opens, and the card lines say the plan, objective and choices.</summary>
public class AiIntentOverlayTests
{
    private static bool Overlap(Rectangle a, Rectangle b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    [Theory]
    [InlineData(1280, 720, 1f)]
    [InlineData(1920, 1080, 1f)]
    [InlineData(1920, 1080, 1.5f)]
    [InlineData(2560, 1440, 1.25f)]
    [InlineData(1280, 720, 1.5f)]
    public void CardsStayInTheirBandAndNeverOverlap(int w, int h, float s)
    {
        float top = 58 * s, bottom = h * 0.70f;
        for (int n = 1; n <= 16; n++)
        {
            var lay = AiIntentLayout.Compute(w, top, bottom, s, n);
            Assert.True(lay.Shown >= 1 && lay.Shown <= n);
            Assert.InRange(lay.RecentRows, 0, AiIntentView.RecentMax);
            for (int i = 0; i < lay.Shown; i++)
            {
                var r = lay.Cards[i];
                Assert.True(r.X >= 0 && r.X + r.Width <= w, $"{w}x{h} s{s} n{n}: card {i} off screen");
                Assert.True(r.Y >= top - 0.5f && r.Y + r.Height <= bottom + 0.5f || lay.Shown == 1, $"card {i} outside the band");
                for (int j = 0; j < i; j++) Assert.False(Overlap(r, lay.Cards[j]), $"cards {i} and {j} overlap");
            }
        }
    }

    [Fact]
    public void TwoArmiesGetFullCardsAndManyArmiesGetFewerRowsFirst()
    {
        var two = AiIntentLayout.Compute(1280, 58, 504, 1f, 2);
        Assert.Equal(2, two.Shown);
        Assert.Equal(AiIntentView.RecentMax, two.RecentRows);
        Assert.Equal(two.Cards[0].X, two.Cards[1].X); // one column
        var eight = AiIntentLayout.Compute(1280, 58, 504, 1f, 8);
        Assert.Equal(8, eight.Shown);
        Assert.True(eight.RecentRows < AiIntentView.RecentMax);
        var sparse = AiIntentLayout.Compute(1280, 58, 504, 1f, 2, maxRecent: 1);
        Assert.Equal(1, sparse.RecentRows); // no room kept for decisions nobody has
        Assert.True(sparse.Cards[0].Height < two.Cards[0].Height);
    }

    [Fact]
    public void CardLinesSayThePlanTheObjectiveAndTheChoices()
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var v = new AiIntentView
        {
            Army = 1, Phase = AiEcoPhase.Expand, HasMainArmy = true, ArmyState = AiGroupState.Assemble, ArmyMembers = 12,
            Groups = 2, Objective = new System.Numerics.Vector2(100, 140), ObjectiveOwn = 300, ObjectiveRequired = 400,
            ObjectiveTick = 50, LastQueued = 0, LastQueuedRunnerUp = -1,
        };
        v.Recent[0] = "attack g1 Army n=12";
        v.RecentTick[0] = 1230;
        v.RecentManager[0] = AiManager.Military;
        v.RecentCount = 1;
        Assert.Contains(AiIntentText.PhaseLabel(AiEcoPhase.Expand), AiIntentLines.Plan(v));
        Assert.Contains("12 units", AiIntentLines.Plan(v));
        Assert.Contains("300 / 400", AiIntentLines.Objective(v));
        Assert.Equal(0.75f, AiIntentLines.Ratio(v), 3);
        Assert.Contains(db[0].Name, AiIntentLines.Choices(v, db));
        Assert.Equal("02:03 Military: attack g1 Army n=12", AiIntentLines.Recent(v, 0));
        Assert.Equal("Objective: none yet", AiIntentLines.Objective(new AiIntentView()));
        Assert.Equal(0f, AiIntentLines.Ratio(new AiIntentView()));
    }
}
