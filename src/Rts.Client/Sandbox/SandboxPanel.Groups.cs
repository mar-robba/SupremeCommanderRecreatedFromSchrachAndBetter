using Raylib_cs;
using Rts.Client.UI;
using Rts.Sim.Scenario;

namespace Rts.Client.Sandbox;

/// <summary>The Groups tab of the sandbox panel: the ready-made groups of data/sandbox/groups.json by section (section
/// chips filter, headers in the list), one row per group with its unit count and total mass, hover = description and
/// composition; faction chips (default = the target army's faction) and the "Mirror for enemy" toggle. Clicking a group
/// arms the Group tool: its formation follows the mouse and a click on the map places it.</summary>
public sealed partial class SandboxPanel
{
    /// <summary>Faction the groups are placed in (null = the target army's faction), section filter (null = all),
    /// mirror toggle: session state of the Groups tab.</summary>
    private string? _groupFaction, _section;
    private bool _mirror;
    private readonly Dictionary<(string Faction, string Id), (int Units, float Mass, List<TipLine> Tip)> _groupInfo = new();

    private string TargetFaction()
    {
        var armies = _c.Ctx.Snapshots.Current.Armies;
        int t = _c.TargetArmy;
        return (uint)t < (uint)armies.Length ? armies[t].Faction : _c.Ctx.Db.Factions.All[0].Id;
    }

    private (int Units, float Mass, List<TipLine> Tip) GroupInfo(SandboxGroup g, string faction)
    {
        if (_groupInfo.TryGetValue((faction, g.Id), out var info)) return info;
        var db = _c.Ctx.Db;
        var entries = g.Resolve(db, faction);
        var tip = new List<TipLine> { new(g.Name, Ui.TextColor, 14, true) };
        if (g.Description.Length > 0) tip.Add(new TipLine(g.Description, new Color(200, 215, 230, 255), 12));
        tip.Add(new TipLine("", Ui.TextDim, 4));
        foreach (var row in entries.GroupBy(e => e.Row).OrderBy(r => r.Key))
        {
            string units = string.Join(", ", row.Select(e => $"{e.Count} × {ShortName(db[e.Blueprint])} ({SandboxCatalog.TierLabel(SandboxCatalog.TierOf(db[e.Blueprint]))})"));
            string what = row.All(e => db[e.Blueprint].IsStructure) ? "Structures" : row.Key == 0 ? "Front" : $"Row {row.Key + 1}";
            tip.Add(new TipLine($"{what}: ", Ui.TextDim, 11.5f, true, [(units, Ui.TextColor)]));
        }
        int n = entries.Sum(e => e.Count);
        float mass = entries.Sum(e => db[e.Blueprint].Economy.BuildCostMass * e.Count);
        tip.Add(new TipLine($"{n} units · {Ui.Num(mass)} mass · {db.Factions.Get(faction)?.Name ?? faction}", Ui.TextDim, 11.5f));
        info = (n, mass, tip);
        _groupInfo[(faction, g.Id)] = info;
        return info;
    }

    private void DrawGroups(float x, float y, float w, float bottom)
    {
        var db = _c.Ctx.Db;
        var file = _c.Groups;
        float gap = Ui.P(3), chipH = Ui.P(20);
        string armyFaction = TargetFaction();

        // Faction chips: the target army's faction (default) or a fixed one.
        var factions = db.Factions.All;
        int nf = factions.Count + 1;
        if (Btn(Cell(x, y, w, chipH, 0, nf, gap), "Army's", _groupFaction == null,
                tip: $"The faction of the target army ({_c.ArmyLabel(_c.TargetArmy)}: {db.Factions.Get(armyFaction)?.Name ?? armyFaction})"))
            _groupFaction = null;
        for (int i = 0; i < factions.Count; i++)
        {
            var f = factions[i];
            Color? tint = f.ColorRgba != 0 ? ColorUtil.Scale(ColorUtil.FromRgba(f.ColorRgba), 0.45f) : null;
            if (Btn(Cell(x, y, w, chipH, i + 1, nf, gap), f.Name, string.Equals(_groupFaction, f.Id, StringComparison.OrdinalIgnoreCase),
                    tint: tint, tip: $"Place the groups with {f.Name} units")) _groupFaction = f.Id;
        }
        y += chipH + gap;

        // Mirror toggle.
        var mr = Ui.R(x, y, w, chipH);
        int enemy = _c.MirrorArmy(_c.TargetArmy);
        if (Btn(mr, _mirror ? "Mirror for enemy: ON" : "Mirror for enemy: off", _mirror, enemy >= 0,
                tint: _mirror ? new Color(110, 60, 40, 255) : null,
                tip: enemy >= 0 ? $"Also place the same group for {_c.ArmyLabel(enemy)} (in its own faction), ahead and facing back: a ready battle"
                    : "Needs a second army"))
            _mirror = !_mirror;
        y += chipH + gap;

        // Section chips.
        var sections = file.Sections();
        int ns = sections.Count + 1;
        if (Btn(Cell(x, y, w, chipH, 0, ns, gap), "All", _section == null, tip: "Every section")) { _section = null; _scroll = 0; }
        for (int i = 0; i < sections.Count; i++)
        {
            string s = sections[i];
            string label = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? s;
            if (Btn(Cell(x, y, w, chipH, i + 1, ns, gap), label, _section == s, tip: s))
            {
                _section = _section == s ? null : s;
                _scroll = 0;
            }
        }
        y += chipH + gap * 2;

        DrawGroupList(Ui.R(x, y, w, bottom - y), file, sections, armyFaction);
    }

    private void DrawGroupList(Rectangle r, SandboxGroupFile file, List<string> sections, string armyFaction)
    {
        _listRect = r;
        float headH = Ui.P(18), rowH = Ui.P(24), gap = Ui.P(2);
        _scroll = Math.Clamp(_scroll, 0, MathF.Max(0, _contentH - r.Height));
        Raylib.DrawRectangleRec(r, new Color(8, 12, 18, 150));
        Raylib.BeginScissorMode((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
        bool inList = Ui.Hover(r);
        float y = r.Y - _scroll, y0 = y;
        List<TipLine>? tip = null;
        Rectangle tipR = default;
        var armed = _c.ToolGroup;
        foreach (var section in sections)
        {
            if (_section != null && section != _section) continue;
            var hr = Ui.R(r.X, y, r.Width, headH);
            Raylib.DrawRectangleRec(hr, new Color(30, 42, 56, 255));
            Ui.Text(section.ToUpperInvariant(), hr.X + Ui.P(6), hr.Y + (headH - Ui.F(10)) * 0.5f - 1, Ui.F(10), Ui.Accent, true);
            y += headH + gap;
            foreach (var g in file.Groups)
            {
                if (g.Section != section) continue;
                var row = Ui.R(r.X, y, r.Width - Ui.P(5), rowH);
                y += rowH + gap;
                if (row.Y + row.Height <= r.Y || row.Y >= r.Y + r.Height) continue;
                string faction = _groupFaction ?? armyFaction;
                bool offered = g.OfferedFor(faction);
                if (!offered && _groupFaction == null && g.Faction != null) { faction = g.Faction; offered = true; }
                var (units, mass, lines) = GroupInfo(g, offered ? faction : g.Faction ?? faction);
                bool hov = inList && Ui.Hover(row);
                bool on = armed == g;
                Raylib.DrawRectangleRec(row, on ? new Color(40, 80, 130, 230) : hov && offered ? new Color(40, 54, 72, 220) : new Color(20, 28, 38, 220));
                if (on) Raylib.DrawRectangleLinesEx(row, 1, new Color(150, 200, 255, 255));
                int fs = Ui.F(11);
                float ty = row.Y + (rowH - fs) * 0.5f - 1;
                string right = $"{units} · {Ui.Num(mass)} M";
                float rw = Ui.Measure(right, Ui.F(9.5f)) + Ui.P(8);
                Ui.Text(Ui.Fit(g.Name, row.Width - rw - Ui.P(10), fs), row.X + Ui.P(6), ty, fs,
                    !offered ? Ui.TextFaint : on ? Color.White : Ui.TextColor);
                Ui.TextRight(right, row.X + row.Width - Ui.P(6), ty + 1, Ui.F(9.5f), Ui.TextDim);
                if (!hov) continue;
                tip = lines;
                tipR = row;
                if (!offered)
                {
                    tip = [lines[0], new TipLine($"Only for {_c.Ctx.Db.Factions.Get(g.Faction ?? "")?.Name ?? g.Faction}", Ui.Bad, 12)];
                    continue;
                }
                if (Ui.LeftClickIn(row))
                {
                    if (on) _c.CancelTool();
                    else _c.ArmGroup(g, _groupFaction ?? (g.OfferedFor(armyFaction) ? null : g.Faction), _c.TargetArmy, _mirror);
                }
            }
            y += gap * 2;
        }
        _contentH = y - y0;
        Raylib.EndScissorMode();
        if (file.Groups.Count == 0) Ui.TextCentered("No groups (data/sandbox/groups.json)", Ui.R(r.X, r.Y + Ui.P(10), r.Width, Ui.P(20)), Ui.F(11), Ui.TextFaint);
        DrawScrollbar(r);
        if (tip != null)
        {
            var all = new List<TipLine>(tip);
            if (tip.Count > 2)
            {
                all.Add(new TipLine("", Ui.TextDim, 4));
                all.Add(new TipLine("Click: the formation follows the mouse, a click on the map places it, facing the map centre (Shift: several)", Ui.TextFaint, 11));
            }
            Ui.Tooltip(tipR, all, above: false);
        }
    }
}
