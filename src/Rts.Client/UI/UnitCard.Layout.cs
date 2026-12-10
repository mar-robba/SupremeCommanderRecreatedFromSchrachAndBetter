using Raylib_cs;
using Rts.Sim.Data;

namespace Rts.Client.UI;

/// <summary>(I4) Live values of a hovered unit, shown under the blueprint stats: only what <c>UnitView</c> carries.
/// A value type with equality, so the card layout is rebuilt only when one of them changes.</summary>
public readonly record struct LiveUnitInfo(int Health, int MaxHealth, int BuildPct, int VetLevel, int Kills, int FuelPct,
    int CargoUsed, int CargoCap, int Relation, string ArmyName)
{
    /// <summary><see cref="Relation"/>: 0 = own unit, 1 = allied, 2 = enemy.</summary>
    public const int Own = 0, Allied = 1, Enemy = 2;
}

/// <summary>What a card shows besides its blueprint (hotkey, builders, hint, live values); the layout cache key.</summary>
public readonly record struct CardContext(string? Hotkey = null, float BuildRate = 0, int Builders = 0, string? Hint = null,
    LiveUnitInfo? Live = null, bool CompareHint = false);

/// <summary>
/// (I4) A laid-out card: text, fills and lines relative to its top-left, built once per (blueprint, context, UI scale,
/// width) by <see cref="UnitCard"/> and replayed each frame by <see cref="Draw"/> with no allocation. The frame is
/// I5's skinned panel (<see cref="Ui.Panel"/>).
/// </summary>
public sealed class CardLayout
{
    internal enum Kind : byte { Text, Fill }

    internal struct Op
    {
        public Kind Kind;
        public string Text;
        public float X, Y, W, H;
        public int Size;
        public Color Color;
        public bool Bold;
    }

    internal readonly List<Op> Ops = new();
    public float Width, Height;

    /// <summary>Draws the card with its top-left at (x, y), framed unless <paramref name="frame"/> is false.</summary>
    public void Draw(float x, float y, bool frame = true)
    {
        x = MathF.Round(x); y = MathF.Round(y);
        if (frame)
        {
            Raylib.DrawRectangleRec(new Rectangle(x + 3, y + 3, Width, Height), new Color(0, 0, 0, 90));
            Ui.Panel(new Rectangle(x, y, Width, Height));
        }
        foreach (ref readonly var o in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Ops))
        {
            if (o.Kind == Kind.Fill) Raylib.DrawRectangleRec(new Rectangle(x + o.X, y + o.Y, o.W, o.H), o.Color);
            else Ui.Text(o.Text, x + o.X, y + o.Y, o.Size, o.Color, o.Bold);
        }
    }

    // ------------------------------------------------------------------ builder helpers

    internal float Pad, Y;

    internal void Text(string s, float x, float y, int size, Color c, bool bold = false) =>
        Ops.Add(new Op { Kind = Kind.Text, Text = s, X = x, Y = y, Size = size, Color = c, Bold = bold });

    internal void Fill(float x, float y, float w, float h, Color c) =>
        Ops.Add(new Op { Kind = Kind.Fill, Text = "", X = x, Y = y, W = w, H = h, Color = c });

    /// <summary>Wrapped text across the inner width from x; advances <see cref="Y"/>.</summary>
    internal void Para(string s, float x, int size, Color c, bool bold = false)
    {
        foreach (var line in Ui.Wrap(s, Width - Pad - x, size, bold))
        {
            Text(line, x, Y, size, c, bold);
            Y += size + Ui.P(2);
        }
    }

    /// <summary>A label in the left column and a wrapped value beside it.</summary>
    internal void Row(string label, string value, float valueX, int size, Color c)
    {
        Text(label, Pad, Y, size, Ui.TextDim);
        Para(value, valueX, size, c);
    }

    /// <summary>A small caps section title with a rule under it.</summary>
    internal void Section(string title)
    {
        Y += Ui.P(4);
        int fs = Ui.F(9.5f);
        Text(title, Pad, Y, fs, ColorUtil.Lerp(Ui.TextDim, UiSkin.Current.Edge, 0.35f), true);
        float tw = Ui.Measure(title, fs, true) + Ui.P(6);
        Fill(Pad + tw, Y + fs * 0.6f, Width - 2 * Pad - tw, 1, ColorUtil.WithAlpha(UiSkin.Current.Edge, 70));
        Y += fs + Ui.P(3);
    }

    /// <summary>Colour segments on one line from x (cost lines).</summary>
    internal void Segments(float x, int size, bool bold, params (string Text, Color Color)[] segs)
    {
        foreach (var (t, c) in segs)
        {
            Text(t, x, Y, size, c, bold);
            x += Ui.Measure(t, size, bold);
        }
        Y += size + Ui.P(3);
    }
}

/// <summary>(I4) Card layouts: the single card and the side-by-side compare.</summary>
public static partial class UnitCard
{
    private static readonly Color DpsColor = new(255, 150, 120, 255);
    private static readonly Color DescColor = new(200, 215, 230, 255);
    private static readonly Color KeyColor = new(255, 230, 150, 255);

    private static Color RowColor(CardRowKind k) => k switch
    {
        CardRowKind.Mass => Ui.MassColor,
        CardRowKind.Energy => Ui.EnergyColor,
        CardRowKind.Good => Ui.Good,
        CardRowKind.Bad => DpsColor,
        CardRowKind.Faint => Ui.TextDim,
        _ => Ui.TextColor,
    };

    /// <summary>Lays out the card of <paramref name="m"/> at <paramref name="width"/> pixels (scaled at the current UI scale).</summary>
    public static CardLayout BuildCard(UnitCardModel m, in CardContext c, float width)
    {
        var L = new CardLayout { Width = MathF.Round(width), Pad = Ui.P(9) };
        L.Y = L.Pad;
        float pad = L.Pad, inner = L.Width - 2 * pad;
        int title = Ui.F(15), body = Ui.F(11.5f), small = Ui.F(10.5f);

        // Title, hotkey, tagline, faction.
        float keyW = 0;
        if (c.Hotkey != null)
        {
            string k = $"[{c.Hotkey}]";
            keyW = Ui.Measure(k, body, true) + Ui.P(6);
            L.Text(k, L.Width - pad - keyW + Ui.P(6), L.Y + (title - body) * 0.5f, body, KeyColor, true);
        }
        L.Text(Ui.Fit(m.Name, inner - keyW, title, true), pad, L.Y, title, Ui.TextColor, true);
        L.Y += title + Ui.P(3);
        float fw = Ui.Measure(m.FactionName, small);
        L.Text(Ui.Fit(m.Tagline, inner - fw - Ui.P(8), small), pad, L.Y, small, Ui.TextDim);
        L.Text(m.FactionName, L.Width - pad - fw, L.Y, small, ColorUtil.Lerp(Ui.TextDim, UiSkin.Current.Accent, 0.4f));
        L.Y += small + Ui.P(5);

        if (c.Live is { } lv) LiveBlock(L, lv, body, small);

        // Cost and the time with the selected builders.
        L.Segments(pad, body, true, ("Mass ", Ui.TextDim), (Ui.Num(m.Mass), Ui.MassColor), ("   Energy ", Ui.TextDim),
            (Ui.Num(m.Energy), Ui.EnergyColor), ("   Time ", Ui.TextDim), (Ui.Num(m.BuildTime), Ui.TextColor));
        if (c.BuildRate > 0)
            L.Para($"≈ {Ui.Seconds(m.BuildTime / c.BuildRate)} with {(c.Builders > 1 ? $"{c.Builders} builders" : "1 builder")} (build power {Ui.Num(c.BuildRate)})",
                pad, small, Ui.TextDim);
        if (!string.IsNullOrWhiteSpace(m.Description)) { L.Y += Ui.P(2); L.Para(m.Description, pad, small, DescColor); }

        // Stats.
        L.Section("STATS");
        float vx = pad + Ui.P(86);
        foreach (var r in m.Rows) L.Row(r.Label, r.Value, vx, small, RowColor(r.Kind));

        if (m.Weapons.Length > 0)
        {
            L.Section(m.Weapons.Length == 1 ? "WEAPON" : $"WEAPONS ({m.Weapons.Length})");
            foreach (var w in m.Weapons)
            {
                string dps = $"DPS {Ui.Num(w.Dps)}";
                float dw = Ui.Measure(dps, small, true);
                L.Text(dps, L.Width - pad - dw, L.Y, small, DpsColor, true);
                float nw = Ui.Measure(w.Name, small, true);
                string name = Ui.Fit(w.Name, inner - dw - Ui.P(70), small, true);
                L.Text(name, pad, L.Y, small, Ui.TextColor, true);
                L.Text(Ui.Fit(w.Target, inner - dw - MathF.Min(nw, Ui.Measure(name, small, true)) - Ui.P(14), small),
                    pad + Ui.Measure(name, small, true) + Ui.P(6), L.Y, small, Ui.TextDim);
                L.Y += small + Ui.P(2);
                L.Para(WeaponLine(w), pad + Ui.P(8), small, Ui.TextDim);
            }
        }
        if (m.Abilities.Length > 0 || m.Toggles.Length > 0)
        {
            L.Section("ABILITIES");
            if (m.Abilities.Length > 0) L.Para(string.Join("  ·  ", m.Abilities), pad, small, Ui.Good);
            if (m.Toggles.Length > 0) L.Row("Toggles", string.Join(", ", m.Toggles), vx, small, Ui.TextColor);
        }
        if (m.Enhancements.Length > 0)
        {
            L.Section("ENHANCEMENTS");
            foreach (var e in m.Enhancements) L.Para(e, pad, small, Ui.TextColor);
        }
        if (m.KillLine != null) { L.Y += Ui.P(3); L.Para(m.KillLine, pad, small, Ui.Warn); }
        if (c.CompareHint) { L.Y += Ui.P(2); L.Para("Hold Alt over another unit to compare", pad, small, Ui.TextFaint); }
        if (c.Hint != null) { L.Y += Ui.P(2); L.Para(c.Hint, pad, small, Ui.TextFaint); }
        L.Height = MathF.Round(L.Y + pad - Ui.P(2));
        return L;
    }

    /// <summary>"40 × 3 · every 2.5s · range 26 (min 5) · area 1.5 · 30 u/s"</summary>
    public static string WeaponLine(WeaponRow w)
    {
        string s = $"{w.DamageText} dmg · every {CycleText(w.Cycle)} · range {Ui.Num(w.Range)}";
        if (w.MinRange > 0) s += $" (min {Ui.Num(w.MinRange)})";
        if (w.Aoe > 0) s += $" · area {Ui.Num(w.Aoe)}";
        if (w.ProjectileSpeed > 0) s += $" · {Ui.Num(w.ProjectileSpeed)} u/s";
        if (w.DamageType.Length > 0 && !string.Equals(w.DamageType, "Normal", StringComparison.OrdinalIgnoreCase)) s += $" · {w.DamageType}";
        return s;
    }

    private static string CycleText(float s) => s >= 10 ? $"{s:0}s" : s >= 1 ? $"{s:0.#}s" : $"{s:0.##}s";

    private static void LiveBlock(CardLayout L, LiveUnitInfo lv, int body, int small)
    {
        float pad = L.Pad, inner = L.Width - 2 * pad;
        var relC = lv.Relation == LiveUnitInfo.Enemy ? Ui.Bad : lv.Relation == LiveUnitInfo.Allied ? Ui.BuildBlue : Ui.Good;
        string rel = lv.Relation == LiveUnitInfo.Enemy ? "Enemy" : lv.Relation == LiveUnitInfo.Allied ? "Allied" : "Your unit";
        L.Text(Ui.Fit(lv.Relation == LiveUnitInfo.Own ? rel : $"{rel} · {lv.ArmyName}", inner, small, true), pad, L.Y, small, relC, true);
        L.Y += small + Ui.P(3);
        // Health bar with the value.
        float bh = body + Ui.P(3), frac = lv.MaxHealth > 0 ? Math.Clamp(lv.Health / (float)lv.MaxHealth, 0, 1) : 0;
        L.Fill(pad, L.Y, inner, bh, new Color(10, 12, 16, 255));
        var hc = frac > 0.6f ? Ui.Good : frac > 0.3f ? Ui.Warn : Ui.Bad;
        if (frac > 0) L.Fill(pad, L.Y, MathF.Max(1, inner * frac), bh, ColorUtil.Scale(hc, 0.8f));
        string ht = $"{lv.Health} / {lv.MaxHealth}";
        L.Text(ht, pad + (inner - Ui.Measure(ht, body, true)) * 0.5f, L.Y + Ui.P(1), body, Color.White, true);
        L.Y += bh + Ui.P(4);
        string line = lv.BuildPct < 100 ? $"Under construction {lv.BuildPct}%" : "";
        if (lv.VetLevel > 0 || lv.Kills > 0)
        {
            // Veterancy pips (the font has no star glyph).
            float px = pad, ps = Ui.P(7);
            L.Text("Veterancy", px, L.Y, small, Ui.TextDim);
            px += Ui.Measure("Veterancy", small) + Ui.P(6);
            for (int i = 0; i < 5; i++)
            {
                L.Fill(px, L.Y + (small - ps) * 0.5f + 1, ps, ps, i < lv.VetLevel ? KeyColor : new Color(60, 66, 76, 255));
                px += ps + Ui.P(3);
            }
            L.Text($"{lv.Kills} kill{(lv.Kills == 1 ? "" : "s")}", px + Ui.P(6), L.Y, small, Ui.TextColor);
            L.Y += small + Ui.P(3);
        }
        if (lv.FuelPct >= 0) line += (line.Length > 0 ? "   " : "") + $"Fuel {lv.FuelPct}%";
        if (lv.CargoCap > 0) line += (line.Length > 0 ? "   " : "") + $"Cargo {lv.CargoUsed} / {lv.CargoCap}";
        if (line.Length > 0) L.Para(line, pad, small, Ui.TextColor);
        L.Y += Ui.P(3);
    }

    /// <summary>Lays out the side-by-side compare of a (the first hovered) and b (the one under the mouse with Alt).</summary>
    public static CardLayout BuildCompare(BlueprintDb db, int a, int b, float width)
    {
        var L = new CardLayout { Width = MathF.Round(width), Pad = Ui.P(9) };
        L.Y = L.Pad;
        float pad = L.Pad;
        int body = Ui.F(11.5f), small = Ui.F(10.5f);
        var ma = UnitCardModel.For(db, a);
        var mb = UnitCardModel.For(db, b);
        float colB = L.Width - pad, colW = (L.Width - 2 * pad - Ui.P(96)) * 0.5f, colA = colB - colW - Ui.P(4);
        L.Text("COMPARE", pad, L.Y, Ui.F(9.5f), ColorUtil.Lerp(Ui.TextDim, UiSkin.Current.Edge, 0.35f), true);
        L.Y += Ui.F(9.5f) + Ui.P(4);
        void Right(string s, float right, int size, Color col, bool bold = false)
        {
            s = Ui.Fit(s, colW - Ui.P(4), size, bold);
            L.Text(s, right - Ui.Measure(s, size, bold), L.Y, size, col, bold);
        }
        Right(ma.Name, colA, body, Ui.TextColor, true);
        Right(mb.Name, colB, body, Ui.TextColor, true);
        L.Y += body + Ui.P(2);
        Right(ma.TierLabel + " · " + ma.FactionName, colA, small, Ui.TextDim);
        Right(mb.TierLabel + " · " + mb.FactionName, colB, small, Ui.TextDim);
        L.Y += small + Ui.P(4);
        L.Fill(pad, L.Y, L.Width - 2 * pad, 1, ColorUtil.WithAlpha(UiSkin.Current.Edge, 70));
        L.Y += Ui.P(4);
        var rows = UnitCardModel.Compare(db, a, b);
        if (rows.Length == 0) { L.Para("Same stats", pad, small, Ui.TextDim); }
        foreach (var r in rows)
        {
            L.Text(r.Label, pad, L.Y, small, Ui.TextDim);
            Right(r.A, colA, small, r.Better < 0 ? Ui.Good : r.Better > 0 ? Ui.TextDim : Ui.TextColor, r.Better < 0);
            Right(r.B, colB, small, r.Better > 0 ? Ui.Good : r.Better < 0 ? Ui.TextDim : Ui.TextColor, r.Better > 0);
            L.Y += small + Ui.P(3);
        }
        L.Y += Ui.P(3);
        L.Para("Green = better · only the stats that differ · release Alt for the full card", pad, Ui.F(10), Ui.TextFaint);
        L.Height = MathF.Round(L.Y + pad - Ui.P(2));
        return L;
    }
}
