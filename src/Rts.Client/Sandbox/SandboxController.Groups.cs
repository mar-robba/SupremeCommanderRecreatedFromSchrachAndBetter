using System.Numerics;
using Rts.Platform;
using Rts.Client.UI;
using Rts.Sim.Data;
using Rts.Sim.Scenario;

namespace Rts.Client.Sandbox;

/// <summary>
/// Sandbox groups (data/sandbox/groups.json): the file is loaded once per sandbox session; a group is placed with
/// <see cref="PlaceGroup"/> (console <c>group ... at x,z</c>) or by the Group map tool (panel Groups tab, console
/// <c>group</c> without a position). The formation (<see cref="GroupLayout"/>) faces the map centre from the click;
/// each unit is one finished 1-unit <c>SandboxSpawnCommand</c>. Mirror = the same group for the first enemy army
/// (in that army's faction when the group is offered for it), ahead of the group and facing back.
/// </summary>
public sealed partial class SandboxController
{
    /// <summary>The loaded groups file (empty when it is missing or broken; the error went to the console).</summary>
    public SandboxGroupFile Groups { get; private set; } = new();

    private SandboxGroup? _toolGroup;
    private string? _toolFaction;
    private bool _toolMirror;

    private void LoadGroups()
    {
        string? error;
        try
        {
            Groups = SandboxGroupFile.Load(SandboxGroupFile.DefaultPath, out error);
        }
        catch (DirectoryNotFoundException e)
        {
            Groups = new SandboxGroupFile();
            error = "sandbox groups: " + e.Message;
        }
        ParseCtx.Groups = Groups;
        if (error != null) ConsoleUi.Print(error, SandboxConsole.Kind.Error);
    }

    private void ExecuteGroups(ConsoleAction action)
    {
        switch (action)
        {
            case GroupAction g:
            {
                var group = Groups.Find(g.GroupId);
                if (group == null)
                {
                    Error($"Unknown group '{g.GroupId}'");
                    break;
                }
                if (g.At is Vector2 at) PlaceGroup(group, g.Faction, g.Army, at, g.Mirror);
                else ArmGroup(group, g.Faction, g.Army, g.Mirror);
                break;
            }
            case GroupsListAction:
                foreach (var section in Groups.Sections())
                    ConsoleUi.Print($"{section}: {string.Join(", ", Groups.Groups.Where(x => x.Section == section).Select(x => x.Id))}");
                if (Groups.Groups.Count == 0) Error("No sandbox groups loaded (data/sandbox/groups.json)");
                break;
        }
    }

    /// <summary>The faction a group is placed in for an army: the requested one, else the army's faction, else the
    /// group's own faction (a one-faction group), else the first faction.</summary>
    public string GroupFaction(SandboxGroup group, string? faction, int army)
    {
        if (faction != null && group.OfferedFor(faction)) return faction;
        var armies = Ctx.Snapshots.Current.Armies;
        string? own = (uint)army < (uint)armies.Length ? armies[army].Faction : null;
        if (own != null && group.OfferedFor(own)) return own;
        return group.Faction ?? Ctx.Db.Factions.All[0].Id;
    }

    /// <summary>Formation direction of a group placed at <paramref name="at"/>: toward the map centre.</summary>
    public Vector2 GroupFacing(Vector2 at)
    {
        var d = new Vector2(Ctx.Terrain.Width * 0.5f, Ctx.Terrain.Height * 0.5f) - at;
        return d.LengthSquared() > 1f ? Vector2.Normalize(d) : new Vector2(1, 0);
    }

    /// <summary>The first army that is not <paramref name="army"/> (the mirror's owner), -1 when there is none.</summary>
    public int MirrorArmy(int army)
    {
        int n = ParseCtx.ArmyCount;
        if (army != Ctx.LocalArmy && (uint)Ctx.LocalArmy < (uint)n) return Ctx.LocalArmy;
        for (int a = 0; a < n; a++)
            if (a != army) return a;
        return -1;
    }

    /// <summary>The placements of a group at a point (and of its mirror when asked), for the preview and the spawn.</summary>
    public (List<GroupPlacement> Main, List<GroupPlacement>? Mirror, int MirrorArmy) GroupPlacements(SandboxGroup group,
        string? faction, int army, Vector2 at, bool mirror)
    {
        at = Ctx.Terrain.Clamp(at, 2f);
        var facing = GroupFacing(at);
        var main = GroupLayout.Place(group, Ctx.Db, GroupFaction(group, faction, army), at, facing);
        int enemy = mirror ? MirrorArmy(army) : -1;
        if (enemy < 0) return (main, null, -1);
        // Ahead of the group, facing back; when the terrain there does not take the units (water for a land army,
        // a cliff, the map edge), the nearest of a few other directions / distances that does.
        string ef = GroupFaction(group, null, enemy);
        float dist = Vector2.Distance(GroupLayout.MirrorOrigin(main, at, facing), at);
        List<GroupPlacement>? best = null;
        float bestFit = -1;
        foreach (float deg in MirrorAngles)
            foreach (float k in MirrorScales)
            {
                float a = deg * MathF.PI / 180f;
                var dir = new Vector2(facing.X * MathF.Cos(a) - facing.Y * MathF.Sin(a), facing.X * MathF.Sin(a) + facing.Y * MathF.Cos(a));
                var o = Ctx.Terrain.Clamp(at + dir * dist * k, 2f);
                if (Vector2.DistanceSquared(o, at) < 1f) continue;
                var list = GroupLayout.Place(group, Ctx.Db, ef, o, Vector2.Normalize(at - o));
                float fit = StandFraction(list);
                if (fit > bestFit + 0.05f) { best = list; bestFit = fit; }
                if (fit >= 0.95f) return (main, best, enemy);
            }
        return (main, best, enemy);
    }

    private static readonly float[] MirrorAngles = [0, 30, -30, 60, -60, 90, -90];
    private static readonly float[] MirrorScales = [1f, 0.7f, 1.4f];

    /// <summary>Share of the placements whose cell the terrain lets them stand on (terrain only, not other units).</summary>
    private float StandFraction(List<GroupPlacement> list)
    {
        if (list.Count == 0) return 0;
        int ok = 0;
        foreach (var pl in list)
            if (CanStand(pl)) ok++;
        return ok / (float)list.Count;
    }

    /// <summary>Can this unit stand at its placement as far as the terrain goes (air: in bounds; structures: land, or
    /// water for naval ones)? The preview draws the others in red: the sim would move or drop them.</summary>
    public bool CanStand(GroupPlacement pl)
    {
        var bp = Ctx.Db[pl.Blueprint];
        var layer = bp.Movement.Layer;
        if (layer == MotionLayer.Air) return Ctx.Terrain.InBounds(pl.Pos);
        if (layer == MotionLayer.None) layer = bp.HasAny(UnitCategory.Naval) ? MotionLayer.Water : MotionLayer.Land;
        return Ctx.Terrain.CanTraverse(layer, (int)MathF.Floor(pl.Pos.X), (int)MathF.Floor(pl.Pos.Y));
    }

    public void PlaceGroup(SandboxGroup group, string? faction, int army, Vector2 at, bool mirror)
    {
        var (main, other, enemy) = GroupPlacements(group, faction, army, at, mirror);
        if (main.Count == 0)
        {
            Error($"{group.Name}: no unit for {GroupFaction(group, faction, army)}");
            return;
        }
        foreach (var cmd in GroupLayout.Commands(main, Ctx.LocalArmy, army)) Ctx.Runner.Enqueue(cmd);
        if (other != null)
            foreach (var cmd in GroupLayout.Commands(other, Ctx.LocalArmy, enemy)) Ctx.Runner.Enqueue(cmd);
        at = Ctx.Terrain.Clamp(at, 2f);
        Ok($"{group.Name}: {main.Count} units for {ArmyLabel(army)} at {at.X:0},{at.Y:0}"
           + (other != null ? $" + {other.Count} for {ArmyLabel(enemy)}" : ""));
    }

    /// <summary>Arms the Group tool: a click on the map places the group (Shift: keep placing).</summary>
    public void ArmGroup(SandboxGroup group, string? faction, int army, bool mirror)
    {
        _toolGroup = group;
        _toolFaction = faction;
        _toolArmy = army;
        _toolMirror = mirror;
        ArmTool(SandboxTool.Group, $"Click on the map to place {group.Name} for {ArmyLabel(army)}"
                                   + (mirror ? " + mirror" : "") + " (Shift: several, right click / Esc cancels)");
    }

    /// <summary>The group the armed Group tool places (null when another tool is armed).</summary>
    public SandboxGroup? ToolGroup => Tool == SandboxTool.Group ? _toolGroup : null;

    private void ApplyGroupTool(Vector2 p)
    {
        if (_toolGroup == null) return;
        PlaceGroup(_toolGroup, _toolFaction, _toolArmy, p, _toolMirror);
        if (!Ui.Shift) Tool = SandboxTool.None;
    }

    private string GroupToolHint() =>
        _toolGroup == null ? "" : $"GROUP {_toolGroup.Name}{(_toolMirror ? " + mirror" : "")} → {ArmyLabel(_toolArmy)}: click to place (Shift: several)";

    /// <summary>The outline of the formation under the mouse: a circle per unit, a footprint per structure.</summary>
    private void DrawGroupTool3D(Vector2 p)
    {
        if (_toolGroup == null) return;
        var (main, other, enemy) = GroupPlacements(_toolGroup, _toolFaction, _toolArmy, p, _toolMirror);
        DrawPlacements(main, ArmyColor(_toolArmy));
        if (other != null) DrawPlacements(other, ArmyColor(enemy));
    }

    private Colour ArmyColor(int army) => (uint)army < (uint)Ctx.ArmyColors.Length ? Ctx.ArmyColors[army] : Colour.White;

    private void DrawPlacements(List<GroupPlacement> list, Colour col)
    {
        var ok = ColorUtil.WithAlpha(col, 220);
        var bad = new Colour(255, 60, 50, 230);
        foreach (var pl in list)
        {
            var bp = Ctx.Db[pl.Blueprint];
            var c = CanStand(pl) ? ok : bad;
            if (bp.IsStructure) GroundRect(pl.Pos, bp.FootprintX * 0.5f, bp.FootprintZ * 0.5f, c);
            else GroundCircle(pl.Pos, MathF.Max(0.6f, bp.Radius), c);
        }
    }

    private void GroundRect(Vector2 c, float hx, float hz, Colour col)
    {
        Span<Vector2> k = [new(c.X - hx, c.Y - hz), new(c.X + hx, c.Y - hz), new(c.X + hx, c.Y + hz), new(c.X - hx, c.Y + hz)];
        for (int i = 0; i < 4; i++)
        {
            var a = Ctx.Terrain.Clamp(k[i]);
            var b = Ctx.Terrain.Clamp(k[(i + 1) % 4]);
            Draw3D.Line(new Vector3(a.X, Ctx.Terrain.GetSurfaceHeight(a) + 0.35f, a.Y),
                new Vector3(b.X, Ctx.Terrain.GetSurfaceHeight(b) + 0.35f, b.Y), col);
        }
    }
}
