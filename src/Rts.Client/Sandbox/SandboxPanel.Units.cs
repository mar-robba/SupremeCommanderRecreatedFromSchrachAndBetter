using System.Numerics;
using Raylib_cs;
using Rts.Client.UI;
using Rts.Sim.Data;

namespace Rts.Client.Sandbox;

/// <summary>The Units tab of the sandbox panel: a catalog (<see cref="SandboxCatalog"/>) with faction (default = the
/// target army's; "All" tags each cell with its faction), kind and tech chips and the search box, the spawn count chips (+ construction site), the results as a grid of icon cells
/// (tooltip with stats; click = pick and spawn on the map with left clicks) and a Recent strip of the last 8 picks.</summary>
public sealed partial class SandboxPanel
{
    private static readonly int[] Counts = [1, 5, 10, 25, 50, 100];
    private const int RecentMax = 8;

    private SandboxCatalog? _catalog;
    private SandboxCatalog Catalog => _catalog ??= new SandboxCatalog(_c.Ctx.Db);
    /// <summary>Kind filter (null = every kind) and tier filter (0 = all, 4 = experimental) of the Units tab.</summary>
    private CatalogKind? _kind;
    private int _tier;
    /// <summary>Last picked blueprints, most recent first (session only).</summary>
    private readonly List<int> _recent = new();
    private List<UnitBlueprint>? _results;
    private string _resultsKey = "";

    /// <summary>The blueprints the Units tab shows for the current filters (cached until a filter changes).</summary>
    private List<UnitBlueprint> UnitResults()
    {
        string q = _search.Text.Trim();
        string? faction = UnitFaction();
        string key = $"{faction}|{_kind}|{_tier}|{q}";
        if (_results == null || key != _resultsKey)
        {
            _results = Catalog.Query(faction, _kind, _tier, q.Length > 0 ? q : null);
            _resultsKey = key;
            _scroll = 0;
        }
        return _results;
    }

    /// <summary>The faction the Units tab lists: the target army's ("Army's", default), a chosen one, or null = all.</summary>
    private string? UnitFaction() => _faction == null ? TargetFaction() : _faction == AllFactions ? null : _faction;

    private void PickBlueprint(UnitBlueprint b)
    {
        _c.SpawnBlueprint = b.Index;
        _c.ArmSpawn(b.Index, _c.SpawnCount, _c.TargetArmy, _c.SpawnSite);
        _recent.Remove(b.Index);
        _recent.Insert(0, b.Index);
        if (_recent.Count > RecentMax) _recent.RemoveAt(_recent.Count - 1);
    }

    private void DrawUnits(float x, float y, float w, float bottom)
    {
        var db = _c.Ctx.Db;
        float gap = Ui.P(3), chipH = Ui.P(20);

        // Faction chips: the target army's faction (default), one per data/factions entry, all factions.
        var factions = db.Factions.All;
        int nf = factions.Count + 2;
        string armyFaction = TargetFaction();
        if (Btn(Cell(x, y, w, chipH, 0, nf, gap), "Army's", _faction == null,
                tip: $"Blueprints of the target army's faction ({_c.ArmyLabel(_c.TargetArmy)}: {db.Factions.Get(armyFaction)?.Name ?? armyFaction})"))
            _faction = null;
        for (int i = 0; i < factions.Count; i++)
        {
            var f = factions[i];
            Color? tint = f.ColorRgba != 0 ? ColorUtil.Scale(ColorUtil.FromRgba(f.ColorRgba), 0.45f) : null;
            if (Btn(Cell(x, y, w, chipH, i + 1, nf, gap), f.Name, string.Equals(_faction, f.Id, StringComparison.OrdinalIgnoreCase),
                    tint: tint, tip: $"Only {f.Name} blueprints")) _faction = f.Id;
        }
        if (Btn(Cell(x, y, w, chipH, nf - 1, nf, gap), "All", _faction == AllFactions,
                tip: "Blueprints of every faction (each cell shows its faction)")) _faction = AllFactions;
        y += chipH + gap;

        // Kind chips: All + every catalog kind, in two rows.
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

        // Tech chips.
        for (int i = 0; i <= 4; i++)
            if (Btn(Cell(x, y, w, chipH, i, 5, gap), i == 0 ? "All tech" : SandboxCatalog.TierLabel(i), _tier == i,
                    tip: i == 0 ? "Every tech level" : i == 4 ? "Experimentals" : $"Tech {i}"))
                _tier = _tier == i ? 0 : i;
        y += chipH + gap * 2;

        // Search.
        _searchRect = Ui.R(x, y, w, chipH + Ui.P(2));
        if (Ui.LeftClickIn(_searchRect)) _search.Focus();
        _search.Draw(_searchRect, "Search name or id… (Enter: first match)");
        y += _searchRect.Height + gap * 2;

        // Spawn count + construction site.
        int nc = Counts.Length + 1;
        for (int i = 0; i < Counts.Length; i++)
            if (Btn(Cell(x, y, w, chipH, i, nc, gap), Counts[i].ToString(), _c.SpawnCount == Counts[i], tip: "How many units each click on the map spawns"))
            {
                _c.SpawnCount = Counts[i];
                _c.RefreshSpawnTool();
            }
        if (Btn(Cell(x, y, w, chipH, Counts.Length, nc, gap), "Site", _c.SpawnSite, tip: "Spawn construction sites (unfinished) instead of finished units"))
        {
            _c.SpawnSite = !_c.SpawnSite;
            _c.RefreshSpawnTool();
        }
        y += chipH + gap * 2;

        // Recent strip at the bottom, the grid fills what is between.
        float recentH = _recent.Count > 0 ? Ui.P(26) : 0;
        DrawUnitGrid(Ui.R(x, y, w, bottom - y - (recentH > 0 ? recentH + gap * 2 : 0)));
        if (recentH > 0) DrawRecent(Ui.R(x, bottom - recentH, w, recentH));
    }

    private void DrawUnitGrid(Rectangle r)
    {
        _listRect = r;
        var list = UnitResults();
        const int cols = 2;
        float gap = Ui.P(3), cellH = Ui.P(34);
        float cw = (r.Width - Ui.P(5) - gap * (cols - 1)) / cols;
        int rows = (list.Count + cols - 1) / cols;
        _contentH = rows * (cellH + gap);
        _scroll = Math.Clamp(_scroll, 0, MathF.Max(0, _contentH - r.Height));
        Raylib.DrawRectangleRec(r, new Color(8, 12, 18, 150));
        Raylib.BeginScissorMode((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
        UnitBlueprint? hovered = null;
        Rectangle hoveredR = default;
        bool inList = Ui.Hover(r);
        for (int i = 0; i < list.Count; i++)
        {
            var cell = Ui.R(r.X + (i % cols) * (cw + gap), r.Y + (i / cols) * (cellH + gap) - _scroll, cw, cellH);
            if (cell.Y + cell.Height <= r.Y || cell.Y >= r.Y + r.Height) continue;
            var b = list[i];
            bool hov = inList && Ui.Hover(cell);
            DrawUnitCell(cell, b, hov);
            if (hov)
            {
                hovered = b;
                hoveredR = cell;
                if (Ui.LeftClickIn(cell)) PickBlueprint(b);
            }
        }
        Raylib.EndScissorMode();
        if (list.Count == 0) Ui.TextCentered("No unit matches the filters", Ui.R(r.X, r.Y + Ui.P(10), r.Width, Ui.P(20)), Ui.F(11), Ui.TextFaint);
        DrawScrollbar(r);
        if (hovered != null) UnitTooltip(new Rectangle(r.X, hoveredR.Y, r.Width, hoveredR.Height), hovered,
            "Click: pick it, then left clicks on the map spawn it (right click / Esc stops)");
    }

    /// <summary>One result cell: the strategic icon on a tile in the role colour, an army-colour bar, tech and a short name.</summary>
    private void DrawUnitCell(Rectangle cell, UnitBlueprint b, bool hov)
    {
        bool picked = _c.Tool == SandboxTool.Spawn && _c.SpawnBlueprint == b.Index;
        Raylib.DrawRectangleRec(cell, picked ? new Color(40, 80, 130, 230) : hov ? new Color(40, 54, 72, 220) : new Color(20, 28, 38, 220));
        if (picked) Raylib.DrawRectangleLinesEx(cell, 1, new Color(150, 200, 255, 255));
        var icon = Ui.R(cell.X + Ui.P(2), cell.Y + Ui.P(2), cell.Height - Ui.P(4), cell.Height - Ui.P(4));
        UnitIcons.Draw(icon, b, compact: true);
        var army = (uint)_c.TargetArmy < (uint)_c.Ctx.ArmyColors.Length ? _c.Ctx.ArmyColors[_c.TargetArmy] : Color.Gray;
        Raylib.DrawRectangle((int)icon.X + 2, (int)(icon.Y + icon.Height - 4), (int)icon.Width - 4, 2, army);
        float tx = icon.X + icon.Width + Ui.P(4), tw = cell.X + cell.Width - tx - Ui.P(2);
        int fs = Ui.F(10);
        int tier = SandboxCatalog.TierOf(b);
        string tl = b.Has(UnitCategory.Commander) ? "ACU" : SandboxCatalog.TierLabel(tier);
        int ts = Ui.F(8.5f);
        Ui.Text(tl, tx, cell.Y + Ui.P(2), ts, tier switch { 1 => Ui.TextDim, 2 => Ui.Accent, 3 => Ui.Warn, _ => Ui.Bad }, true);
        if (_faction == AllFactions) // every faction listed: tell same-named units apart (faction stripe + name tag)
        {
            var f = _c.Ctx.Db.Factions.Get(b.Faction);
            var fc = f != null && f.ColorRgba != 0 ? ColorUtil.FromRgba(f.ColorRgba) : Ui.TextDim;
            var tagC = ColorUtil.Lerp(fc, Color.White, 0.35f);
            Raylib.DrawRectangle((int)(cell.X + cell.Width - 3), (int)cell.Y, 3, (int)cell.Height, ColorUtil.WithAlpha(fc, 220));
            string fn = (f?.Name ?? b.Faction).ToUpperInvariant();
            Ui.Text(fn, tx + Ui.Measure(tl, ts, true) + Ui.P(5), cell.Y + Ui.P(2), ts, tagC, true);
        }
        var lines = Ui.Wrap(ShortName(b), tw, fs);
        float ly = cell.Y + Ui.P(2) + Ui.F(8.5f) + Ui.P(1);
        for (int k = 0; k < Math.Min(2, lines.Count); k++)
        {
            string s = k == 1 && lines.Count > 2 ? Ui.Fit(lines[1] + " " + lines[2], tw, fs) : lines[k];
            Ui.Text(s, tx, ly + k * (fs + Ui.P(1)), fs, picked ? Color.White : Ui.TextColor);
        }
    }

    /// <summary>The name without a leading "T2 " (the tech is shown apart).</summary>
    public static string ShortName(UnitBlueprint b)
    {
        string n = b.Name.Length > 0 ? b.Name : b.Id;
        if (n.Length > 3 && n[0] == 'T' && char.IsDigit(n[1]) && n[2] == ' ') n = n[3..];
        return n;
    }

    private (int Bp, string Hint, string Text) _tipCache = (-1, "", "");

    /// <summary>(I4) The unit card beside the panel, with the blueprint id, kind and the click hint (cached string).</summary>
    private void UnitTooltip(Rectangle anchor, UnitBlueprint b, string hint)
    {
        if (_tipCache.Bp != b.Index || !ReferenceEquals(_tipCache.Hint, hint))
            _tipCache = (b.Index, hint, $"{b.Id} · {SandboxCatalog.KindTip(SandboxCatalog.KindOf(b))}\n{hint}");
        UnitCard.Request(_c.Ctx.Db, anchor, b.Index, hint: _tipCache.Text, place: CardPlace.Side);
    }

    private void DrawRecent(Rectangle r)
    {
        Ui.Text("RECENT", r.X, r.Y + (r.Height - Ui.F(9)) * 0.5f, Ui.F(9), Ui.TextDim, true);
        float lx = r.X + Ui.P(48), gap = Ui.P(3);
        float s = MathF.Min(r.Height, (r.X + r.Width - lx - gap * (RecentMax - 1)) / RecentMax);
        for (int i = 0; i < _recent.Count; i++)
        {
            var b = _c.Ctx.Db[_recent[i]];
            var cell = Ui.R(lx + i * (s + gap), r.Y + (r.Height - s) * 0.5f, s, s);
            bool hov = Ui.Hover(cell);
            UnitIcons.Draw(cell, b, compact: true);
            if (_c.Tool == SandboxTool.Spawn && _c.SpawnBlueprint == b.Index) Raylib.DrawRectangleLinesEx(cell, 1, new Color(150, 200, 255, 255));
            else if (hov) Raylib.DrawRectangleLinesEx(cell, 1, Ui.TextDim);
            if (!hov) continue;
            UnitTooltip(cell, b, "Click: pick it again");
            if (Ui.LeftClickIn(cell)) { PickBlueprint(b); break; }
        }
    }

    private void DrawScrollbar(Rectangle r)
    {
        if (_contentH <= r.Height) return;
        float k = r.Height / _contentH;
        float bh = MathF.Max(Ui.P(16), r.Height * k);
        float by = r.Y + (r.Height - bh) * (_scroll / MathF.Max(1, _contentH - r.Height));
        Raylib.DrawRectangle((int)(r.X + r.Width - Ui.P(3)), (int)by, (int)Ui.P(3), (int)bh, new Color(140, 170, 200, 160));
    }
}
