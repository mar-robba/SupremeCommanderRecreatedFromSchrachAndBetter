using System.Numerics;
using Raylib_cs;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>(I1) One row of the players strip. <see cref="Units"/> is -1 when the local player may not see it;
/// <see cref="TeamShared"/> = another army is on the same team (a lone army's internal team is not shown).</summary>
public readonly record struct PlayerRow(int Army, int Team, string Name, int Score, bool Defeated, bool Self, bool Ally, int Units, bool TeamShared = false);

/// <summary>
/// (I1) The players and score strip (top right, under the top bar; SupCom 1 score board / BAR player list): per army
/// a colour swatch (team palette, <c>cvd</c> included), name, team, live units and score, a defeated army struck out
/// and dimmed. The header toggles it collapsed (collapsed by default in the sandbox, where the sandbox panel shares the
/// column). Hidden while the diplomacy panel (F4) is open and with <c>--hud hide=players</c>.
/// What is shown: the snapshot carries every army's numbers unfiltered (<c>ArmyView</c>), so the strip filters: score
/// for every army (as the F4 panel and the end screen, G6), unit counts only for the local player and its allies;
/// observers and replays (<see cref="GameContext.ReadOnly"/>) see every army's numbers.
/// </summary>
public sealed class TopBarPlayers
{
    /// <summary>Height the strip asks of <see cref="UiLayout"/> this frame (0 = not shown); read by <see cref="Hud.HudInput"/>.</summary>
    public static float Reserve { get; private set; }

    private readonly GameContext _ctx;
    private List<PlayerRow> _rows = new();
    private Rectangle _r, _header;
    private bool? _collapsed;

    public TopBarPlayers(GameContext ctx) => _ctx = ctx;

    public IReadOnlyList<PlayerRow> Rows => _rows;
    public bool Collapsed => _collapsed ?? false;

    public bool Hit(Vector2 m) => _r.Width > 0 && Raylib.CheckCollisionPointRec(m, _r);

    /// <summary>The rows in display order: the local player's team first, then by team number; in a team the living
    /// armies before the defeated ones, then by score (highest first), then by army index. Unit counts of enemies are
    /// -1 unless <paramref name="seeAll"/> (observer / replay).</summary>
    public static List<PlayerRow> BuildRows(ArmyView[] armies, int local, bool seeAll)
    {
        var rows = new List<PlayerRow>(armies.Length);
        bool hasLocal = (uint)local < (uint)armies.Length;
        int myTeam = hasLocal ? armies[local].Team : int.MinValue;
        for (int a = 0; a < armies.Length; a++)
        {
            ref var v = ref armies[a];
            bool self = hasLocal && a == local, ally = hasLocal && !self && v.Team == myTeam;
            int units = seeAll || self || ally ? v.UnitCount : -1, team = v.Team;
            bool shared = false;
            for (int o = 0; o < armies.Length && !shared; o++) shared = o != a && armies[o].Team == team;
            rows.Add(new PlayerRow(a, v.Team, string.IsNullOrEmpty(v.Name) ? $"Player {a + 1}" : v.Name, v.Score, v.Defeated, self, ally, units, shared));
        }
        rows.Sort((x, y) =>
        {
            int c = (y.Team == myTeam).CompareTo(x.Team == myTeam);
            if (c == 0) c = x.Team.CompareTo(y.Team);
            if (c == 0) c = x.Defeated.CompareTo(y.Defeated);
            if (c == 0) c = y.Score.CompareTo(x.Score);
            return c != 0 ? c : x.Army.CompareTo(y.Army);
        });
        return rows;
    }

    private static float RowH => Ui.F(12) + Ui.P(6);
    private static float HeaderH => Ui.F(11) + Ui.P(8);

    /// <summary>Strip height for <paramref name="rows"/> rows (only the header when collapsed).</summary>
    public static float HeightFor(int rows, bool collapsed) => HeaderH + (collapsed || rows == 0 ? 0 : rows * RowH + Ui.P(4));

    /// <summary>Builds the rows and sets <see cref="Reserve"/> (call before the layout; <paramref name="shown"/> = false
    /// while the diplomacy panel is open).</summary>
    public void Measure(SimSnapshot snap, bool shown)
    {
        _collapsed ??= _ctx.ControlAnyArmy; // sandbox: collapsed, the sandbox panel shares the column
        _rows = BuildRows(snap.Armies, _ctx.LocalArmy, _ctx.ReadOnly);
        Reserve = shown && _rows.Count > 1 ? HeightFor(_rows.Count, Collapsed) : 0;
    }

    public void Layout(Rectangle slot)
    {
        _r = Reserve > 0 ? slot : default;
        _header = new Rectangle(_r.X, _r.Y, _r.Width, MathF.Min(_r.Height, HeaderH));
    }

    public void Draw()
    {
        if (_r.Width <= 0 || _r.Height <= 0) return;
        Ui.Panel(_r);
        int fs = Ui.F(12), hs = Ui.F(11);
        float pad = Ui.P(6);
        var hb = Ui.Button(_header, active: !Collapsed);
        Ui.Text(Collapsed ? $"+ Players ({_rows.Count})" : "- Players", _header.X + pad, _header.Y + Ui.P(4), hs, Ui.TextDim, true);
        string sc = "Score";
        Ui.Text(sc, _header.X + _header.Width - pad - Ui.Measure(sc, hs, false), _header.Y + Ui.P(4), hs, Ui.TextFaint);
        if (hb.Left) { _collapsed = !Collapsed; Audio.UiSounds.Click(); }
        if (hb.Hover) Ui.Tooltip(_header, "Players", Collapsed ? "Click: show the players and their score" : "Click: collapse the list", above: false);
        if (Collapsed) return;
        float y = _header.Y + _header.Height + Ui.P(2), rh = RowH, bottom = _r.Y + _r.Height;
        float xUnits = _r.X + _r.Width - pad - Ui.P(108);
        foreach (var row in _rows)
        {
            if (y + rh > bottom + 0.5f) break;
            var col = (uint)row.Army < (uint)_ctx.ArmyColors.Length ? _ctx.ArmyColors[row.Army] : Color.Gray;
            var tc = row.Defeated ? Ui.TextFaint : row.Self ? Ui.Accent : Ui.TextColor;
            Raylib.DrawRectangleRec(new Rectangle(_r.X + pad, y + Ui.P(3), Ui.P(10), rh - Ui.P(6)), row.Defeated ? new Color(col.R, col.G, col.B, (byte)90) : col);
            float tx = _r.X + pad + Ui.P(15);
            string team = row.TeamShared ? $"T{row.Team} " : "";
            string name = Ui.Fit(team + row.Name, xUnits - tx - Ui.P(4), fs, row.Self);
            Ui.Text(name, tx, y + Ui.P(3), fs, tc, row.Self);
            if (row.Defeated)
                Raylib.DrawRectangleRec(new Rectangle(tx, y + rh * 0.5f, Ui.Measure(name, fs, row.Self), MathF.Max(1, Ui.P(1))), tc);
            string units = row.Units >= 0 ? row.Units.ToString() : "—";
            Ui.Text(units, xUnits, y + Ui.P(3), fs, row.Units >= 0 ? Ui.TextDim : Ui.TextFaint);
            string score = Ui.Num(row.Score);
            Ui.Text(score, _r.X + _r.Width - pad - Ui.Measure(score, fs, true), y + Ui.P(3), fs, tc, true);
            y += rh;
        }
    }
}
