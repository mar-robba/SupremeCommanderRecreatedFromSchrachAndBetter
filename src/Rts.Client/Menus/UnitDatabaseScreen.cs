using Raylib_cs;
using Rts.Client.Sandbox;
using Rts.Client.UI;
using Rts.Sim.Data;

namespace Rts.Client.Menus;

/// <summary>
/// (I4) The unit database as a screen of its own: the main menu entry and <c>--unit-db [bp]</c> (the menu backdrop under a
/// <see cref="UnitDatabaseView"/>). In a game the same view is drawn as an overlay by <see cref="InGameScreen"/> /
/// <see cref="NetInGameScreen"/> (F12), so the game screen (and the lockstep of a multiplayer game) never switches away.
/// </summary>
public sealed class UnitDatabaseScreen : IScreen
{
    private readonly AppHost _app;
    private readonly UnitDatabaseView _view;

    public UnitDatabaseScreen(AppHost app, string? select = null)
    {
        _app = app;
        _view = new UnitDatabaseView(app.Db, select);
    }

    public string ScreenshotInfo => _view.ScreenshotInfo;

    public void Frame(float dt)
    {
        _app.Backdrop.Draw(dt);
        MenuUi.BeginFrame();
        MenuUi.Dim(120);
        if (_view.Draw("Back")) _app.ToMainMenu();
    }

    public void Dispose() { }
}

/// <summary>
/// (I4) Every unit and structure of every faction, from the blueprints: faction / kind / tech filters and a search
/// (<see cref="SandboxCatalog"/>, the sandbox spawn catalog's), the list, the selected unit's card
/// (<see cref="UnitCard.BuildCard"/>), and "beats / beaten by" from <see cref="UnitMatchups"/> (click = open that unit,
/// hover = the side-by-side compare; Alt over a list row compares it too). Up / Down walk the list, Esc / Back close.
/// Draws over the whole window; layouts are cached per selection, width and UI scale.
/// </summary>
public sealed class UnitDatabaseView
{
    private static readonly string[] TierNames = ["", "T1", "T2", "T3", "EXP"];
    private static readonly Color BeatColor = new(120, 225, 120, 255), BeatenColor = new(255, 140, 110, 255);

    private readonly BlueprintDb _db;
    private readonly SandboxCatalog _catalog;
    private readonly SandboxTextField _search = new() { MaxLength = 40 };
    private readonly Dictionary<string, Color> _factionColor = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _subtitle;

    private string? _faction; // null = every faction
    private CatalogKind? _kind;
    private int _tier;
    private int _sel = -1;
    private bool _scrollToSel;

    private List<UnitBlueprint> _results = new();
    private (string? Faction, CatalogKind? Kind, int Tier, string Text)? _resultsKey;
    private float _listScroll, _cardScroll;

    private CardLayout? _card, _cmp;
    private (int Bp, float W, float S) _cardKey = (-1, 0, 0);
    private (int A, int B, float W, float S) _cmpKey = (-1, -1, 0, 0);
    private int _matchFor = -1;
    private string[] _beatTexts = [], _beatenTexts = [];

    public UnitDatabaseView(BlueprintDb db, string? select = null)
    {
        _db = db;
        _catalog = new SandboxCatalog(db);
        foreach (var f in db.Factions.All)
            if (f.ColorRgba != 0) _factionColor[f.Id] = ColorUtil.FromRgba(f.ColorRgba);
        _subtitle = $"{_catalog.All.Count} units and structures of {db.Factions.All.Count} factions, from the blueprints";
        if (select != null && db.IndexOf(select) is int i and >= 0) Select(i);
    }

    /// <summary>The selected blueprint index (-1 = none).</summary>
    public int Selected => _sel;
    public bool SearchFocused => _search.Focused;
    public string ScreenshotInfo => _sel >= 0 ? $"unit database: {_db[_sel].Id}" : "unit database";

    /// <summary>Opens blueprint <paramref name="index"/>; when the filters hide it they are cleared so the list shows it.</summary>
    public void Select(int index)
    {
        if (index < 0 || index >= _db.Count) return;
        _sel = index;
        _cardScroll = 0;
        _scrollToSel = true;
        if (!Results().Contains(_db[index]))
        {
            (_faction, _kind, _tier, _search.Text) = (null, null, 0, "");
        }
    }

    private List<UnitBlueprint> Results()
    {
        string q = _search.Text.Trim();
        var key = (_faction, _kind, _tier, q);
        if (_resultsKey != key)
        {
            _results = _catalog.Query(_faction, _kind, _tier, q.Length > 0 ? q : null);
            _resultsKey = key;
            _listScroll = 0;
            _scrollToSel = true;
        }
        return _results;
    }

    /// <summary>Draws the database over the whole window (call after <see cref="MenuUi.BeginFrame"/>); true = close
    /// (the back button or Esc with no search typed).</summary>
    public bool Draw(string backLabel)
    {
        bool close = HandleKeys();
        var list = Results();
        if (_sel < 0 && list.Count > 0) Select(list[0].Index);

        float m = Ui.P(36), gap = Ui.P(14), top = Ui.P(24);
        MenuUi.ScreenTitle("Unit Database", _subtitle, m, top);
        float y0 = top + Ui.F(30) + Ui.P(14) + Ui.F(13) + Ui.P(16);
        float bottom = Ui.Sh - Ui.P(68);
        float avail = Ui.Sw - 2 * m - 2 * gap;
        float leftW = MathF.Min(Ui.P(360), avail * 0.34f), cardW = MathF.Min(Ui.P(360), avail * 0.36f);
        float rightW = avail - leftW - cardW;
        var left = Ui.R(m, y0, leftW, bottom - y0);
        var mid = Ui.R(left.X + leftW + gap, y0, cardW, bottom - y0);
        var right = Ui.R(mid.X + cardW + gap, y0, rightW, bottom - y0);

        int hoverCmp = DrawFiltersAndList(left, list);
        DrawCardColumn(mid);
        int hoverMatch = DrawMatchups(right);
        if (hoverMatch >= 0) hoverCmp = hoverMatch;
        if (hoverCmp >= 0 && _sel >= 0 && hoverCmp != _sel) DrawCompare(hoverCmp, right);

        if (MenuUi.BigButton(Ui.R(m, Ui.Sh - Ui.P(54), Ui.P(170), Ui.P(38)), backLabel)) close = true;
        string hint = "Click: open · Up / Down: walk the list · Alt over a row: compare · Esc: close";
        Ui.Text(hint, m + Ui.P(186), Ui.Sh - Ui.P(54) + (Ui.P(38) - Ui.F(11)) * 0.5f, Ui.F(11), Ui.TextFaint);
        Ui.DrawTooltip();
        return close;
    }

    private bool HandleKeys()
    {
        if (_search.Focused)
        {
            if (MenuUi.Key(KeyboardKey.Escape)) { _search.Focused = false; return false; }
            if (Raylib.IsMouseButtonPressed(MouseButton.Left) && !Ui.Hover(_searchRect)) _search.Focused = false;
            if (_search.HandleInput())
            {
                _search.Focused = false;
                var r = Results();
                if (r.Count > 0) Select(r[0].Index);
            }
        }
        else if (MenuUi.Key(KeyboardKey.Escape)) return true;
        int step = MenuUi.Key(KeyboardKey.Down) ? 1 : MenuUi.Key(KeyboardKey.Up) ? -1 : 0;
        if (step != 0)
        {
            var list = Results();
            int at = list.FindIndex(b => b.Index == _sel);
            int next = Math.Clamp(at < 0 ? 0 : at + step, 0, list.Count - 1);
            if (list.Count > 0) Select(list[next].Index);
        }
        return false;
    }

    private Rectangle _searchRect;

    // ------------------------------------------------------------------ left: filters + list

    /// <summary>Returns the blueprint of the row hovered with Alt held (compare), or -1.</summary>
    private int DrawFiltersAndList(Rectangle area, List<UnitBlueprint> list)
    {
        Ui.Panel(area);
        float pad = Ui.P(8), gap = Ui.P(3), chipH = Ui.P(20);
        float x = area.X + pad, y = area.Y + pad, w = area.Width - 2 * pad;

        var factions = _db.Factions.All;
        int nf = factions.Count + 1;
        if (Btn(Cell(x, y, w, chipH, 0, nf, gap), "All", _faction == null, tip: "Units of every faction")) _faction = null;
        for (int i = 0; i < factions.Count; i++)
        {
            var f = factions[i];
            Color? tint = f.ColorRgba != 0 ? ColorUtil.Scale(ColorUtil.FromRgba(f.ColorRgba), 0.45f) : null;
            if (Btn(Cell(x, y, w, chipH, i + 1, nf, gap), f.Name, string.Equals(_faction, f.Id, StringComparison.OrdinalIgnoreCase),
                    tint: tint, tip: $"Only {f.Name} units")) _faction = f.Id;
        }
        y += chipH + gap;

        var kinds = SandboxCatalog.Kinds;
        int nk = kinds.Length + 1, perRow = (nk + 1) / 2;
        for (int i = 0; i < nk; i++)
        {
            var r = Cell(x, y + (i / perRow) * (chipH + gap), w, chipH, i % perRow, perRow, gap);
            if (i == 0)
            {
                if (Btn(r, "All", _kind == null, tip: "Every kind of unit and structure")) _kind = null;
            }
            else if (Btn(r, SandboxCatalog.KindLabel(kinds[i - 1]), _kind == kinds[i - 1], tip: SandboxCatalog.KindTip(kinds[i - 1])))
                _kind = _kind == kinds[i - 1] ? null : kinds[i - 1];
        }
        y += 2 * (chipH + gap);

        for (int i = 0; i <= 4; i++)
            if (Btn(Cell(x, y, w, chipH, i, 5, gap), i == 0 ? "All tech" : TierNames[i], _tier == i,
                    tip: i == 0 ? "Every tech level" : i == 4 ? "Experimentals" : $"Tech {i}"))
                _tier = _tier == i ? 0 : i;
        y += chipH + gap * 2;

        _searchRect = Ui.R(x, y, w, chipH + Ui.P(2));
        if (Ui.LeftClickIn(_searchRect)) _search.Focus();
        _search.Draw(_searchRect, "Search name or id… (Enter: first match)");
        y += _searchRect.Height + gap * 2;
        list = Results(); // a filter clicked above
        Ui.Text(list.Count == 1 ? "1 unit" : $"{list.Count} units", x, y, Ui.F(10.5f), Ui.TextDim);
        y += Ui.F(10.5f) + gap * 2;

        // The list.
        var r0 = Ui.R(x, y, w, area.Y + area.Height - pad - y);
        float rowH = Ui.P(24), contentH = list.Count * rowH;
        if (_scrollToSel)
        {
            int at = list.FindIndex(b => b.Index == _sel);
            if (at >= 0)
            {
                float ry = at * rowH;
                if (ry < _listScroll) _listScroll = ry;
                else if (ry + rowH > _listScroll + r0.Height) _listScroll = ry + rowH - r0.Height;
            }
            _scrollToSel = false;
        }
        if (Ui.Hover(r0) && Raylib.GetMouseWheelMove() is float wh && wh != 0) _listScroll -= wh * rowH * 3;
        _listScroll = Math.Clamp(_listScroll, 0, MathF.Max(0, contentH - r0.Height));

        int hover = -1;
        bool alt = Raylib.IsKeyDown(KeyboardKey.LeftAlt) || Raylib.IsKeyDown(KeyboardKey.RightAlt);
        int fs = Ui.F(11.5f), small = Ui.F(10);
        int first = Math.Max(0, (int)(_listScroll / rowH)), last = Math.Min(list.Count, first + (int)(r0.Height / rowH) + 2);
        bool inList = Ui.Hover(r0);
        Raylib.BeginScissorMode((int)r0.X, (int)r0.Y, (int)r0.Width, (int)r0.Height);
        for (int i = first; i < last; i++)
        {
            var b = list[i];
            var row = Ui.R(r0.X, r0.Y + i * rowH - _listScroll, r0.Width - Ui.P(4), rowH - 1);
            bool sel = b.Index == _sel;
            var st = Ui.Button(row, inList, sel, sel ? MenuUi.PrimaryTint : null);
            if (_factionColor.TryGetValue(b.Faction, out var fc))
                Raylib.DrawRectangle((int)row.X + 2, (int)row.Y + 3, (int)Ui.P(3), (int)row.Height - 6, fc);
            int tier = SandboxCatalog.TierOf(b);
            string kind = SandboxCatalog.KindLabel(SandboxCatalog.KindOf(b));
            float kindW = Ui.Measure(kind, small), tierW = Ui.Measure("EXP", small, true);
            float tx = row.X + row.Width - Ui.P(6);
            Ui.Text(kind, tx - kindW, row.Y + (row.Height - small) * 0.5f, small, Ui.TextFaint);
            tx -= kindW + Ui.P(8);
            Ui.Text(TierNames[Math.Clamp(tier, 0, 4)], tx - tierW, row.Y + (row.Height - small) * 0.5f, small, Ui.TextDim, true);
            float nameW = tx - tierW - Ui.P(6) - (row.X + Ui.P(10));
            Ui.Text(Ui.Fit(b.Name, nameW, fs, sel), row.X + Ui.P(10), row.Y + (row.Height - fs) * 0.5f, fs,
                sel ? Color.White : Ui.TextColor, sel);
            if (inList && st.Left) Select(b.Index);
            if (inList && st.Hover && alt) hover = b.Index;
        }
        Raylib.EndScissorMode();
        if (list.Count == 0) Ui.Text("No unit matches the filters.", r0.X + Ui.P(6), r0.Y + Ui.P(6), fs, Ui.TextDim);
        return hover;
    }

    // ------------------------------------------------------------------ middle: the card

    private void DrawCardColumn(Rectangle area)
    {
        Ui.Panel(area);
        if (_sel < 0) return;
        float w = area.Width - Ui.P(8);
        if (_card == null || _cardKey != (_sel, w, Ui.S))
        {
            _card = UnitCard.BuildCard(UnitCardModel.For(_db, _sel), new CardContext(), w);
            _cardKey = (_sel, w, Ui.S);
        }
        float max = MathF.Max(0, _card.Height - area.Height);
        if (Ui.Hover(area) && Raylib.GetMouseWheelMove() is float wh && wh != 0) _cardScroll -= wh * Ui.P(60);
        _cardScroll = Math.Clamp(_cardScroll, 0, max);
        Raylib.BeginScissorMode((int)area.X, (int)area.Y + 2, (int)area.Width, (int)area.Height - 4);
        _card.Draw(area.X, area.Y - _cardScroll, frame: false);
        Raylib.EndScissorMode();
        if (max > 0) // scroll bar
        {
            float trackH = area.Height - Ui.P(8), barH = MathF.Max(Ui.P(20), trackH * area.Height / _card.Height);
            float by = area.Y + Ui.P(4) + (trackH - barH) * (_cardScroll / max);
            Raylib.DrawRectangle((int)(area.X + area.Width - Ui.P(5)), (int)by, (int)Ui.P(3), (int)barH, ColorUtil.WithAlpha(UiSkin.Current.Edge, 160));
        }
    }

    // ------------------------------------------------------------------ right: beats / beaten by

    /// <summary>Returns the blueprint of the hovered matchup entry, or -1.</summary>
    private int DrawMatchups(Rectangle area)
    {
        Ui.Panel(area);
        if (_sel < 0) return -1;
        float pad = Ui.P(10), x = area.X + pad, w = area.Width - 2 * pad, y = area.Y + pad;
        int head = Ui.F(13), fs = Ui.F(11.5f), small = Ui.F(10);
        Ui.Text("MATCHUPS", x, y, head, Ui.TextColor, true);
        y += head + Ui.P(6);
        foreach (var line in Ui.Wrap("Equal mass against the enemy faction's armed units of the same tech it meets (same ground or water; aircraft meet all): DPS × health / mass² (Lanchester). Click: open it. Hover: compare.", w, small))
        {
            Ui.Text(line, x, y, small, Ui.TextFaint);
            y += small + Ui.P(2);
        }
        y += Ui.P(6);

        var res = UnitMatchups.For(_db, _sel);
        if (_matchFor != _sel)
        {
            _beatTexts = res.Beats.Select(mu => UnitMatchups.RatioText(mu.Ratio)).ToArray();
            _beatenTexts = res.BeatenBy.Select(mu => UnitMatchups.RatioText(mu.Ratio)).ToArray();
            _matchFor = _sel;
        }
        if (res.Beats.Length == 0 && res.BeatenBy.Length == 0)
        {
            string why = UnitCardModel.For(_db, _sel).Dps <= 0 ? "Unarmed: no duel estimate." : "No clear win or loss against the enemy faction's units of this tech.";
            foreach (var line in Ui.Wrap(why, w, fs))
            {
                Ui.Text(line, x, y, fs, Ui.TextDim);
                y += fs + Ui.P(3);
            }
            return -1;
        }
        int hover = -1;
        y = Section("Beats", res.Beats, _beatTexts, BeatColor, x, y, w, ref hover);
        y += Ui.P(8);
        Section("Beaten by", res.BeatenBy, _beatenTexts, BeatenColor, x, y, w, ref hover);
        return hover;
    }

    private float Section(string title, Matchup[] items, string[] texts, Color c, float x, float y, float w, ref int hover)
    {
        int fs = Ui.F(11.5f), head = Ui.F(12);
        Ui.Text(title, x, y, head, c, true);
        y += head + Ui.P(4);
        if (items.Length == 0)
        {
            Ui.Text("none at this tech", x + Ui.P(6), y, fs, Ui.TextFaint);
            return y + fs + Ui.P(4);
        }
        float rowH = Ui.P(24);
        for (int i = 0; i < items.Length; i++)
        {
            var row = Ui.R(x, y, w, rowH - 2);
            var st = Ui.Button(row);
            float rw = Ui.Measure(texts[i], fs, true);
            Ui.Text(texts[i], row.X + row.Width - Ui.P(6) - rw, row.Y + (row.Height - fs) * 0.5f, fs, c, true);
            Ui.Text(Ui.Fit(items[i].Name, row.Width - rw - Ui.P(20), fs), row.X + Ui.P(6), row.Y + (row.Height - fs) * 0.5f, fs, Ui.TextColor);
            if (st.Hover) hover = items[i].Bp;
            if (st.Left) Select(items[i].Bp);
            y += rowH;
        }
        return y;
    }

    /// <summary>The side-by-side compare of the selected unit and <paramref name="other"/>, left of the matchup column.</summary>
    private void DrawCompare(int other, Rectangle right)
    {
        float w = MathF.Min(Ui.P(400), Ui.Sw * 0.45f);
        if (_cmp == null || _cmpKey != (_sel, other, w, Ui.S))
        {
            _cmp = UnitCard.BuildCompare(_db, _sel, other, w);
            _cmpKey = (_sel, other, w, Ui.S);
        }
        float x = MathF.Max(Ui.P(8), right.X - _cmp.Width - Ui.P(8));
        float y = Math.Clamp(Ui.Mouse.Y - Ui.P(30), Ui.P(8), MathF.Max(Ui.P(8), Ui.Sh - _cmp.Height - Ui.P(8)));
        _cmp.Draw(x, y);
    }

    // ------------------------------------------------------------------ helpers (as the sandbox panel's chips)

    private static bool Btn(Rectangle r, string label, bool active = false, Color? tint = null, string? tip = null)
    {
        var st = Ui.Button(r, true, active, tint);
        Ui.TextCentered(Ui.Fit(label, r.Width - 4, Ui.F(10.5f), true), r, Ui.F(10.5f), active ? Color.White : Ui.TextColor, true);
        if (tip != null && st.Hover) Ui.Tooltip(r, "", tip, above: false);
        return st.Left;
    }

    private static Rectangle Cell(float x, float y, float w, float h, int i, int n, float gap)
    {
        float cw = (w - gap * (n - 1)) / n;
        return Ui.R(x + i * (cw + gap), y, cw, h);
    }
}
