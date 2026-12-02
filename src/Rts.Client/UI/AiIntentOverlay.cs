using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Sim.AI;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>
/// (A8) The AI intent overlay (F11, <c>--ai-intent</c>): per AI army a card with its plan (economy phase, main army),
/// its objective and strength against what the attack rule wants, its economy, its latest factory / engineer choice and
/// runner-up and its last decisions; on the map each army's objective, ringed in the army colour, with the strength
/// ratio and a line from the army. Asks the runner for every AI army's <see cref="AiIntentView"/>
/// (<see cref="SimRunner.IntentArmy"/>); the sim serves them only to observers, replays, sandbox and games with cheats
/// on, otherwise the overlay shows one hint line.
/// </summary>
public sealed class AiIntentOverlay
{
    private readonly GameContext _ctx;
    public bool Visible { get; private set; }

    public AiIntentOverlay(GameContext ctx, bool visible)
    {
        _ctx = ctx;
        Set(visible);
    }

    private void Set(bool on)
    {
        Visible = on;
        _ctx.Runner.IntentArmy = on ? AiIntentSnapshotWriter.AllArmies : AiIntentSnapshotWriter.Off;
    }

    /// <summary>Once per frame: the toggle key.</summary>
    public void Update(bool keys)
    {
        if (keys && Input.Hotkeys.AiIntent.Pressed()) Set(!Visible);
    }

    /// <summary>Map markers and cards (2D, after the 3D pass, under the HUD's tooltips).</summary>
    public void Draw2D(SimSnapshot cur)
    {
        if (!Visible) return;
        float top = Ui.P(Hud.TopBarHeight) + Ui.P(28); // under the top bar and the F8 perf line
        var views = cur.AiIntents;
        if (views == null || views.Length == 0)
        {
            Ui.TextRight("AI intent: no AI army, or hidden from a player under fog (observers, replays, sandbox, cheats)",
                Ui.Sw - Ui.P(10), top, Ui.F(12), Ui.TextDim);
            return;
        }
        foreach (var v in views) DrawMarker(v, cur);
        int maxRecent = 0;
        foreach (var v in views) maxRecent = Math.Max(maxRecent, v.RecentCount);
        var lay = AiIntentLayout.Compute(Ui.Sw, top, Ui.Sh * 0.70f, Ui.S, views.Length, maxRecent);
        for (int i = 0; i < lay.Shown; i++) DrawCard(lay, lay.Cards[i], views[i], cur);
    }

    private Color ArmyColor(int a) => (uint)a < (uint)_ctx.ArmyColors.Length ? _ctx.ArmyColors[a] : Ui.Accent;

    private static string ArmyName(SimSnapshot cur, int a) => (uint)a < (uint)cur.Armies.Length ? cur.Armies[a].Name : "AI " + a;

    private void DrawMarker(AiIntentView v, SimSnapshot cur)
    {
        if (v.ObjectiveTick < 0) return;
        var fv = FrameView.Current;
        if (fv.ScreenW <= 0) return;
        var t = _ctx.Terrain;
        var obj = new Vector3(v.Objective.X, t.GetHeight(v.Objective), v.Objective.Y);
        if (!fv.WorldToScreen(obj, out var c)) return;
        var col = ArmyColor(v.Army);
        if (v.HasMainArmy && v.ArmyMembers > 0)
        {
            var from = new Vector3(v.ArmyCentroid.X, t.GetHeight(v.ArmyCentroid), v.ArmyCentroid.Y);
            if (fv.WorldToScreen(from, out var f)) Raylib.DrawLineEx(f, c, Ui.P(2), col with { A = 150 });
        }
        float r = Ui.P(16);
        Raylib.DrawCircleLinesV(c, r, col);
        Raylib.DrawCircleLinesV(c, r - Ui.P(3), col with { A = 160 });
        Raylib.DrawLineEx(c - new Vector2(r * 0.5f, 0), c + new Vector2(r * 0.5f, 0), Ui.P(1), col);
        Raylib.DrawLineEx(c - new Vector2(0, r * 0.5f), c + new Vector2(0, r * 0.5f), Ui.P(1), col);
        float ratio = AiIntentLines.Ratio(v);
        string label = $"{ArmyName(cur, v.Army)}  {ratio:0.00}x";
        Ui.TextShadow(label, c.X + r + Ui.P(4), c.Y - Ui.F(12) * 0.5f, Ui.F(12), ratio >= 1f ? Ui.Good : Ui.Warn, true);
    }

    private void DrawCard(AiIntentLayout lay, Rectangle r, AiIntentView v, SimSnapshot cur)
    {
        var col = ArmyColor(v.Army);
        Ui.Panel(r);
        float y = Ui.PanelTitle(r, ArmyName(cur, v.Army), col);
        float x = r.X + lay.Pad, w = r.Width - 2 * lay.Pad;
        int fs = Ui.F(12);
        void Line(string s, Color c) { Ui.Text(Ui.Fit(s, w, fs), x, y, fs, c); y += lay.LineH; }

        Line(AiIntentLines.Plan(v), Ui.TextColor);

        float ratio = AiIntentLines.Ratio(v);
        float barW = MathF.Round(w * 0.28f);
        Ui.Text(Ui.Fit(AiIntentLines.Objective(v), w - barW - Ui.P(6), fs), x, y, fs, Ui.TextColor);
        if (v.ObjectiveTick >= 0)
            Ui.Bar(Ui.R(x + w - barW, y + Ui.P(1), barW, fs), Math.Clamp(ratio, 0f, 1f), ratio >= 1f ? Ui.Good : Ui.Warn, $"{ratio:0.00}x");
        y += lay.LineH;

        float half = MathF.Round((w - Ui.P(6)) * 0.5f);
        Ui.Bar(Ui.R(x, y + Ui.P(1), half, fs), v.MassRatio, Ui.MassColor, $"mass {v.MassRatio * 100:F0} %");
        Ui.Bar(Ui.R(x + half + Ui.P(6), y + Ui.P(1), half, fs), v.EnergyRatio, Ui.EnergyColor, $"energy {v.EnergyRatio * 100:F0} %");
        y += lay.LineH;

        Line(AiIntentLines.Choices(v, _ctx.Db), Ui.TextDim);
        for (int i = 0; i < Math.Min(lay.RecentRows, v.RecentCount); i++) Line(AiIntentLines.Recent(v, i), i == 0 ? Ui.TextColor : Ui.TextDim);
    }
}
