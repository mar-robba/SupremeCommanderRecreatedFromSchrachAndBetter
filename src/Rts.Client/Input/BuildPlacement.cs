using System.Numerics;
using Rts.Platform;
using Rts.Client.Audio;
using Rts.Client.Rendering;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Map;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Input;

/// <summary>
/// Structure placement mode (SupCom-like): a ghost footprint follows the cursor, snapped to the cell grid like
/// <see cref="OccupancyGrid.SnapStructure"/>; extractors snap to the nearest deposit. Green/red validity is
/// computed client-side by <see cref="PlacementGrid"/>. Left click issues a Build order to the selected builders
/// (Shift = queue and stay in placement mode while Shift is held), right click / Esc cancels, R rotates.
/// Drags (<see cref="DragShape"/>, laid by <see cref="PlacementShapes"/>): Shift+drag = a line, Shift+Alt+drag = a
/// rectangle (<see cref="Gap"/> cells apart), a drag with a wall section = every cell to the cursor. Blocked ghosts are
/// drawn red and skipped; the release gives one Build order per valid ghost: a line to all the builders together, a
/// rectangle or a wall split among them, nearest first.
/// Adjacency preview (<see cref="AdjacencyPreview"/>): touching own structures that would give or get a bonus are
/// outlined and linked to the ghost, with a short summary next to it (<see cref="DrawOverlay"/>).
/// </summary>
public sealed class BuildPlacement
{
    private readonly GameContext _ctx;
    public readonly PlacementGrid Grid;

    public int BpIndex { get; private set; } = -1;
    public bool Active => BpIndex >= 0;
    public float Heading;
    /// <summary>Snapped structure center of the ghost (valid when HasPos).</summary>
    public Vector2 Pos;
    public bool HasPos;
    public PlacementError Error;
    private bool _placedWithShift;
    private double _rejectFlashUntil;
    /// <summary>Adjacency bonuses at the ghost position (null = none / no position).</summary>
    public AdjacencyPreviewResult? Adjacency;

    /// <summary>Snapped center where the drag started (null = nothing being dragged), what it lays, its laid size.</summary>
    private Vector2? _lineAnchor;
    private DragShape _shape;
    private ShapeSize _size;
    /// <summary>Free places in the order queue of each builder: a split drag never lays more than they can take.</summary>
    private int[] _room = [];
    /// <summary>Shift was held at the press: queue the orders and stay in placement mode.</summary>
    private bool _dragQueues;
    /// <summary>Free cells between the copies of a rectangle, 0 or 1 (<see cref="Hotkeys.BuildGap"/>; kept for the session).</summary>
    public int Gap { get; private set; }
    /// <summary>Screenshot hook (<see cref="DebugHoldLine"/>): keep the line open instead of committing it.</summary>
    private bool _lineHold;
    /// <summary>Ghost centers of the line being dragged (anchor first) and their placement errors.</summary>
    public readonly List<Vector2> LinePos = new();
    public readonly List<PlacementError> LineErr = new();
    public bool LineActive => Active && _lineAnchor.HasValue;

    public BuildPlacement(GameContext ctx)
    {
        _ctx = ctx;
        Grid = new PlacementGrid(ctx.Terrain, ctx.Db);
    }

    public UnitBlueprint? Blueprint => Active ? _ctx.Db[BpIndex] : null;

    public void Begin(int bpIndex)
    {
        if ((uint)bpIndex >= (uint)_ctx.Db.Count) return; // structures, and mobile units built in place (Fatboy)
        if (BpIndex != bpIndex) Heading = DefaultHeading();
        BpIndex = bpIndex;
        HasPos = false;
        _placedWithShift = false;
        _lineAnchor = null;
    }

    public void Cancel()
    {
        BpIndex = -1;
        HasPos = false;
        _placedWithShift = false;
        _lineAnchor = null;
        _lineHold = false;
    }

    /// <summary>Screenshot helper (--ui-place id@x,z[,rect|gap|wall]): holds a drag from the world point to the cursor.</summary>
    public void DebugHoldLine(Vector2 worldAnchor, DragShape shape = DragShape.Line, int gap = 0)
    {
        if (!Active || !CanLine(_ctx.Db[BpIndex])) return;
        _lineAnchor = SnapToCursor(_ctx.Db[BpIndex], worldAnchor);
        _shape = shape;
        Gap = gap;
        _lineHold = true;
    }

    /// <summary>Deposit-bound structures (extractors) are placed one by one.</summary>
    private static bool CanLine(UnitBlueprint bp) => !bp.Economy.RequiresMassDeposit && !bp.Economy.RequiresHydroDeposit;

    public static bool IsWall(UnitBlueprint bp) => bp.IsStructure && bp.Has(UnitCategory.Wall);

    private static bool AltDown => UserInput.KeyDown(Key.LeftAlt) || UserInput.KeyDown(Key.RightAlt);

    /// <summary>Shift+Alt+left belongs to the rectangle while a structure is being placed (else: the attack ping).</summary>
    public bool TakesAltClick(bool shift) => Active && shift && AltDown && CanLine(_ctx.Db[BpIndex]);

    /// <summary>Structures face the map center by default (90-degree steps).</summary>
    private float DefaultHeading()
    {
        var t = _ctx.Terrain;
        var start = t.StartPositions.Length > _ctx.LocalArmy ? t.StartPositions[_ctx.LocalArmy] : new Vector2(t.Width, t.Height) * 0.5f;
        var dir = new Vector2(t.Width * 0.5f, t.Height * 0.5f) - start;
        float h = dir.LengthSquared() > 1 ? MathF.Atan2(dir.Y, dir.X) : 0;
        return MathF.Round(h / (MathF.PI * 0.5f)) * (MathF.PI * 0.5f);
    }

    /// <summary>Builders in the selection able to build the current blueprint.</summary>
    public UnitHandle[] Builders(IReadOnlyList<UnitHandle> selected, SimSnapshot snap)
    {
        var list = new List<UnitHandle>();
        foreach (var h in selected)
        {
            if (!snap.TryGetUnit(h.Index, h.Generation, out var v) || !_ctx.Controls(v.Army)) continue;
            var bp = _ctx.Db[v.Bp];
            if (bp.IsMobile && Array.IndexOf(bp.BuildIndices, BpIndex) >= 0) list.Add(h);
        }
        return list.ToArray();
    }

    /// <summary>Per-frame input while active. Called by SelectionController instead of the normal click handling.</summary>
    public void Update(bool mouseOverUi, IReadOnlyList<UnitHandle> selected, bool shift)
    {
        if (!Active) return;
        var snap = _ctx.Snapshots.Current;
        var builders = Builders(selected, snap);
        if (builders.Length == 0) { Cancel(); return; }

        if (UserInput.KeyPressed(Key.Escape)) { Cancel(); return; }
        if (Hotkeys.Rotate90.Pressed()) Heading = DMath.WrapAngle(Heading + MathF.PI * 0.5f);
        if (Hotkeys.BuildGap.Pressed()) Gap = 1 - Gap;
        // SupCom: after shift-placing, releasing Shift leaves placement mode.
        if (_placedWithShift && !shift && _lineAnchor == null) { Cancel(); return; }

        Grid.Refresh(snap, _ctx.LocalArmy);
        var bp = _ctx.Db[BpIndex];
        if (_ctx.PickGround(FrameClock.Mouse) is Vector3 g)
        {
            Pos = SnapToCursor(bp, new Vector2(g.X, g.Z));
            HasPos = true;
            Error = Grid.Check(bp, Pos);
            Adjacency = ComputeAdjacency(bp, Pos, snap, ArmyCommands.PrimaryArmy(_ctx, builders));
        }
        else { HasPos = false; Adjacency = null; }

        if (_lineAnchor is Vector2 anchor)
        {
            // Alt pressed during the drag turns the line into a rectangle; letting go of it before the button does not turn it back.
            if (!_lineHold) _shape = PlacementShapes.WhileDragging(_shape, shift, AltDown);
            _room = Room(builders, snap, _dragQueues || _lineHold);
            if (HasPos) LayoutLine(bp, anchor);
            if (_lineHold) return;
            // Right click drops the line (placement mode stays); releasing the left button anywhere commits it.
            if (UserInput.MousePressed(MouseKey.Right)) { _lineAnchor = null; return; }
            if (!UserInput.MouseDown(MouseKey.Left)) CommitLine(builders, snap);
            return;
        }

        if (mouseOverUi) return;
        if (UserInput.MousePressed(MouseKey.Right)) { Cancel(); return; }
        if (UserInput.MousePressed(MouseKey.Left) && HasPos)
        {
            // Shift: the press starts a line; a release without dragging places the single ghost (= shift-click).
            // A wall section always starts a drag; without Shift its orders replace the queue, like a plain click.
            if (PlacementShapes.OnPress(shift, AltDown, IsWall(bp), CanLine(bp)) is DragShape shape)
            {
                _shape = shape;
                _dragQueues = shift;
                _lineAnchor = Pos;
                _room = Room(builders, snap, shift);
                LayoutLine(bp, Pos);
                return;
            }
            if (Error != PlacementError.None) { _rejectFlashUntil = FrameClock.Time + 0.35; UiSounds.Error(); return; }
            var to = PlacementShapes.LineBuilders(Room(builders, snap, shift), 0);
            if (to.Length == 0) { _rejectFlashUntil = FrameClock.Time + 0.35; UiSounds.Error(); return; }
            SendBuild(to.Select(e => builders[e]).ToArray(), BpIndex, Pos, Heading, shift);
            UiSounds.Confirm();
            if (shift) _placedWithShift = true;
            else Cancel();
        }
    }

    /// <summary>Free places per builder (<see cref="OrderQueue.MaxOrders"/>); all of them when the orders replace the queue.</summary>
    public static int[] Room(UnitHandle[] builders, SimSnapshot snap, bool queue)
    {
        var room = new int[builders.Length];
        for (int e = 0; e < room.Length; e++)
            room[e] = queue && snap.TryGetUnit(builders[e].Index, builders[e].Generation, out var v)
                ? Math.Max(0, OrderQueue.MaxOrders - v.OrdersQueued) : OrderQueue.MaxOrders;
        return room;
    }

    private void LayoutLine(UnitBlueprint bp, Vector2 anchor)
    {
        int room = Math.Max(1, _room.Sum());
        _size = _shape switch
        {
            DragShape.Rectangle => PlacementShapes.Rectangle(anchor, Pos, bp.FootprintX, bp.FootprintZ, Gap, LinePos, Math.Min(PlacementShapes.MaxRectangle, room)),
            DragShape.Wall => PlacementShapes.Wall(anchor, Pos, bp.FootprintX, bp.FootprintZ, LinePos, Math.Min(PlacementShapes.MaxWall, room)),
            _ => new ShapeSize(PlacementShapes.Line(anchor, Pos, bp.FootprintX, bp.FootprintZ, LinePos,
                Math.Clamp(_room.Max(), 1, PlacementShapes.MaxCount)), 1, false),
        };
        LineErr.Clear();
        foreach (var p in LinePos) LineErr.Add(Grid.Check(bp, p));
    }

    /// <summary>One Build order per valid ghost. A line goes to every builder in line order (anchor first), like successive
    /// shift-clicks; a rectangle or a wall is split among them (<see cref="PlacementShapes.Split"/>).</summary>
    private void CommitLine(UnitHandle[] builders, SimSnapshot snap)
    {
        _lineAnchor = null;
        var valid = new List<Vector2>(LinePos.Count);
        for (int i = 0; i < LinePos.Count; i++)
            if (LineErr[i] == PlacementError.None) valid.Add(LinePos[i]);
        LinePos.Clear();
        LineErr.Clear();
        if (valid.Count == 0 || _room.Sum() == 0) { _rejectFlashUntil = FrameClock.Time + 0.35; UiSounds.Error(); return; }
        var at = new Vector2[builders.Length];
        for (int e = 0; e < at.Length; e++)
            if (snap.TryGetUnit(builders[e].Index, builders[e].Generation, out var v)) at[e] = new Vector2(v.Pos.X, v.Pos.Z);
        foreach (var (engineers, copy, queue) in LineOrders(_shape, _dragQueues, at, valid, _room))
            SendBuild(engineers.Select(e => builders[e]).ToArray(), BpIndex, valid[copy], Heading, queue);
        UiSounds.Confirm();
        if (_dragQueues) _placedWithShift = true; // releasing Shift leaves placement mode, as after a shift-click
        else Cancel();
    }

    /// <summary>The Build orders of a released drag, in send order (pure). A line: every builder with room, every copy,
    /// always queued. A rectangle or wall: split among the builders; without Shift the first order of a builder replaces
    /// its queue.</summary>
    public static List<(int[] Builders, int Copy, bool Queue)> LineOrders(DragShape shape, bool dragQueues,
        Vector2[] builderPos, List<Vector2> copies, int[] room)
    {
        var res = new List<(int[], int, bool)>();
        if (shape == DragShape.Line)
        {
            for (int i = 0; i < copies.Count; i++) res.Add((PlacementShapes.LineBuilders(room, i).ToArray(), i, true));
            return res;
        }
        var started = new bool[builderPos.Length];
        foreach (var (copy, engineers) in PlacementShapes.Split(builderPos, copies, room))
        {
            // (Several engineers on one copy: the first of all.)
            bool queue = dragQueues || started[engineers[0]];
            foreach (int e in engineers) started[e] = true;
            res.Add((engineers.ToArray(), copy, queue));
        }
        return res;
    }

    private void SendBuild(UnitHandle[] builders, int bpIndex, Vector2 p, float heading, bool queue)
    {
        var order = Order.BuildAt(bpIndex, p, heading);
        ArmyCommands.Send(_ctx, builders, (army, units) => new IssueOrderCommand(army, units, order, queue));
        _ctx.Feedback.AddClickMarker(new Vector3(p.X, _ctx.Terrain.GetSurfaceHeight(p), p.Y), OrderType.Build);
    }

    /// <summary>Grid snap; deposit-bound structures snap to the nearest matching deposit near the cursor.</summary>
    public Vector2 SnapToCursor(UnitBlueprint bp, Vector2 cursor)
    {
        if (bp.Economy.RequiresMassDeposit || bp.Economy.RequiresHydroDeposit)
        {
            var type = bp.Economy.RequiresMassDeposit ? DepositType.Mass : DepositType.Hydrocarbon;
            float radius = MathF.Max(5f, MathF.Max(bp.FootprintX, bp.FootprintZ) * 1.5f) + _ctx.Camera.Distance * 0.03f;
            if (Grid.NearestDeposit(cursor, type, radius) is Deposit d) return OccupancyGrid.SnapStructure(bp, d.Pos);
        }
        return OccupancyGrid.SnapStructure(bp, cursor);
    }

    /// <summary>Adjacency preview against the army's structures (complete or being built) near the ghost.</summary>
    private AdjacencyPreviewResult? ComputeAdjacency(UnitBlueprint bp, Vector2 pos, SimSnapshot snap, int army)
    {
        if (!Rts.Sim.Systems.AdjacencyRules.Participates(bp)) return null;
        var near = new List<(int, UnitBlueprint, Vector2)>();
        foreach (int slot in _ctx.Snapshots.Poses!.Lists[UnitList.Structures])
        {
            ref var v = ref snap.At(slot);
            if (v.Army != army) continue;
            var ob = _ctx.Db[v.Bp];
            var p = new Vector2(v.Pos.X, v.Pos.Z);
            float rx = (bp.FootprintX + ob.FootprintX) * 0.5f + 1, rz = (bp.FootprintZ + ob.FootprintZ) * 0.5f + 1;
            if (MathF.Abs(p.X - pos.X) > rx || MathF.Abs(p.Y - pos.Y) > rz) continue;
            near.Add((snap.SlotToView[slot], ob, p));
        }
        var r = AdjacencyPreview.Compute(bp, pos, near);
        return r.IsEmpty ? null : r;
    }

    private static readonly Colour AdjReceive = new(120, 255, 150, 235), AdjGive = new(255, 215, 90, 235), AdjBoth = new(120, 230, 255, 235);

    private static Colour AdjColor(in AdjacencyLink l) =>
        !l.Gives.IsZero && !l.Receives.IsZero ? AdjBoth : l.Receives.IsZero ? AdjGive : AdjReceive;

    /// <summary>Outlines touching structures that exchange a bonus with the ghost and links them to it (no depth test).</summary>
    private void DrawAdjacency3D(UnitBlueprint bp)
    {
        if (Adjacency is not { } adj) return;
        float t = (float)FrameClock.Time;
        float y0 = _ctx.Terrain.GetSurfaceHeight(Pos) + bp.Visual.Size.Y * 0.35f;
        foreach (var l in adj.Links)
        {
            var col = AdjColor(l);
            DrawFootprintOutline(l.Bp, l.Pos, col);
            float y1 = _ctx.Terrain.GetSurfaceHeight(l.Pos) + l.Bp.Visual.Size.Y * 0.35f;
            var a = new Vector3(Pos.X, y0, Pos.Y);
            var b = new Vector3(l.Pos.X, y1, l.Pos.Y);
            Draw3D.Line(a, b, col);
            // A pulse travels the way the bonus flows (both ways: alternating).
            float k = (t * 1.2f) % 1f;
            bool toGhost = l.Gives.IsZero || (!l.Receives.IsZero && ((int)(t * 1.2f) & 1) == 1);
            var dot = toGhost ? Vector3.Lerp(b, a, k) : Vector3.Lerp(a, b, k);
            Draw3D.SphereEx(dot, 0.22f, 6, 6, col);
        }
    }

    /// <summary>2D summary next to the ghost (call after Draw3D.End).</summary>
    public void DrawOverlay()
    {
        if (!Active || !HasPos || LineActive || Adjacency is not { } adj) return;
        var lines = AdjacencyPreview.Summary(adj);
        if (lines.Count == 0) return;
        var bp = _ctx.Db[BpIndex];
        var anchor = new Vector3(Pos.X, _ctx.Terrain.GetSurfaceHeight(Pos) + bp.Visual.Size.Y, Pos.Y);
        var sp = Draw3D.WorldToScreen(anchor, _ctx.Camera.Camera);
        int fs = UI.Ui.F(12);
        float x = sp.X + UI.Ui.P(14), y = sp.Y - lines.Count * (fs + 2) - UI.Ui.P(4);
        foreach (var line in lines)
        {
            UI.Ui.TextShadow(line, x, y, fs, line.StartsWith("Adjacency") ? AdjReceive : AdjGive, true);
            y += fs + 2;
        }
    }

    // ------------------------------------------------------------------ drawing (inside Draw3D.Begin / End)

    private static readonly Colour OkFill = new(60, 230, 90, 120), OkLine = new(110, 255, 140, 230);
    private static readonly Colour BadFill = new(240, 60, 50, 130), BadLine = new(255, 90, 80, 240);
    private static readonly Colour PlannedFill = new(240, 210, 60, 60), PlannedLine = new(250, 220, 90, 200);

    /// <summary>Ghost of the structure being placed, plus queued build ghosts of the selected builders.</summary>
    public void DrawWorld(IReadOnlyList<UnitHandle> selected)
    {
        var snap = _ctx.Snapshots.Current;
        // GL state changes apply to the whole pending batch: flush before toggling.
        Draw3D.Flush();
        Draw3D.DisableBackfaceCulling();
        DrawQueuedGhosts(selected, snap);
        if (LineActive) DrawLine3D();
        else if (Active && HasPos)
        {
            var bp = _ctx.Db[BpIndex];
            bool ok = Error == PlacementError.None;
            bool flash = !ok && FrameClock.Time < _rejectFlashUntil && ((int)(FrameClock.Time * 16) & 1) == 0;
            DrawRangeRings(bp, Pos, ok ? new Colour(255, 120, 100, 160) : new Colour(255, 120, 100, 90));
            // The ghost is drawn on top of everything so it stays visible inside/behind other structures.
            Draw3D.Flush();
            Draw3D.DisableDepthTest();
            DrawFootprint(bp, Pos, Error);
            var fill = ok ? new Colour(120, 240, 140, 60) : new Colour(250, 90, 80, flash ? 150 : 70);
            var line = ok ? OkLine : BadLine;
            DrawGhostBox(bp, Pos, Heading, fill, line);
            DrawAdjacency3D(bp);
            Draw3D.Flush();
            Draw3D.EnableDepthTest();
        }
        Draw3D.Flush();
        Draw3D.EnableBackfaceCulling();
    }

    /// <summary>Ghosts of the drag: green = will be queued, red = blocked (skipped).</summary>
    private void DrawLine3D()
    {
        var bp = _ctx.Db[BpIndex];
        bool flash = FrameClock.Time < _rejectFlashUntil && ((int)(FrameClock.Time * 16) & 1) == 0;
        Draw3D.Flush();
        Draw3D.DisableDepthTest();
        for (int i = 0; i < LinePos.Count; i++)
        {
            bool ok = LineErr[i] == PlacementError.None;
            DrawFootprint(bp, LinePos[i], LineErr[i]);
            var fill = ok ? new Colour(120, 240, 140, 60) : new Colour(250, 90, 80, flash ? 150 : 70);
            DrawGhostBox(bp, LinePos[i], Heading, fill, ok ? OkLine : BadLine);
        }
        Draw3D.Flush();
        Draw3D.EnableDepthTest();
    }

    private void DrawQueuedGhosts(IReadOnlyList<UnitHandle> selected, SimSnapshot snap)
    {
        if (selected.Count == 0) return;
        int shown = 0;
        foreach (var h in selected)
        {
            if (!snap.TryGetUnit(h.Index, h.Generation, out var v)) continue;
            for (int o = 0; o < v.OrderCount && shown < 200; o++)
            {
                ref var ov = ref snap.Orders[v.OrderStart + o];
                if (ov.Type != OrderType.Build || (uint)ov.BlueprintIndex >= (uint)_ctx.Db.Count) continue;
                var bp = _ctx.Db[ov.BlueprintIndex];
                var p = new Vector2(ov.Pos.X, ov.Pos.Z);
                if (StructureExistsAt(snap, ov.BlueprintIndex, p)) continue;
                DrawFootprintOutline(bp, p, PlannedLine);
                DrawGhostBox(bp, p, 0, PlannedFill, PlannedLine, wireOnly: true);
                shown++;
            }
        }
    }

    private bool StructureExistsAt(SimSnapshot snap, int bpIndex, Vector2 p)
    {
        // Construction already started: the real structure is drawn by the unit renderer.
        if (_ctx.Db[bpIndex].IsMobile)
        {
            // Mobile units built in place (Fatboy) are not in the grid: look for the unfinished unit at the site.
            foreach (int slot in _ctx.Snapshots.Poses!.Lists[UnitList.Hurt])
            {
                ref var u = ref snap.At(slot);
                if (u.Bp == bpIndex && (u.Flags & UnitFlags.UnderConstruction) != 0
                    && Vector2.DistanceSquared(new Vector2(u.Pos.X, u.Pos.Z), p) < 4f) return true;
            }
            return false;
        }
        var (x0, z0, _, _) = OccupancyGrid.Footprint(_ctx.Db[bpIndex], p);
        Grid.Refresh(snap, _ctx.LocalArmy);
        return Grid.At(x0, z0) == PlacementGrid.Structure;
    }

    private float SurfaceY(float x, float z, bool naval) =>
        naval ? MathF.Max(_ctx.Terrain.VertexHeight((int)x, (int)z), _ctx.Terrain.WaterLevel) : _ctx.Terrain.VertexHeight((int)x, (int)z);

    private void DrawFootprint(UnitBlueprint bp, Vector2 pos, PlacementError err)
    {
        var (x0, z0, x1, z1) = OccupancyGrid.Footprint(bp, pos);
        bool naval = bp.HasAny(UnitCategory.Naval);
        const float lift = 0.07f;
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            var e = Grid.CellError(bp, x, z);
            if (err is PlacementError.NeedsMassDeposit or PlacementError.NeedsHydroDeposit) e = err;
            var col = e == PlacementError.None ? OkFill : e == PlacementError.Planned ? new Colour(240, 160, 40, 120) : BadFill;
            var a = new Vector3(x, SurfaceY(x, z, naval) + lift, z);
            var b = new Vector3(x + 1, SurfaceY(x + 1, z, naval) + lift, z);
            var c = new Vector3(x, SurfaceY(x, z + 1, naval) + lift, z + 1);
            var d = new Vector3(x + 1, SurfaceY(x + 1, z + 1, naval) + lift, z + 1);
            // Slightly inset cells so the grid is visible.
            const float k = 0.06f;
            a += new Vector3(k, 0, k); b += new Vector3(-k, 0, k); c += new Vector3(k, 0, -k); d += new Vector3(-k, 0, -k);
            Draw3D.Triangle(a, c, b, col);
            Draw3D.Triangle(b, c, d, col);
        }
        DrawFootprintOutline(bp, pos, err == PlacementError.None ? OkLine : BadLine);
    }

    private void DrawFootprintOutline(UnitBlueprint bp, Vector2 pos, Colour col)
    {
        var (x0, z0, x1, z1) = OccupancyGrid.Footprint(bp, pos);
        bool naval = bp.HasAny(UnitCategory.Naval);
        const float lift = 0.12f;
        Vector3 P(int x, int z) => new(x, SurfaceY(x, z, naval) + lift, z);
        for (int x = x0; x <= x1; x++)
        {
            Draw3D.Line(P(x, z0), P(x + 1, z0), col);
            Draw3D.Line(P(x, z1 + 1), P(x + 1, z1 + 1), col);
        }
        for (int z = z0; z <= z1; z++)
        {
            Draw3D.Line(P(x0, z), P(x0, z + 1), col);
            Draw3D.Line(P(x1 + 1, z), P(x1 + 1, z + 1), col);
        }
    }

    private void DrawGhostBox(UnitBlueprint bp, Vector2 pos, float heading, Colour fill, Colour line, bool wireOnly = false)
    {
        float y = bp.HasAny(UnitCategory.Naval) ? _ctx.Terrain.GetSurfaceHeight(pos) : _ctx.Terrain.GetHeight(pos);
        var size = bp.Visual.Size;
        Draw3D.PushMatrix();
        Draw3D.Translate(pos.X, y + size.Y * 0.5f, pos.Y);
        Draw3D.Rotate((MathF.PI * 0.5f - heading) * 180f / MathF.PI, 0, 1, 0);
        if (!wireOnly) Draw3D.CubeV(Vector3.Zero, size, fill);
        Draw3D.CubeWiresV(Vector3.Zero, size, line);
        if (!wireOnly)
        {
            // Facing marker (front = +Z in model space).
            var tip = new Vector3(0, -size.Y * 0.5f + 0.1f, size.Z * 0.5f + 0.9f);
            Draw3D.Line(new Vector3(0, -size.Y * 0.5f + 0.1f, size.Z * 0.5f), tip, line);
            Draw3D.Line(tip, tip + new Vector3(-0.4f, 0, -0.4f), line);
            Draw3D.Line(tip, tip + new Vector3(0.4f, 0, -0.4f), line);
        }
        Draw3D.PopMatrix();
    }

    private void DrawRangeRings(UnitBlueprint bp, Vector2 pos, Colour col)
    {
        float y = _ctx.Terrain.GetSurfaceHeight(pos) + 0.3f;
        foreach (var w in bp.Weapons)
            if (w.Range > 0) Draw3D.Circle(new Vector3(pos.X, y, pos.Y), w.Range, Vector3.UnitX, 90, col);
        if (bp.Intel.RadarRadius > 0)
            Draw3D.Circle(new Vector3(pos.X, y, pos.Y), bp.Intel.RadarRadius, Vector3.UnitX, 90, new Colour(90, 200, 230, 150));
        if (bp.Intel.SonarRadius > 0)
        {
            // Sonar: deeper blue, drawn twice (slightly apart) so it reads as a different ring from the radar.
            var sonar = new Colour(70, 120, 255, 170);
            Draw3D.Circle(new Vector3(pos.X, y, pos.Y), bp.Intel.SonarRadius, Vector3.UnitX, 90, sonar);
            Draw3D.Circle(new Vector3(pos.X, y, pos.Y), bp.Intel.SonarRadius - 0.35f, Vector3.UnitX, 90, sonar with { A = 90 });
        }
    }

    public string Hint()
    {
        if (!Active) return "";
        var bp = _ctx.Db[BpIndex];
        if (LineActive) return LineHint() is { } lh ? $"Place {bp.Name}: {lh}" : $"Place {bp.Name}";
        string s = $"Place {bp.Name}";
        if (HasPos && Error != PlacementError.None) s += "  —  " + PlacementGrid.Describe(Error);
        return s;
    }

    /// <summary>Cursor text while dragging: "3 × 4: 10 to build, 2 blocked (skipped) · cost · gap" (null = no drag).</summary>
    public string? LineHint()
    {
        if (!LineActive || LinePos.Count == 0) return null;
        if (_room.Sum() == 0) return PlacementShapes.QueueFull;
        int bad = 0;
        foreach (var e in LineErr) if (e != PlacementError.None) bad++;
        var ec = _ctx.Db[BpIndex].Economy;
        return PlacementShapes.Hint(_shape, _size, LinePos.Count - bad, bad, ec.BuildCostMass, ec.BuildCostEnergy, Gap, Hotkeys.BuildGap.Keys.Length > 0 ? Hotkeys.BuildGap.Label : "");
    }
}
