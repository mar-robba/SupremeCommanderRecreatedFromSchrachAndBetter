using System.Numerics;
using Raylib_cs;
using Rts.Client.Input;
using Rts.Sim.Snapshot;

namespace Rts.Client.UI;

/// <summary>(I1) One demand row of the stall panel: a consumer category, its request per second and its share of the total.</summary>
public readonly record struct StallRow(EconCategory Category, float Request, float Share);

/// <summary>
/// (I1) The stall breakdown under the mass / energy bar of the top bar (SupCom 1 economy detail): stored / income /
/// expense / net / efficiency, the demand per category (<see cref="EconCategory"/>, largest first, with its share) and
/// the top five consumers (blueprint, request, priority; click = select it), from the local army's
/// <see cref="ArmyView.EconBreakdown"/> (M2; null = the totals only). Hovering a resource group shows it, a click pins it
/// open (a second click on the same group, or the other group, closes / switches); the mouse may move from the bar into
/// the panel. <see cref="ResourceBar.Draw"/> reports the hover and click.
/// </summary>
public sealed class StallPanel
{
    private readonly GameContext _ctx;
    private readonly SelectionController _sel;
    private readonly List<StallRow> _rows = new(EconBreakdown.Categories);
    private int _res; // 0 none, 1 mass, 2 energy
    private bool _pinned;
    private Rectangle _anchor, _r;

    public StallPanel(GameContext ctx, SelectionController sel)
    {
        _ctx = ctx;
        _sel = sel;
    }

    /// <summary>0 = closed, 1 = mass, 2 = energy.</summary>
    public int Showing => _res;
    public bool Hit(Vector2 m) => _res != 0 && _r.Width > 0 && Raylib.CheckCollisionPointRec(m, _r);

    /// <summary>The demand rows of <paramref name="b"/> for one resource: categories with a request, largest first
    /// (equal requests in enum order), share of the summed requests. Empty when <paramref name="b"/> is null.</summary>
    public static void Rows(List<StallRow> dst, EconBreakdown? b, bool mass)
    {
        dst.Clear();
        if (b == null) return;
        var by = mass ? b.MassByCategory : b.EnergyByCategory;
        float total = 0;
        foreach (float v in by) total += MathF.Max(0, v);
        for (int c = 0; c < by.Length; c++)
            if (by[c] > 0.001f) dst.Add(new StallRow((EconCategory)c, by[c], total > 0 ? by[c] / total : 0));
        dst.Sort((x, y) => y.Request != x.Request ? y.Request.CompareTo(x.Request) : x.Category.CompareTo(y.Category));
    }

    /// <summary>Called by the top bar each frame: <paramref name="hovered"/> = the resource group under the mouse
    /// (0 none, 1 mass, 2 energy), <paramref name="clicked"/> = it was clicked; the panel hangs under the rectangle of its group.</summary>
    public void Feed(int hovered, bool clicked, Rectangle massR, Rectangle energyR)
    {
        var anchor = hovered == 2 ? energyR : massR;
        if (clicked && hovered != 0)
        {
            if (_pinned && _res == hovered) { _pinned = false; _res = 0; }
            else { _pinned = true; _res = hovered; _anchor = anchor; }
            Audio.UiSounds.Click();
            return;
        }
        if (_pinned) { _anchor = _res == 2 ? energyR : massR; return; }
        if (hovered != 0) { _res = hovered; _anchor = anchor; }
        else if (!Hit(Ui.Mouse)) _res = 0;
    }

    /// <summary><c>--ui-stall mass|energy</c>: pins that panel open under its bar (the top bar sets the anchor).</summary>
    public void Pin(string? which)
    {
        _res = which switch { "mass" => 1, "energy" => 2, _ => 0 };
        _pinned = _res != 0;
    }

    /// <summary>Closes a pinned panel (the local army is gone, e.g. a replay switched to the observer view).</summary>
    public void Close() { _res = 0; _pinned = false; }

    public void Draw(SimSnapshot snap)
    {
        if (_res == 0 || (uint)_ctx.LocalArmy >= (uint)snap.Armies.Length) { _r = default; return; }
        ref var a = ref snap.Armies[_ctx.LocalArmy];
        bool mass = _res == 1;
        var b = a.EconBreakdown;
        Rows(_rows, b, mass);
        int fs = Ui.F(12), hs = Ui.F(14), ss = Ui.F(11);
        float pad = Ui.P(8), lh = fs + Ui.P(5), w = Ui.P(320);
        int consumers = b == null ? 0 : mass ? b.TopMassCount : b.TopEnergyCount;
        float h = pad * 2 + hs + Ui.P(6) + 3 * lh
            + (_rows.Count > 0 ? ss + Ui.P(8) + _rows.Count * lh : 0)
            + (consumers > 0 ? ss + Ui.P(8) + consumers * lh : 0);
        _r = new Rectangle(MathF.Min(_anchor.X, Ui.Sw - w - Ui.P(4)), _anchor.Y + _anchor.Height + Ui.P(2), w, h);
        Ui.Panel(_r);
        float stored = mass ? a.Mass : a.Energy, max = mass ? a.MassMax : a.EnergyMax, inc = mass ? a.MassIncome : a.EnergyIncome;
        float dem = mass ? a.MassDemand : a.EnergyDemand, eff = Math.Clamp(mass ? a.MassEfficiency : a.EnergyEfficiency, 0, 1);
        bool stall = dem > 0.01f && eff < 0.999f;
        var col = mass ? Ui.MassColor : Ui.EnergyColor;
        float x = _r.X + pad, y = _r.Y + pad, right = _r.X + _r.Width - pad;
        Ui.Text(mass ? "Mass" : "Energy", x, y, hs, col, true);
        if (stall) RightText($"STALLING  {eff * 100:0}%", right, y + Ui.P(2), fs, Ui.Bad, true);
        else if (_pinned) RightText("click the bar to close", right, y + Ui.P(2), ss, Ui.TextFaint, false);
        y += hs + Ui.P(6);
        float net = inc - dem;
        Ui.Text($"Stored {stored:0} / {max:0}  ({(max > 0 ? stored / max * 100 : 0):0}%)", x, y, fs, Ui.TextColor); y += lh;
        Ui.Text($"Income +{inc:0.0}/s   Expense -{dem:0.0}/s", x, y, fs, Ui.TextColor); y += lh;
        Ui.Text($"Net {(net >= 0 ? "+" : "")}{net:0.0}/s   Efficiency {eff * 100:0}%", x, y, fs, net >= 0 ? Ui.Good : Ui.Bad); y += lh;
        if (_rows.Count > 0)
        {
            y += Ui.P(4);
            Ui.Text("DEMAND BY CATEGORY", x, y, ss, Ui.TextDim, true); y += ss + Ui.P(4);
            float barX = x + Ui.P(92), barW = right - Ui.P(64) - barX;
            foreach (var row in _rows)
            {
                Ui.Text(row.Category.ToString(), x, y, fs, Ui.TextColor);
                Raylib.DrawRectangleRec(new Rectangle(barX, y + Ui.P(3), barW, lh - Ui.P(8)), new Color(0, 0, 0, 120));
                Raylib.DrawRectangleRec(new Rectangle(barX, y + Ui.P(3), barW * row.Share, lh - Ui.P(8)), col);
                RightText($"{row.Request:0.0}/s", right, y, fs, Ui.TextColor, false);
                y += lh;
            }
        }
        if (consumers > 0)
        {
            y += Ui.P(4);
            Ui.Text("TOP CONSUMERS (click = select)", x, y, ss, Ui.TextDim, true); y += ss + Ui.P(4);
            var top = mass ? b!.TopMass : b!.TopEnergy;
            for (int k = 0; k < consumers; k++)
            {
                var c = top[k];
                var rr = new Rectangle(_r.X + Ui.P(3), y - Ui.P(1), _r.Width - Ui.P(6), lh);
                bool hov = Ui.Hover(rr);
                if (hov) Raylib.DrawRectangleRec(rr, new Color(255, 255, 255, 28));
                string name = (uint)c.Bp < (uint)_ctx.Db.Count ? _ctx.Db[c.Bp].Name : "?";
                Ui.Text(Ui.Fit(name, right - Ui.P(120) - x, fs), x, y, fs, hov ? Ui.Accent : Ui.TextColor);
                Ui.Text(c.Priority.ToString(), right - Ui.P(110), y, ss, Ui.TextFaint);
                RightText($"{c.Request:0.0}/s", right, y, fs, Ui.TextColor, false);
                if (hov && Raylib.IsMouseButtonPressed(MouseButton.Left))
                {
                    _sel.SelectOnly([c.Unit]);
                    Audio.UiSounds.Click();
                }
                y += lh;
            }
        }
    }

    private static void RightText(string s, float right, float y, int size, Color c, bool bold) =>
        Ui.Text(s, right - Ui.Measure(s, size, bold), y, size, c, bold);
}
