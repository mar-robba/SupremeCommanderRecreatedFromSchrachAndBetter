using Rts.Platform;
using Rts.Client.UI;
using Rts.Sim.Orders;
using Rts.Sim.World;
using Rts.Sim.Scenario;

namespace Rts.Client.Sandbox;

/// <summary>The Tools tab of the sandbox panel: cheats of the target army, reveal, victory, AI, game speed, actions on
/// the selection, the map tools (nuke missile, instant blast, clear area and its radius) and the view aids (hitboxes).</summary>
public sealed partial class SandboxPanel
{
    private static readonly float[] Speeds = [0.5f, 1f, 2f, 4f, 8f];
    private static readonly float[] Radii = [10f, 20f, 40f, 80f];

    private void DrawTools(float x, float y, float w)
    {
        var ctx = _c.Ctx;
        var st = ctx.Snapshots.Current.Sandbox;
        int t = _c.TargetArmy;
        float gap = Ui.P(3), rowH = Ui.P(22), labelW = Ui.P(54);
        float cx = x + labelW, cw = w - labelW;
        void Label(string s) => Ui.Text(s, x, y + (rowH - Ui.F(10)) * 0.5f - 1, Ui.F(10), Ui.TextDim, true);

        // Cheats for the selected army.
        Label("CHEATS");
        var toggles = new[] { (SandboxToggle.InfiniteResources, "Free res"), (SandboxToggle.InstantBuild, "Instant"), (SandboxToggle.BuildAnywhere, "Anywhere") };
        for (int i = 0; i < 3; i++)
        {
            var (tg, label) = toggles[i];
            bool on = SandboxController.ToggleState(st, tg, t);
            string tip = tg switch
            {
                SandboxToggle.InfiniteResources => "Infinite resources: storage always full, building never stalls",
                SandboxToggle.InstantBuild => "Instant build: structures and factory units finish at once",
                _ => "Build anywhere: extractors don't need a deposit",
            };
            if (Btn(Cell(cx, y, cw, rowH, i, 3, gap), label, on, tint: on ? new Colour(40, 110, 60, 255) : null, tip: $"{tip} ({_c.ArmyLabel(t)})"))
                _c.Execute(new ToggleAction(tg, t, !on));
        }
        y += rowH + gap;
        {
            bool fogOn = ctx.Fog?.Enabled ?? false;
            if (Btn(Cell(cx, y, cw, rowH, 0, 3, gap), "Reveal", !fogOn, tint: !fogOn ? new Colour(40, 110, 60, 255) : null, tip: "Reveal the whole map (fog of war off, client only)"))
                _c.Execute(new FogAction(!fogOn));
            bool victory = st?.Victory ?? false;
            if (Btn(Cell(cx, y, cw, rowH, 1, 3, gap), victory ? "Victory" : "No end", victory, tip: "Victory on: the game ends when one team is left. Off (default): it never ends"))
                _c.Execute(new VictoryAction(!victory));
            bool aiOn = st != null && (uint)t < (uint)st.AiOn.Length && st.AiOn[t];
            var diff = st != null && (uint)t < (uint)st.AiDifficulty.Length ? st.AiDifficulty[t] : AiDifficulty.Normal;
            var aiR = Cell(cx, y, cw, rowH, 2, 3, gap);
            if (Btn(aiR, aiOn ? $"AI {diff}" : "AI off", aiOn, tint: aiOn ? new Colour(110, 60, 40, 255) : null,
                    tip: $"Skirmish AI of {_c.ArmyLabel(t)}: click cycles off → easy → normal → hard"))
            {
                if (!aiOn) _c.Execute(new AiAction(t, true, AiDifficulty.Easy));
                else if (diff == AiDifficulty.Hard) _c.Execute(new AiAction(t, false, null));
                else _c.Execute(new AiAction(t, true, (AiDifficulty)((int)diff + 1)));
            }
        }
        y += rowH + gap * 2;

        // Game speed.
        Label("SPEED");
        var runner = ctx.Runner;
        if (Btn(Cell(cx, y, cw, rowH, 0, Speeds.Length + 1, gap), runner.Paused ? "Play" : "Pause", runner.Paused, tip: "Pause / resume (Space)"))
            _c.Execute(new PauseAction(!runner.Paused));
        for (int i = 0; i < Speeds.Length; i++)
        {
            float s = Speeds[i];
            if (Btn(Cell(cx, y, cw, rowH, i + 1, Speeds.Length + 1, gap), s < 1 ? "½x" : $"{s:0}x", MathF.Abs(runner.Speed - s) < 0.01f, tip: "Game speed (+ / - keys)"))
                _c.Execute(new SpeedAction(s));
        }
        y += rowH + gap * 2;

        // Actions on the selection.
        int sel = _c.SelectedCount();
        Label(sel > 0 ? $"SEL {sel}" : "SEL");
        bool any = sel > 0;
        var acts = new (string label, ConsoleAction act, string tip)[]
        {
            ("Kill", new UnitActionAction(SandboxUnitAction.Kill), "Destroy the selected units (explosion + wreck)"),
            ("Del", new UnitActionAction(SandboxUnitAction.Delete), "Remove the selected units silently (no wreck)"),
            ("Heal", new UnitActionAction(SandboxUnitAction.Heal), "Full health"),
            ("-50%", new UnitActionAction(SandboxUnitAction.Damage, 0.5f), "Damage: lose half of max health"),
            ("Give", new UnitActionAction(SandboxUnitAction.ChangeOwner, 0, t), $"Give the selected units to {_c.ArmyLabel(t)} (army selector)"),
            ("Done", new UnitActionAction(SandboxUnitAction.Complete), "Finish construction sites instantly"),
        };
        for (int i = 0; i < acts.Length; i++)
            if (Btn(Cell(cx, y, cw, rowH, i, acts.Length, gap), acts[i].label, false, any, tip: acts[i].tip + (any ? "" : " — select units first")))
                _c.Execute(acts[i].act);
        y += rowH + gap * 2;

        // Map tools.
        Label("TOOLS");
        bool nukeOn = _c.Tool == SandboxTool.Nuke && !_c.NukeToolInstant, blastOn = _c.NukeToolInstant;
        if (Btn(Cell(cx, y, cw, rowH, 0, 4, gap), "NUKE", nukeOn, tint: new Colour(120, 40, 30, 255), text: new Colour(255, 210, 150, 255),
                tip: "Strategic missile: click the target on the map (Shift+click: several). Launched from your nuke silo, " +
                     "else your commander, else the map edge; launch warning, enemy anti-nukes can shoot it down"))
        {
            if (nukeOn) _c.CancelTool();
            else _c.Execute(new NukeAction(null));
        }
        if (Btn(Cell(cx, y, cw, rowH, 1, 4, gap), "Blast", blastOn, tint: new Colour(90, 40, 30, 255), text: new Colour(255, 190, 140, 255),
                tip: "Instant nuke: the blast right where you click, no missile (Shift+click: several)"))
        {
            if (blastOn) _c.CancelTool();
            else _c.Execute(new NukeAction(null, Instant: true));
        }
        if (Btn(Cell(cx, y, cw, rowH, 2, 4, gap), "Clear", _c.Tool == SandboxTool.Clear, tip: "Remove every unit in a circle: click the area (commanders are spared)"))
        {
            if (_c.Tool == SandboxTool.Clear) _c.CancelTool();
            else _c.Execute(new ClearAction(_c.ClearRadius, null));
        }
        var rr = Cell(cx, y, cw, rowH, 3, 4, gap);
        if (Btn(rr, $"R {_c.ClearRadius:0}", tip: "Clear radius (click: next size)"))
        {
            int ri = Array.IndexOf(Radii, _c.ClearRadius);
            _c.ClearRadius = Radii[(ri + 1) % Radii.Length];
            _c.ToolRadius = _c.ClearRadius;
        }
        y += rowH + gap * 2;

        // View aids (client only). (owner session 2026-12-16) The hitboxes of combat.md "Hitboxes".
        Label("VIEW");
        bool hb = Rendering.HitboxOverlay.On;
        if (Btn(Cell(cx, y, cw, rowH, 0, 3, gap), "Hitbox", hb, tint: hb ? new Colour(40, 110, 60, 255) : null,
                tip: $"Show the hitboxes: the boxes shots hit, fitted to the 3D models (client only; key {Input.Hotkeys.Hitboxes.Label})"))
            Rendering.HitboxOverlay.On = !hb;
    }
}
