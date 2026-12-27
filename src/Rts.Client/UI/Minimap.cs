using System.Numerics;
using Rts.Platform;
using Rts.Platform.Media;
using Rts.Client.Input;
using Rts.Client.Rendering;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.World;

namespace Rts.Client.UI;

/// <summary>
/// Corner minimap: terrain thumbnail baked once into a texture (heights, water, hill shading, deposits),
/// unit dots in army colors (structures as squares), the camera view trapezoid. Left click/drag moves the
/// camera, right click orders the selection to move there (rally point for factories), and in attack-move /
/// patrol / move mode a left click issues that order.
/// </summary>
public sealed partial class Minimap : IDisposable
{
    private readonly GameContext _ctx;
    private readonly SelectionController _sel;
    private FlatTexture _tex;
    private bool _baked;
    private bool _dragging;

    public Minimap(GameContext ctx, SelectionController sel)
    {
        _ctx = ctx;
        _sel = sel;
    }

    public bool Dragging => _dragging;

    private void Bake()
    {
        _baked = true;
        var t = _ctx.Terrain;
        int w = t.Width, h = t.Height;
        var picture = new Picture(w, h);
        var pixels = picture.Pixels;
        var sun = Vector3.Normalize(new Vector3(-0.5f, 0.75f, -0.45f));
        var pal = Rendering.BiomePalettes.Minimap(_ctx.Biome); // (8b-3) biome colours
        float maxH = 1;
        foreach (var v in t.Heights) maxH = MathF.Max(maxH, v - t.WaterLevel);
        for (int z = 0; z < h; z++)
        for (int x = 0; x < w; x++)
        {
            float y = t.GetHeight(x + 0.5f, z + 0.5f);
            var n = t.GetNormal(x + 0.5f, z + 0.5f);
            Vector3 c;
            float rel = y - t.WaterLevel;
            if (rel < 0)
            {
                float depth = Math.Clamp(-rel / 8f, 0, 1);
                c = Vector3.Lerp(pal.WaterShallow, pal.WaterDeep, depth);
            }
            else
            {
                float k = Math.Clamp(rel / maxH, 0, 1);
                c = rel < 1.0f ? pal.Shore : Vector3.Lerp(pal.Low, pal.High, k);
                float slope = 1f - n.Y;
                c = Vector3.Lerp(c, pal.Slope, Math.Clamp((slope - 0.12f) * 4f, 0, 1));
                c *= 0.55f + 0.6f * MathF.Max(0, Vector3.Dot(n, sun));
            }
            pixels[z * w + x] = new Colour((byte)Math.Clamp(c.X * 255, 0, 255), (byte)Math.Clamp(c.Y * 255, 0, 255), (byte)Math.Clamp(c.Z * 255, 0, 255), (byte)255);
        }
        _tex = Draw2D.MakeTexture(picture);
    }

    /// <summary>Inner map area of the panel rectangle (keeps the map aspect ratio).</summary>
    public RectF MapRect(RectF panel)
    {
        var t = _ctx.Terrain;
        var inner = Ui.Inset(panel, Ui.P(6));
        float aspect = t.Width / (float)t.Height;
        float w = inner.Width, h = inner.Height;
        if (w / h > aspect) w = h * aspect; else h = w / aspect;
        return new RectF(MathF.Round(inner.X + (inner.Width - w) * 0.5f), MathF.Round(inner.Y + (inner.Height - h) * 0.5f), MathF.Round(w), MathF.Round(h));
    }

    // m here is the virtual whole-map rectangle (MinimapView.Virtual; = the visible map rectangle at zoom 1).
    private Vector2 ToScreen(RectF m, float x, float z) => MinimapView.ToScreen(m, _ctx.Terrain.Width, _ctx.Terrain.Height, x, z);

    private Vector2 ToWorld(RectF m, Vector2 p) => MinimapView.ToWorld(m, _ctx.Terrain.Width, _ctx.Terrain.Height, p);

    private static Menus.AppSettings Settings => Menus.AppSettings.Current;

    /// <summary>(9b-2) Whole-map rectangle for this frame: zoomed around the camera focus; frozen while the camera
    /// is dragged on the minimap (else the map would slide under the cursor).</summary>
    private RectF _view;
    private RectF ViewRect(RectF m)
    {
        if (_dragging && _view.Width > 0) return _view;
        var f = _ctx.Camera.Focus;
        _view = MinimapView.Virtual(m, Settings.MinimapZoom, new Vector2(f.X / _ctx.Terrain.Width, f.Z / _ctx.Terrain.Height));
        return _view;
    }

    /// <summary>Input + drawing. Call from Hud.Draw.</summary>
    private readonly SlotSet _selected = new();
    private int[] _dotStamp = [], _dotKey = [];
    private int _dotFrame;

    public void Draw(RectF panel)
    {
        if (!_baked) Bake();
        var vis = MapRect(panel);
        bool buttonHover = HandleButtons(panel, vis); // (9b-2) size / zoom / layer buttons: Minimap.Options.cs
        var m = ViewRect(vis);
        HandleInput(panel, m);
        m = ViewRect(vis); // the wheel may have changed the zoom

        Ui.Panel(panel);
        Draw2D.RectangleRec(Ui.Inset(vis, -1), Colour.Black);
        Draw2D.BeginScissor((int)vis.X, (int)vis.Y, (int)vis.Width, (int)vis.Height);
        Draw2D.Texture(_tex, _tex.Whole, m, Colour.White);
        _ctx.Fog?.DrawMinimapFog(m);
        float k = m.Width / _ctx.Terrain.Width;
        var opt = Settings;

        // Deposits.
        if (opt.MinimapResources)
            foreach (var d in _ctx.Terrain.Deposits)
            {
                if (Rendering.WreckFogMemory.FogAt(_ctx.Snapshots.Mirror, d.Pos) == 0) continue; // (10b-2) never seen
                var p = ToScreen(m, d.Pos.X, d.Pos.Y);
                var c = d.Type == DepositType.Mass ? new Colour(120, 255, 120, 255) : new Colour(255, 200, 70, 255);
                float ds = MathF.Max(4f, MathF.Min(10f, 2.5f * k));
                Draw2D.RectangleLinesEx(new RectF(p.X - ds * 0.5f, p.Y - ds * 0.5f, ds, ds), 1, c);
            }
        int gw = (int)vis.Width + 2, gh = (int)vis.Height + 2;
        if (_dotStamp.Length < gw * gh) { _dotStamp = new int[gw * gh]; _dotKey = new int[gw * gh]; }
        if (opt.MinimapTrees) DrawTrees(m, vis, gw, gh);

        // Units: structures as squares, mobile units as dots; selected units white; last-seen structures and radar contacts.
        var snap = _ctx.Snapshots.Current;
        float dot = MathF.Max(2f, Ui.P(2.5f));
        if (_ctx.Marks is { } onCard) onCard.AddDots(m, new Vector2(_ctx.Terrain.Width, _ctx.Terrain.Height), dot, opt.MinimapUnits, opt.TeamPalette == TeamPalette.ColourBlind); // (R6)
        else DrawUnits(m, vis, k, dot, gw, gh);
        PingMarkers.DrawMinimap(snap, _sel.Alerts, (x, z) => ToScreen(m, x, z)); // (7b) alert flashes + map pings
        DrawCameraView(m);
        Draw2D.EndScissor();
        Draw2D.RectangleLinesEx(Ui.Inset(vis, -1), 1, Ui.PanelBorder);
        DrawButtons(panel, vis);

        if (Ui.Hover(vis) && !_dragging && !buttonHover)
            Ui.Tooltip(vis, new List<TipLine>
            {
                new("Minimap", Ui.TextColor, 13, true),
                new("Left click / drag: move camera", Ui.TextDim, 11.5f),
                new("Right click: move selection (factory: rally point)", Ui.TextDim, 11.5f),
                new("Alt+left: alert ping · Alt+Shift+left: attack ping · Alt+right: move ping · Y: alert ping", Ui.TextDim, 11.5f),
                new("In an order mode (attack, patrol, unload, launch, guard, capture…): left click gives it there", Ui.TextDim, 11.5f),
                new("Mouse wheel: zoom · buttons (hover): size, zoom, resources, units, trees", Ui.TextDim, 11.5f),
            }, above: true);
    }

    /// <summary>OpenGL's dots and contacts; on Vulkan <see cref="Rendering.UnitMarks"/> draws them.</summary>
    private void DrawUnits(RectF m, RectF vis, float k, float dot, int gw, int gh)
    {
        var snap = _ctx.Snapshots.Current;
        var opt = Settings;
        var cull = Ui.Inset(vis, -4);
        var selected = _selected;
        selected.Fill(snap, _sel.Selected);
        var lists = _ctx.Snapshots.Poses!.Lists;
        var rows = _ctx.Snapshots.Poses.Now; // the place of the tick, not the drawn one: a dot is wider than the way of a tick
        // Mobile units overlap a lot at minimap scale (thousands of units in a few pixels): one dot per pixel and
        // color is enough. Structures first, mobile units on top.
        int stamp = ++_dotFrame;
        bool marks = opt.TeamPalette == TeamPalette.ColourBlind; // (I5) colour-blind palette: the team shows by shape too
        _marks.Clear();
        using (Rendering.LoopTimer.Time(Rendering.UnitLoop.MinimapDots)) // (R1)
        foreach (int slot in opt.MinimapUnits ? lists[UnitList.Structures] : [])
        {
            ref readonly var row = ref rows[slot];
            var (bpIndex, army) = PoseTable.Who(in row);
            var bp = _ctx.Db[bpIndex];
            var p = ToScreen(m, row.Position.X, row.Position.Z);
            var col = selected.Contains(slot) ? Colour.White : _ctx.ArmyColors[army];
            float s = MathF.Max(dot + 1, MathF.Max(bp.FootprintX, bp.FootprintZ) * k);
            Draw2D.RectangleV(p - new Vector2(s * 0.5f + 1, s * 0.5f + 1), new Vector2(s + 2, s + 2), Colour.Black);
            Draw2D.RectangleV(p - new Vector2(s * 0.5f, s * 0.5f), new Vector2(s, s), col);
        }
        using (Rendering.LoopTimer.Time(Rendering.UnitLoop.MinimapDots)) // (R1)
        foreach (int slot in opt.MinimapUnits ? lists[UnitList.Mobiles] : [])
        {
            ref readonly var row = ref rows[slot];
            var p = ToScreen(m, row.Position.X, row.Position.Z);
            if (!RectF.Contains(p, cull)) continue;
            bool sel = selected.Contains(slot);
            var (bpIndex, army) = PoseTable.Who(in row);
            var col = sel ? Colour.White : _ctx.ArmyColors[army];
            if (_ctx.Db[bpIndex].Has(UnitCategory.Commander))
            {
                Draw2D.Poly(p, 4, dot * 1.6f + 1, 0, Colour.Black);
                Draw2D.Poly(p, 4, dot * 1.6f, 0, col);
                continue;
            }
            int gx = Math.Clamp((int)(p.X - vis.X) + 1, 0, gw - 1), gz = Math.Clamp((int)(p.Y - vis.Y) + 1, 0, gh - 1);
            int cell = gz * gw + gx, key = sel ? -1 : army;
            if (_dotStamp[cell] == stamp && _dotKey[cell] == key) continue;
            _dotStamp[cell] = stamp;
            _dotKey[cell] = key;
            if (marks)
            {
                int team = (uint)army < (uint)snap.Armies.Length ? snap.Armies[army].Team : 0;
                _marks.Add((p, TeamPalette.MarkOf(army, team), col));
                continue;
            }
            Draw2D.RectangleV(p - new Vector2(dot * 0.5f, dot * 0.5f), new Vector2(dot, dot), col);
        }
        // Marks: all black outlines first, then the fills (dense groups stay in their colour).
        float mr = dot * 0.5f + MathF.Max(1f, Ui.P(1.5f));
        for (int pass = 0; pass < 2; pass++)
            foreach (var (mp, mk, mc) in _marks) DrawMark(mp, mr, mk, mc, pass == 0);

        _ctx.Fog?.DrawMinimapContacts(m, snap, dot); // fog of war: ghosts + radar blips
    }

    private void HandleInput(RectF panel, RectF m)
    {
        bool over = Ui.Hover(panel);
        // (7b) Alt+left = alert ping, Alt+Shift+left = attack, Alt+right = move; Y = alert ping at the cursor.
        if (over && Ui.Alt && !_ctx.ReadOnly && (Ui.LeftClickIn(panel) || Ui.RightClickIn(panel)))
        {
            _sel.Pings.Send(Input.PingInput.KindFor(UserInput.MousePressed(MouseKey.Right), Ui.Shift), ToWorld(m, Ui.Mouse));
            return;
        }
        if (over && Input.Hotkeys.PingAlert.Pressed()) _sel.Pings.Send(Rts.Sim.Orders.PingKind.Alert, ToWorld(m, Ui.Mouse));
        if (_dragging && !UserInput.MouseDown(MouseKey.Left)) _dragging = false;

        if (over && Ui.LeftClickIn(panel))
        {
            var wp = ToWorld(m, Ui.Mouse);
            var mode = _sel.Mode;
            if (mode != SelectionController.CommandMode.Normal && _sel.Selected.Count > 0 && !_ctx.ReadOnly)
            {
                // Every order mode works on the minimap (guard / capture: the nearest fitting unit to the click).
                float pickR = MathF.Max(3f, Ui.P(6) * _ctx.Terrain.Width / MathF.Max(1f, m.Width));
                if (_sel.IssueAtWorldPoint(wp, mode, Ui.Shift, pickR) && !Ui.Shift) _sel.Mode = SelectionController.CommandMode.Normal;
            }
            else _dragging = true;
        }
        if (_dragging)
        {
            var wp = ToWorld(m, Ui.Mouse);
            _ctx.Camera.LookAt(wp.X, wp.Y, _ctx.Camera.Distance);
        }
        if (over && !_ctx.ReadOnly && Ui.RightClickIn(panel) && _sel.Selected.Count > 0)
        {
            if (_sel.Placement.Active) _sel.Placement.Cancel();
            else if (_sel.Mode != SelectionController.CommandMode.Normal) _sel.Mode = SelectionController.CommandMode.Normal;
            else _sel.IssueAtPoint(ToWorld(m, Ui.Mouse), SelectionController.CommandMode.Normal, Ui.Shift);
        }
    }

    /// <summary>Projects the screen corners onto the ground plane through the camera focus.</summary>
    private readonly List<(Vector2 P, DotMark Mark, Colour Col)> _marks = new();

    /// <summary>(I5) A unit dot as the team's shape (<see cref="DotMark"/>) of radius <paramref name="r"/>; the
    /// <paramref name="outline"/> pass draws it one pixel larger in black.</summary>
    private static void DrawMark(Vector2 p, float r, DotMark mark, Colour c, bool outline)
    {
        float rr = outline ? r + 1 : r;
        var cc = outline ? Colour.Black : c;
        switch (mark)
        {
            case DotMark.Circle: Draw2D.CircleV(p, rr, cc); break;
            case DotMark.Square: Draw2D.RectangleV(p - new Vector2(rr * 0.85f, rr * 0.85f), new Vector2(rr * 1.7f, rr * 1.7f), cc); break;
            case DotMark.Diamond: Draw2D.Poly(p, 4, rr * 1.2f, 0, cc); break;
            default: Draw2D.Poly(p + new Vector2(0, rr * 0.2f), 3, rr * (outline ? 1.35f : 1.25f), -90, cc); break;
        }
    }

    private void DrawCameraView(RectF m)
    {
        var cam = _ctx.Camera;
        float planeY = cam.Focus.Y;
        int sw = Ui.Sw, sh = Ui.Sh;
        Span<Vector2> corners = stackalloc Vector2[4];
        Vector2[] screen = [new(0, 0), new(sw, 0), new(sw, sh), new(0, sh)];
        for (int i = 0; i < 4; i++)
        {
            var ray = Draw3D.ScreenToWorldRay(screen[i], cam.Camera);
            Vector3 hit;
            if (ray.Direction.Y < -1e-3f)
            {
                float t = (planeY - ray.Position.Y) / ray.Direction.Y;
                hit = ray.Position + ray.Direction * MathF.Min(t, cam.MaxDistance * 4f);
            }
            else
            {
                var flat = Vector3.Normalize(new Vector3(ray.Direction.X, 0, ray.Direction.Z) + new Vector3(1e-4f, 0, 0));
                hit = ray.Position + flat * cam.MaxDistance * 4f;
            }
            corners[i] = ToScreen(m, hit.X, hit.Z);
        }
        var col = new Colour(255, 255, 255, 230);
        for (int i = 0; i < 4; i++)
            Draw2D.LineEx(corners[i], corners[(i + 1) % 4], MathF.Max(1f, Ui.S), col);
    }

    public void Dispose()
    {
        if (_baked) Draw2D.Free(_tex);
    }
}
