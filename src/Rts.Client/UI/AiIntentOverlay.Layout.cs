using Raylib_cs;
using Rts.Sim.AI;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>(A8) Where the intent overlay's cards go: one card per AI army, stacked down the right edge under the top
/// bar, as many recent-decision rows as fit (5 down to 0), a second column when one is not enough. Pure (no raylib
/// calls; tested in <c>AiIntentOverlayTests</c>).</summary>
public readonly record struct AiIntentLayout(Rectangle[] Cards, int Shown, int RecentRows, float LineH, float TitleH, float Pad)
{
    /// <summary>Rows every card has besides the recent decisions: plan, objective, economy, latest choices.</summary>
    public const int FixedRows = 4;

    private static float Px(float v, float s) => MathF.Round(v * s);
    private static float Font(float v, float s) => Math.Max(9, (int)MathF.Round(v * s));

    /// <summary>Card height for <paramref name="recent"/> decision rows at UI scale <paramref name="s"/>.</summary>
    public static float CardHeight(int recent, float s) =>
        Px(5, s) + Font(11, s) + Px(4, s) + (FixedRows + recent) * (Font(12, s) + Px(4, s)) + Px(6, s);

    /// <summary>Cards for <paramref name="cards"/> armies inside the band [<paramref name="top"/>, <paramref name="bottom"/>)
    /// of a <paramref name="screenW"/>-wide screen, with at most <paramref name="maxRecent"/> decision rows (the most any
    /// army has). <see cref="Shown"/> &lt; cards when not even two columns of bare cards fit (the rest are left out).</summary>
    public static AiIntentLayout Compute(int screenW, float top, float bottom, float s, int cards, int maxRecent = AiIntentView.RecentMax)
    {
        float gap = Px(6, s), margin = Px(8, s);
        float w = MathF.Min(Px(430, s), screenW * 0.42f);
        float avail = MathF.Max(0, bottom - top);
        int cols = 1, recent = 0;
        bool fit = false;
        for (cols = 1; cols <= 2 && !fit; cols++)
        {
            int perCol = (cards + cols - 1) / cols;
            for (recent = Math.Clamp(maxRecent, 0, AiIntentView.RecentMax); recent >= 0; recent--)
                if (perCol * CardHeight(recent, s) + (perCol - 1) * gap <= avail) { fit = true; break; }
        }
        cols--;
        if (!fit) recent = 0;
        float h = CardHeight(recent, s);
        int rowsPerCol = Math.Max(1, (int)((avail + gap) / (h + gap)));
        int perColumn = fit ? (cards + cols - 1) / cols : rowsPerCol;
        int shown = Math.Min(cards, perColumn * cols);
        var rects = new Rectangle[shown];
        for (int i = 0; i < shown; i++)
        {
            int col = i / perColumn, row = i % perColumn;
            float x = screenW - margin - w - col * (w + gap);
            rects[i] = new Rectangle(MathF.Round(x), MathF.Round(top + row * (h + gap)), MathF.Round(w), MathF.Round(h));
        }
        return new AiIntentLayout(rects, shown, recent, Font(12, s) + Px(4, s), Px(5, s) + Font(11, s) + Px(4, s), Px(8, s));
    }
}

/// <summary>(A8) The text lines of an intent card. Pure (tested).</summary>
public static class AiIntentLines
{
    private static string Bp(BlueprintDb db, int bp) => (uint)bp < (uint)db.Count ? db[bp].Name : "-";

    public static string Plan(AiIntentView v)
    {
        string army = v.HasMainArmy ? $"army {v.ArmyState.ToString().ToLowerInvariant()}, {v.ArmyMembers} units" : "no army yet";
        return $"Plan: {AiIntentText.PhaseLabel(v.Phase)}  |  {army}  |  {v.Groups} groups";
    }

    /// <summary>Own / required strength of the objective (0 when none or nothing is required).</summary>
    public static float Ratio(AiIntentView v) => v.ObjectiveTick >= 0 && v.ObjectiveRequired > 0 ? v.ObjectiveOwn / v.ObjectiveRequired : 0f;

    public static string Objective(AiIntentView v) => v.ObjectiveTick < 0 ? "Objective: none yet"
        : $"Objective ({v.Objective.X:F0},{v.Objective.Y:F0})  strength {v.ObjectiveOwn:F0} / {v.ObjectiveRequired:F0}";

    public static string Choices(AiIntentView v, BlueprintDb db) =>
        $"Factory {Bp(db, v.LastQueued)} (next {Bp(db, v.LastQueuedRunnerUp)})  Build {Bp(db, v.LastBuild)} (next {Bp(db, v.LastBuildRunnerUp)})";

    /// <summary>Recent decision <paramref name="i"/> with its game time and manager.</summary>
    public static string Recent(AiIntentView v, int i)
    {
        int sec = v.RecentTick[i] / 10;
        return $"{sec / 60:D2}:{sec % 60:D2} {v.RecentManager[i]}: {v.Recent[i]}";
    }
}
