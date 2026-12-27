using System.Numerics;
using Rts.Platform;
using Rts.Client.Input;
using Rts.Client.UI;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Rendering;

/// <summary>
/// (I3) The order queue overlay, drawn in screen space after the 3D scene (2D pass, under the strategic icons and the
/// HUD): for every selected unit a terrain-following polyline from the unit through its queued orders (2-3 px wide,
/// coloured by order), an <see cref="OrderGlyphs"/> glyph at each order point (deduplicated per 8 px cell), a translucent
/// footprint for each queued build, the closing leg of a patrol loop, and for selected factories the rally line ending
/// in a flag. Shift held (or <see cref="ForceShift"/>) = also the queues of the local army's units in view, dimmer.
/// Cost bound: <see cref="Budget"/> caps the legs and segments per frame (pure, tested); projection is done in C# with
/// one view-projection matrix per frame (<see cref="ScreenProjector"/>) instead of a raylib call per point.
/// </summary>
public static class OrderOverlay
{
    /// <summary>Per-frame caps: order legs, line segments, glyphs.</summary>
    public const int MaxLegs = 1200, MaxSegments = 5000, MaxGlyphs = 600;
    /// <summary>Screenshot hook (--ui-orders): draw as if Shift were held.</summary>
    public static bool ForceShift;

    /// <summary>World → window pixels with one view-projection matrix (same maths as Draw3D.WorldToScreen). Pure.</summary>
    public readonly struct ScreenProjector
    {
        private readonly Matrix4x4 _vp;
        private readonly float _w, _h;
        public ScreenProjector(Matrix4x4 viewProj, float w, float h) { _vp = viewProj; _w = w; _h = h; }

        public static ScreenProjector From(Vector3 position, Vector3 target, Vector3 up, float fovYDeg, float w, float h)
        {
            var view = Matrix4x4.CreateLookAt(position, target, up);
            var proj = Matrix4x4.CreatePerspectiveFieldOfView(fovYDeg * MathF.PI / 180f, w / MathF.Max(1f, h), 0.05f, 5000f);
            return new ScreenProjector(view * proj, w, h);
        }

        public static ScreenProjector From(Camera3 c, float w, float h) => From(c.Position, c.Target, c.Up, c.FovY, w, h);

        /// <summary>False when the point is behind the camera.</summary>
        public bool Project(Vector3 p, out Vector2 s)
        {
            var clip = Vector4.Transform(new Vector4(p, 1f), _vp);
            if (clip.W <= 1e-4f) { s = default; return false; }
            s = new Vector2((clip.X / clip.W + 1f) * 0.5f * _w, (1f - clip.Y / clip.W) * 0.5f * _h);
            return true;
        }

        /// <summary>For everything within <paramref name="near"/> world units of <paramref name="p"/>: a point one unit from it is at most
        /// <paramref name="perUnit"/> pixels from <paramref name="s"/> (the place of p), infinite where the plane of the camera may lie
        /// between. False when all of it is behind the camera.</summary>
        public bool ProjectAround(Vector3 p, float near, out Vector2 s, out float perUnit)
        {
            var clip = Vector4.Transform(new Vector4(p, 1f), _vp);
            (s, perUnit) = (default, float.PositiveInfinity);
            if (clip.W <= -near) return false;
            if (clip.W <= near + 1e-3f) return true;
            // From the centre: a step d on the screen's plane moves the point by focal * d / depth, one in depth by its own distance * d / depth.
            var fromCentre = new Vector2(clip.X * _w, -clip.Y * _h) * (0.5f / clip.W);
            float focal = new Vector3(_vp.M12, _vp.M22, _vp.M32).Length() * _h * 0.5f;
            s = fromCentre + new Vector2(_w, _h) * 0.5f;
            perUnit = MathF.Sqrt(focal * focal + fromCentre.LengthSquared()) / (clip.W - near);
            return true;
        }

        /// <summary>Pixels per world unit at <paramref name="p"/> (screen radius of a unit = radius × this).</summary>
        public float PixelsPerUnit(Vector3 p, Vector3 cameraRight)
            => Project(p, out var a) && Project(p + cameraRight, out var b) ? Vector2.Distance(a, b) : 0f;

        public bool OnScreen(Vector2 s, float margin) => s.X >= -margin && s.Y >= -margin && s.X <= _w + margin && s.Y <= _h + margin;
    }

    /// <summary>Line budget of one frame (pure): each leg asks for its segments and gets what is left.</summary>
    public struct Budget(int maxLegs, int maxSegments)
    {
        public int Legs, Segments;
        public readonly int MaxLegs = maxLegs, MaxSegments = maxSegments;

        /// <summary>Segments granted to a leg that wants <paramref name="wanted"/> (0 = skip it: legs or segments used up).</summary>
        public int Take(int wanted)
        {
            if (Legs >= MaxLegs || Segments >= MaxSegments || wanted <= 0) return 0;
            int n = Math.Min(wanted, MaxSegments - Segments);
            Legs++;
            Segments += n;
            return n;
        }
    }

    /// <summary>Segments of a terrain-following leg (pure): one per <paramref name="step"/> world units, at most one per
    /// 12 screen pixels, 1..48.</summary>
    public static int Subdivisions(float worldDist, float screenLen, float step)
        => Math.Clamp(Math.Min((int)(worldDist / MathF.Max(0.5f, step)) + 1, (int)(screenLen / 12f) + 1), 1, 48);

    /// <summary>World step between terrain samples at a camera distance (pure).</summary>
    public static float StepFor(float cameraDistance) => MathF.Max(2f, cameraDistance / 30f);

    private static readonly HashSet<long> GlyphCells = new();
    private static Budget _budget;
    private static int _glyphs;
    private static ScreenProjector _pj;
    private static float _lineW, _step, _glyphS;
    private static GameContext _ctx = null!;

    /// <summary>2D pass, after the scene composite. <paramref name="shift"/> = also the local army's queues in view.</summary>
    public static void DrawScreen(GameContext ctx, SlotSet selected, SelectionController sel, SimSnapshot cur, float alpha, bool shift)
    {
        shift |= ForceShift;
        if (sel.Selected.Count == 0 && !shift) return;
        _ctx = ctx;
        float w = GameWindow.Width(), h = GameWindow.Height();
        _pj = ScreenProjector.From(ctx.Camera.Camera, w, h);
        _budget = new Budget(MaxLegs, MaxSegments);
        _glyphs = 0;
        GlyphCells.Clear();
        _lineW = Math.Clamp(2.5f * Ui.S, 2f, 3f);
        _glyphS = Ui.P(7);
        _step = StepFor(ctx.Camera.Distance);
        foreach (var hd in sel.Selected)
            if (cur.TryGetUnit(hd.Index, hd.Generation, out var v)) DrawUnit(cur, alpha, v, 1f);
        if (!shift || ctx.LocalArmy < 0) return;
        using (LoopTimer.Time(UnitLoop.OrdersShift)) // (R1)
        foreach (int slot in ctx.Snapshots.Poses!.Lists[UnitList.Ordered])
        {
            ref var v = ref cur.At(slot);
            if (v.Army != ctx.LocalArmy || selected.Contains(slot)) continue;
            if (!_pj.Project(v.Pos, out var s) || !_pj.OnScreen(s, 40)) continue;
            DrawUnit(cur, alpha, v, 0.45f);
            if (_budget.Legs >= MaxLegs || _budget.Segments >= MaxSegments) break;
        }
    }

    private static void DrawUnit(SimSnapshot cur, float alpha, in UnitView v, float dim)
    {
        if (v.OrderCount == 0) return;
        var bp = _ctx.Db[v.Bp];
        bool rally = !bp.IsMobile && bp.Has(UnitCategory.Factory);
        var pos = _ctx.Snapshots.Poses!.PlaceAt(v.Index, alpha);
        var last = new Vector2(pos.X, pos.Z);
        Vector2? patrolStart = null;
        byte a = (byte)(215 * dim);
        for (int o = 0; o < v.OrderCount; o++)
        {
            ref var ov = ref cur.Orders[v.OrderStart + o];
            var g = OrderGlyphs.For(ov.Type);
            if (rally && ov.Type == OrderType.Move && o == v.OrderCount - 1) g = OrderGlyph.Rally;
            var p = new Vector2(ov.Pos.X, ov.Pos.Z);
            var col = ColorUtil.WithAlpha(OrderGlyphs.ColorOf(g), a);
            if (ov.Type == OrderType.Build && (o > 0 || v.WorkMode != BuilderMode.Build)) Footprint(ov.BlueprintIndex, p, dim);
            Leg(last, p, col);
            if (ov.Type == OrderType.Patrol) patrolStart ??= ov.Aux != Vector2.Zero ? ov.Aux : last;
            Glyph(g, p, ColorUtil.WithAlpha(col, (byte)(255 * dim)));
            last = p;
        }
        if (patrolStart is Vector2 ps && Vector2.DistanceSquared(ps, last) > 1f)
            Leg(last, ps, ColorUtil.WithAlpha(OrderGlyphs.PatrolCol, (byte)(120 * dim)));
    }

    private static Vector3 Ground(Vector2 q) => new(q.X, _ctx.Terrain.GetSurfaceHeight(q) + 0.35f, q.Y);

    private static void Leg(Vector2 a, Vector2 b, Colour col)
    {
        bool okA = _pj.Project(Ground(a), out var sa), okB = _pj.Project(Ground(b), out var sb);
        if (!okA && !okB) return;
        if (okA && okB && !SegmentMayShow(sa, sb)) return;
        int n = _budget.Take(Subdivisions(Vector2.Distance(a, b), okA && okB ? Vector2.Distance(sa, sb) : 4096f, _step));
        if (n == 0) return;
        Vector2 prevS = sa;
        bool prevOk = okA;
        for (int k = 1; k <= n; k++)
        {
            Vector2 s = sb;
            bool ok = k == n ? okB : _pj.Project(Ground(Vector2.Lerp(a, b, k / (float)n)), out s);
            if (ok && prevOk) Draw2D.LineEx(prevS, s, _lineW, col);
            prevS = s;
            prevOk = ok;
        }
    }

    /// <summary>False when both ends are beyond the same screen edge.</summary>
    private static bool SegmentMayShow(Vector2 a, Vector2 b)
    {
        float w = GameWindow.Width(), h = GameWindow.Height();
        return !(a.X < 0 && b.X < 0 || a.Y < 0 && b.Y < 0 || a.X > w && b.X > w || a.Y > h && b.Y > h);
    }

    private static void Glyph(OrderGlyph g, Vector2 p, Colour col)
    {
        if (g == OrderGlyph.None || _glyphs >= MaxGlyphs) return;
        if (!_pj.Project(Ground(p), out var s) || !_pj.OnScreen(s, 10)) return;
        long key = ((long)(int)(s.X / 8f) << 36) ^ ((long)(int)(s.Y / 8f) << 8) ^ (long)g;
        if (!GlyphCells.Add(key)) return;
        _glyphs++;
        OrderGlyphs.DrawShadowed(g, s + new Vector2(0, -_glyphS * 0.2f), _glyphS, col);
    }

    /// <summary>Translucent footprint of a queued build, its corners on the ground.</summary>
    private static void Footprint(int bpIndex, Vector2 p, float dim)
    {
        if ((uint)bpIndex >= (uint)_ctx.Db.Count) return;
        var (x0, z0, x1, z1) = OccupancyGrid.Footprint(_ctx.Db[bpIndex], p);
        if (!_pj.Project(Ground(new Vector2(x0, z0)), out var a) || !_pj.Project(Ground(new Vector2(x1 + 1, z0)), out var b)
            || !_pj.Project(Ground(new Vector2(x1 + 1, z1 + 1)), out var c) || !_pj.Project(Ground(new Vector2(x0, z1 + 1)), out var d)) return;
        var fill = ColorUtil.WithAlpha(OrderGlyphs.BuildCol, (byte)(55 * dim));
        Quad(a, b, c, d, fill);
        var line = ColorUtil.WithAlpha(OrderGlyphs.BuildCol, (byte)(190 * dim));
        Draw2D.LineEx(a, b, 1.5f, line); Draw2D.LineEx(b, c, 1.5f, line);
        Draw2D.LineEx(c, d, 1.5f, line); Draw2D.LineEx(d, a, 1.5f, line);
    }

    /// <summary>A filled screen quad in either winding (raylib wants counter-clockwise triangles).</summary>
    public static void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Colour col)
    {
        float cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (cross < 0) { Draw2D.Triangle(a, b, c, col); Draw2D.Triangle(a, c, d, col); }
        else { Draw2D.Triangle(a, c, b, col); Draw2D.Triangle(a, d, c, col); }
    }
}
