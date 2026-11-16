using Raylib_cs;
using Rts.Client.UI;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Client.Sandbox;

/// <summary>
/// Sandbox side panel (F9), right side under the top bar: the title row, the army selector (target of spawns, groups,
/// cheats and "Give"; always visible), then three tabs: Units (<see cref="DrawUnits"/>: the unit catalog with filters
/// and a grid of icon cells), Groups (<see cref="DrawGroups"/>: ready-made unit groups of data/sandbox/groups.json)
/// and Tools (<see cref="DrawTools"/>: cheats, AI, speed, selection actions, nuke / blast / clear). Picking a unit
/// arms the spawn tool, picking a group the Group tool; clicks on the map place at the cursor. Panel state (tab,
/// filters, recent picks) lives here for the session and is never saved.
/// Immediate-mode like the HUD: widgets are drawn and hit-tested in <see cref="Draw"/>.
/// </summary>
public enum SandboxPanelTab { Units, Groups, Tools }

public sealed partial class SandboxPanel
{
    private readonly SandboxController _c;
    public bool Visible = true;
    /// <summary>The open tab (session state of the panel, never saved).</summary>
    public SandboxPanelTab Tab = SandboxPanelTab.Units;
    public Rectangle Rect;
    private Rectangle _listRect, _searchRect;
    private readonly SandboxTextField _search = new() { MaxLength = 40 };
    private float _scroll, _contentH;
    /// <summary>Faction filter of the Units tab: null = the target army's faction (default), <see cref="AllFactions"/> =
    /// every faction, else a faction id.</summary>
    private string? _faction;
    private const string AllFactions = "*";

    public SandboxPanel(SandboxController c)
    {
        _c = c;
    }

    /// <summary>Opens a tab by name (console <c>panel units|groups|tools</c>).</summary>
    public void SetTab(string name)
    {
        if (Enum.TryParse<SandboxPanelTab>(name, true, out var t)) { Tab = t; _scroll = 0; }
    }

    public bool SearchFocused => Visible && _search.Focused;
    public void UnfocusSearch() => _search.Focused = false;

    /// <summary>Panel rectangle: right side, from under the perf overlay row (F8) down to a margin above the HUD's bottom
    /// row (minimap, unit info, orders and build panels: 172 px + margins, only while a unit is selected does it reach the
    /// bottom-right corner). The Units and Groups tabs use the free height down to the screen bottom when nothing is
    /// selected; the Tools tab (fixed rows) and a selection keep the panel above the HUD row.</summary>
    private void Layout()
    {
        float w = Ui.P(290);
        float top = Ui.P(58);
        bool tall = Tab != SandboxPanelTab.Tools && _c.SelectedCount() == 0;
        float bottom = tall ? Ui.Sh - Ui.P(8) : Ui.Sh - Ui.P(184);
        Rect = Ui.R(Ui.Sw - w - Ui.P(4), top, w, MathF.Max(Ui.P(200), bottom - top));
    }

    public bool MouseOver()
    {
        if (!Visible) return false;
        Layout();
        return Ui.Hover(Rect);
    }

    /// <summary>Keyboard / wheel work (before the world input).</summary>
    public void UpdateInput()
    {
        if (!Visible) return;
        Layout();
        if (Raylib.IsMouseButtonPressed(MouseButton.Left) && !Ui.Hover(_searchRect)) _search.Focused = false;
        if (_search.HandleInput())
        {
            // Enter: arm the best match.
            var first = UnitResults().FirstOrDefault();
            if (first != null) PickBlueprint(first);
            _search.Focused = false;
        }
        if (Ui.Hover(_listRect))
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0) _scroll -= wheel * Ui.P(20) * 3;
        }
    }

    /// <summary>Faction filter of the spawn list: null = every blueprint, else the blueprints of that faction.</summary>
    public static bool MatchesFaction(UnitBlueprint b, string? faction) =>
        faction == null || string.Equals(b.Faction, faction, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ draw

    private static bool Btn(Rectangle r, string label, bool active = false, bool enabled = true, Color? tint = null, string? tip = null, Color? text = null)
    {
        var st = Ui.Button(r, enabled, active, tint);
        Ui.TextCentered(Ui.Fit(label, r.Width - 4, Ui.F(10.5f), true), r, Ui.F(10.5f), enabled ? text ?? (active ? Color.White : Ui.TextColor) : Ui.TextFaint, true);
        if (tip != null && st.Hover) Ui.Tooltip(r, "", tip, above: false);
        return st.Left;
    }

    /// <summary>Equal-width cells of a row (after the label column).</summary>
    private static Rectangle Cell(float x, float y, float w, float h, int i, int n, float gap)
    {
        float cw = (w - gap * (n - 1)) / n;
        return Ui.R(x + i * (cw + gap), y, cw, h);
    }

    public void Draw()
    {
        if (!Visible) return;
        Layout();
        var ctx = _c.Ctx;
        var snap = ctx.Snapshots.Current;
        var st = snap.Sandbox;
        int me = ctx.LocalArmy;
        int t = _c.TargetArmy;
        Ui.Panel(Rect);

        float pad = Ui.P(8), gap = Ui.P(3), rowH = Ui.P(22), labelW = Ui.P(54);
        float x = Rect.X + pad, w = Rect.Width - 2 * pad;
        float y = Rect.Y + Ui.P(6);
        float cx = x + labelW, cw = w - labelW;

        // Title row.
        Ui.Text("SANDBOX", x, y + Ui.P(2), Ui.F(13), Ui.Warn, true);
        if (st != null && st.PendingSpawns > 0) Ui.Text($"spawning {st.PendingSpawns}…", x + Ui.P(76), y + Ui.P(4), Ui.F(10), Ui.TextDim);
        float bs = Ui.P(20);
        var close = Ui.R(Rect.X + Rect.Width - pad - bs, y, bs, bs);
        if (Btn(close, "×", tip: "Hide the panel (F9)")) { _c.TogglePanel(); return; }
        var cons = Ui.R(close.X - gap - Ui.P(30), y, Ui.P(30), bs);
        if (Btn(cons, ">_", _c.ConsoleUi.Open, tip: "Console (F10 or `)")) _c.ToggleConsole();
        var help = Ui.R(cons.X - gap - bs, y, bs, bs);
        if (Btn(help, "?", _c.HelpVisible, tip: "Commands and hotkeys")) _c.HelpVisible = !_c.HelpVisible;
        y += bs + Ui.P(6);

        void Label(string s) => Ui.Text(s, x, y + (rowH - Ui.F(10)) * 0.5f - 1, Ui.F(10), Ui.TextDim, true);

        // Army selector.
        Label("ARMY");
        int n = Math.Max(1, snap.Armies.Length);
        for (int a = 0; a < snap.Armies.Length; a++)
        {
            var r = Cell(cx, y, cw, rowH, a, n, gap);
            var col = (uint)a < (uint)ctx.ArmyColors.Length ? ctx.ArmyColors[a] : Color.Gray;
            if (Btn(r, _c.ArmyShort(a), a == t, tint: ColorUtil.Scale(col, 0.45f), tip: $"Spawns, cheats and \"Give\" act on {_c.ArmyLabel(a)}"))
            {
                _c.TargetArmy = a;
                _c.RefreshSpawnTool();
            }
            Raylib.DrawRectangle((int)r.X + 2, (int)(r.Y + r.Height - 3), (int)r.Width - 4, 2, col);
        }
        y += rowH + gap * 2;

        // Tabs.
        var tabs = Enum.GetValues<SandboxPanelTab>();
        for (int i = 0; i < tabs.Length; i++)
        {
            var tab = tabs[i];
            string tip = tab switch
            {
                SandboxPanelTab.Units => "Every unit and structure: filters, search, click to spawn",
                SandboxPanelTab.Groups => "Ready-made groups: armies, fleets, economy blocks, bases, test targets",
                _ => "Cheats, AI, game speed, actions on the selection, nuke / blast / clear",
            };
            if (Btn(Cell(x, y, w, rowH, i, tabs.Length, gap), tab.ToString().ToUpperInvariant(), Tab == tab,
                    tint: Tab == tab ? new Color(50, 90, 140, 255) : null, tip: tip) && Tab != tab)
            {
                Tab = tab;
                _scroll = 0;
                _search.Focused = false;
            }
        }
        y += rowH + gap * 3;
        Raylib.DrawLine((int)x, (int)(y - gap * 2), (int)(x + w), (int)(y - gap * 2), new Color(70, 90, 110, 160));
        _listRect = default;
        _searchRect = default;
        float bottom = Rect.Y + Rect.Height - pad;
        switch (Tab)
        {
            case SandboxPanelTab.Units: DrawUnits(x, y, w, bottom); break;
            case SandboxPanelTab.Groups: DrawGroups(x, y, w, bottom); break;
            default: DrawTools(x, y, w); break;
        }
    }
}
