using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.UI;

/// <summary>
/// (I1) The HUD top bar (SupCom 1): mass / energy (<see cref="ResourceBar"/>; hover / click opens the stall panel),
/// the unit counter, the game clock with the speed and a PAUSED badge, the players-strip toggle, the Diplomacy and help
/// buttons. Developer numbers (fps, tick, sim ms) live in the F8 perf overlay (<c>Rendering/PerfOverlay</c>).
/// Drawn by <see cref="Hud"/> in the <see cref="HudRects.Top"/> rectangle.
/// </summary>
public sealed class TopBar
{
    private readonly GameContext _ctx;
    private readonly HelpOverlay _help;
    private readonly DiplomacyPanel _diplo;
    private readonly UnitCapCounter _capCounter = new(); // (6b)
    private int _clockSec = -1;
    private string _clock = "";
    private float _speedOf = -1;
    private string _speed = "";

    /// <summary>X where the right-hand buttons start this frame (the players strip toggle sits left of it).</summary>
    public float ButtonsLeft { get; private set; }

    private readonly StallPanel _stall; // (I1)

    public TopBar(GameContext ctx, HelpOverlay help, DiplomacyPanel diplo, StallPanel stall)
    {
        _stall = stall;
        _ctx = ctx;
        _help = help;
        _diplo = diplo;
    }

    /// <summary>Game time of <paramref name="tick"/> (10 Hz): "m:ss" / "mm:ss", "h:mm:ss" from one hour on.</summary>
    public static string Clock(int tick)
    {
        int s = Math.Max(0, tick) / SimWorld.TicksPerSecond;
        int h = s / 3600, m = s / 60 % 60, sec = s % 60;
        return h > 0 ? $"{h}:{m:00}:{sec:00}" : $"{m:00}:{sec:00}";
    }

    /// <summary>(I1) The objectives line of the pause menu and the diplomacy panel: what wins the game, then the options
    /// summary (<see cref="Rts.Sim.GameOptions.Describe"/>), e.g. "Objective: destroy every enemy commander (Assassination, cap 500)".</summary>
    public static string ObjectiveLine(Rts.Sim.GameOptions o) => o.Victory switch
    {
        Rts.Sim.VictoryCondition.Assassination => "Objective: destroy every enemy commander",
        Rts.Sim.VictoryCondition.Supremacy => "Objective: destroy every enemy engineer, factory and commander",
        Rts.Sim.VictoryCondition.Annihilation => "Objective: destroy every enemy unit",
        _ => "Objective: none (sandbox)",
    } + $"  ({o.Describe()})";

    /// <summary>Speed label: "x1", "x0.5", "x2".</summary>
    public static string SpeedLabel(float speed) => $"x{speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}";

    public void Draw(Rectangle r, SimSnapshot snap)
    {
        bool own = (uint)_ctx.LocalArmy < (uint)snap.Armies.Length;
        bool diplo = DiplomacyPanel.Available(_ctx, snap);
        float hs = r.Height - Ui.P(8);
        float plateEnd = own // (I5) the skin's top bar: plates behind resources / buttons
            ? ResourceBar.RightEdge(r) + Ui.P(26) + Ui.Measure(UnitCapCounter.Format(snap.Armies[_ctx.LocalArmy].UnitCount, snap.Armies[_ctx.LocalArmy].UnitCap), Ui.F(12), true)
            : r.X + r.Width * 0.3f;
        Ui.TopBar(r, UiSkin.Current, plateEnd, r.X + r.Width - hs - Ui.P(12) - (diplo ? Ui.P(90) : 0));
        float leftLimit = r.X + r.Width * 0.55f; // (I5) the clock never runs into the resource bars / unit counter
        if (own)
        {
            var la = snap.Armies[_ctx.LocalArmy];
            var (hov, mr, er) = ResourceBar.Draw(r, la);
            _stall.Feed(hov, hov != 0 && Raylib.IsMouseButtonPressed(MouseButton.Left), mr, er); // (I1) stall panel
            float capX = ResourceBar.RightEdge(r) + Ui.P(14);
            _capCounter.Draw(r, capX, snap, la); // (6b) units n/cap
            leftLimit = MathF.Max(leftLimit, capX + Ui.Measure(UnitCapCounter.Format(la.UnitCount, la.UnitCap), Ui.F(12), true) + Ui.P(12));
        }
        else { leftLimit = r.X + Ui.P(12); _stall.Close(); }

        // Help button (far right), Diplomacy left of it.
        var helpR = new Rectangle(r.X + r.Width - hs - Ui.P(6), r.Y + Ui.P(4), hs, hs);
        var st = Ui.Button(helpR, true, _help.Open);
        Ui.TextCentered("?", helpR, Ui.F(13), Ui.TextColor, true);
        if (st.Left) _help.Toggle();
        if (st.Hover) Ui.Tooltip(helpR, $"Controls  [{Hotkeys.Help.Label}]", "Every hotkey and mouse action", above: false);
        float right = helpR.X;
        if (diplo)
        {
            var dr = new Rectangle(helpR.X - Ui.P(90), helpR.Y, Ui.P(84), hs);
            _diplo.DrawButton(dr);
            right = dr.X;
        }
        ButtonsLeft = right;
        DrawClock(r, snap, right - Ui.P(10), leftLimit);
    }

    /// <summary>Clock, speed and PAUSED badge, right-aligned at <paramref name="right"/>; the speed, then the clock, are
    /// dropped when they would cross <paramref name="leftLimit"/>.</summary>
    private void DrawClock(Rectangle r, SimSnapshot snap, float right, float leftLimit)
    {
        int sec = snap.Tick / SimWorld.TicksPerSecond;
        if (sec != _clockSec) { _clockSec = sec; _clock = Clock(snap.Tick); }
        float speed = _ctx.Runner.Speed;
        if (speed != _speedOf) { _speedOf = speed; _speed = SpeedLabel(speed); }
        bool paused = _ctx.Runner.Paused;
        int fc = Ui.F(14), fs = Ui.F(11.5f);
        float cw = Ui.Measure(_clock, fc, true), sw = Ui.Measure(_speed, fs, true), gap = Ui.P(8);
        const string pausedText = "PAUSED";
        float pw = paused ? Ui.Measure(pausedText, fs, true) + Ui.P(10) : 0;
        float total = cw + gap + sw + (paused ? gap + pw : 0);
        bool showSpeed = right - total > leftLimit;
        if (!showSpeed) total = cw + (paused ? gap + pw : 0);
        if (right - total <= leftLimit) return;
        float x = right - total, cy = r.Y + r.Height * 0.5f;
        var clockR = new Rectangle(x - Ui.P(4), r.Y, total + Ui.P(8), r.Height);
        Ui.Text(_clock, x, cy - fc * 0.5f - 1, fc, paused ? Ui.Warn : Ui.TextColor, true);
        x += cw + gap;
        if (showSpeed)
        {
            Ui.Text(_speed, x, cy - fs * 0.5f - 1, fs, speed == 1f ? Ui.TextDim : Ui.Accent, true);
            x += sw + gap;
        }
        if (paused)
        {
            bool blink = ((int)(Raylib.GetTime() * 2) & 1) == 0;
            var b = Ui.R(x, cy - fs * 0.5f - Ui.P(3), pw, fs + Ui.P(6));
            Raylib.DrawRectangleRec(b, blink ? new Color(150, 100, 20, 230) : new Color(110, 74, 16, 220));
            Raylib.DrawRectangleLinesEx(b, 1, Ui.Warn);
            Ui.TextCentered(pausedText, b, fs, Color.White, true);
        }
        if (Ui.Hover(clockR))
            Ui.Tooltip(clockR, "Game time", $"Speed {_speed}{(paused ? ", paused" : "")}  [{Hotkeys.SpeedDown.Label} / {Hotkeys.SpeedUp.Label}, pause {Hotkeys.PauseGame.Label}]\nFrame and simulation numbers: performance overlay [{Hotkeys.Perf.Label}]", above: false);
    }
}
