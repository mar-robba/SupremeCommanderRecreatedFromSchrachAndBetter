using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Core;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>(I1) One chip of the control-group bar: the group digit, its live units and the blueprint whose glyph it shows.</summary>
public readonly record struct GroupChip(int Digit, int Count, int MainBp);

/// <summary>
/// (I1) Control-group bar under the top bar (SupCom 1): one chip per non-empty control group in keyboard order 1..9, 0
/// (digit, unit count, the strategic glyph of the group's main type). Click = select the group (Shift adds), a second
/// click within <see cref="SelectionController.DoubleTapSeconds"/> centres the camera
/// (<see cref="SelectionController.RecallGroup"/>, the same path as the digit keys). Hidden while no group is set.
/// <c>--ui-groups 1=army,2=engineer</c> sets groups at start for screenshots (matchers of <c>--select</c>).
/// </summary>
public sealed class ControlGroupBar
{
    /// <summary>Keyboard order of the chips.</summary>
    public static readonly int[] Order = [1, 2, 3, 4, 5, 6, 7, 8, 9, 0];

    private readonly GameContext _ctx;
    private readonly SelectionController _sel;
    private readonly List<GroupChip> _chips = new(10);
    private readonly List<int> _bps = new();
    private readonly Dictionary<int, int> _counts = new();
    private Rectangle _bar;
    private List<(int Digit, string What)>? _startup;

    public ControlGroupBar(GameContext ctx, SelectionController sel)
    {
        _ctx = ctx;
        _sel = sel;
    }

    /// <summary>The chips of this frame (after <see cref="Layout"/>).</summary>
    public IReadOnlyList<GroupChip> Chips => _chips;

    /// <summary>Bottom of the drawn bar (the mode-hint banner goes below it); 0 when hidden.</summary>
    public float Bottom => _bar.Width > 0 ? _bar.Y + _bar.Height : 0;

    public bool Hit(Vector2 m) => _bar.Width > 0 && Raylib.CheckCollisionPointRec(m, _bar);

    /// <summary><c>--ui-groups 1=army,2=engineer,3=uef_t1_tank</c>: digit = a <c>--select</c> matcher (UiStartup.Matches).</summary>
    public void SetStartupSpec(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) return;
        _startup = new();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.Split('=') is [var d, var what] && int.TryParse(d, out int digit) && digit is >= 0 and <= 9)
                _startup.Add((digit, what.Trim()));
            else Console.WriteLine($"[ui-groups] ignored '{part}' (expected digit=what)");
    }

    /// <summary>Most frequent blueprint of <paramref name="bps"/>; ties go to the lower blueprint index; -1 when empty.</summary>
    public static int MainType(IReadOnlyList<int> bps, Dictionary<int, int> scratch)
    {
        scratch.Clear();
        int best = -1, bestN = 0;
        foreach (int bp in bps)
        {
            int n = scratch.TryGetValue(bp, out int c) ? c + 1 : 1;
            scratch[bp] = n;
            if (n > bestN || (n == bestN && bp < best)) { best = bp; bestN = n; }
        }
        return best;
    }

    /// <summary>The chip of a group whose live units have blueprints <paramref name="bps"/>, or null when it is empty.</summary>
    public static GroupChip? ChipOf(int digit, IReadOnlyList<int> bps, Dictionary<int, int> scratch) =>
        bps.Count == 0 ? null : new GroupChip(digit, bps.Count, MainType(bps, scratch));

    /// <summary>Builds the chips from the selection controller's groups and places the bar in <paramref name="slot"/>
    /// (empty = hidden by the layout).</summary>
    public void Layout(SimSnapshot snap, Rectangle slot)
    {
        ApplyStartup(snap);
        _chips.Clear();
        _bar = default;
        if (slot.Width <= 0) return;
        foreach (int d in Order)
        {
            _bps.Clear();
            foreach (var h in _sel.Group(d))
                if (snap.TryGetUnit(h.Index, h.Generation, out var v)) _bps.Add(v.Bp);
            if (ChipOf(d, _bps, _counts) is { } chip) _chips.Add(chip);
        }
        if (_chips.Count == 0) return;
        float cw = Ui.P(UiLayout.ChipW), gap = Ui.P(3);
        int fit = Math.Max(0, (int)((slot.Width + gap) / (cw + gap)));
        if (_chips.Count > fit) _chips.RemoveRange(fit, _chips.Count - fit);
        if (_chips.Count > 0) _bar = new Rectangle(slot.X, slot.Y, _chips.Count * (cw + gap) - gap, slot.Height);
    }

    public void Draw(SimSnapshot snap)
    {
        if (_bar.Width <= 0) return;
        float cw = Ui.P(UiLayout.ChipW), gap = Ui.P(3);
        int fd = Ui.F(11), fc = Ui.F(10);
        for (int k = 0; k < _chips.Count; k++)
        {
            var c = _chips[k];
            var r = new Rectangle(_bar.X + k * (cw + gap), _bar.Y, cw, _bar.Height);
            var st = Ui.Button(r, true, IsSelected(c.Digit));
            if ((uint)c.MainBp < (uint)_ctx.Db.Count)
                UnitIcons.Draw(new Rectangle(r.X + Ui.P(9), r.Y + Ui.P(3), r.Width - Ui.P(12), r.Height - Ui.P(12)), _ctx.Db[c.MainBp], compact: true);
            Ui.TextShadow(c.Digit.ToString(), r.X + Ui.P(3), r.Y + Ui.P(1), fd, Ui.Accent, true);
            string n = c.Count.ToString();
            Ui.TextShadow(n, r.X + r.Width - Ui.Measure(n, fc, true) - Ui.P(3), r.Y + r.Height - fc - Ui.P(2), fc, Ui.TextColor, true);
            if (st.Left) _sel.RecallGroup(c.Digit, Ui.Shift);
            if (st.Hover)
                Ui.Tooltip(r, $"Group {c.Digit}: {c.Count} unit{(c.Count == 1 ? "" : "s")}  [{c.Digit}]",
                    $"Click: select · click again: centre the camera\nShift+click: add to the selection · Ctrl+{c.Digit}: set the group", above: false);
        }
    }

    private bool IsSelected(int digit)
    {
        var g = _sel.Group(digit); // cheap: same size and both ends selected (no O(n²) scan per frame)
        int n = _sel.Selected.Count;
        return g.Count > 0 && n == g.Count && _sel.Selected.Contains(g[0]) && _sel.Selected.Contains(g[^1]);
    }

    private void ApplyStartup(SimSnapshot snap)
    {
        if (_startup == null || snap.Tick < 30) return;
        for (int i = _startup.Count - 1; i >= 0; i--)
        {
            var (digit, what) = _startup[i];
            var picked = new List<UnitHandle>();
            for (int k = 0; k < snap.UnitCount; k++)
            {
                ref var v = ref snap.Units[k];
                if (v.Army == _ctx.LocalArmy && UiStartup.Matches(what, _ctx.Db[v.Bp])) picked.Add(new UnitHandle(v.Index, v.Gen));
            }
            if (picked.Count == 0 && snap.Tick < 300) continue;
            _sel.SetGroup(digit, picked);
            Console.WriteLine($"[ui-groups] group {digit} = {what}: {picked.Count} units");
            _startup.RemoveAt(i);
        }
        if (_startup.Count == 0) _startup = null;
    }
}
