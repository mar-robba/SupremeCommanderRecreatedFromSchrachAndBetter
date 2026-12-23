using System.Numerics;
using Rts.Platform;
using Rts.Client.Rendering;
using Rts.Client.ShaderData;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Input;

/// <summary>
/// (R1, R3) The unit under the cursor, where it is DRAWN: between its places at the two ticks. A unit answers within its own radius on the
/// screen, never less than <see cref="MinRadiusPx"/>; the nearest centre wins, the first unit on a tie. A point behind the camera is no
/// answer (raylib's function mirrors it onto the screen): the unit is left out, or keeps the least radius when only its edge is behind.
/// <list type="bullet">
/// <item>All units are projected once per snapshot, camera and window size, however many callers ask and at whatever part of the tick.</item>
/// <item>That list holds the tick's place and a <see cref="Spot.Reach"/>: how far from it, at most, the unit can answer during the tick (its
/// way on the screen and its radius). Only those with the mouse inside their reach are placed at the frame's part of the tick and judged.</item>
/// </list>
/// </summary>
public sealed class UnitPicker
{
    public const float MinRadiusPx = 10f;

    private struct Spot { public Vector2 At; public float Reach; public int Unit; }

    private Spot[] _spots = new Spot[256];
    private int _count;
    private (float Up, float R)[] _size = []; // by blueprint
    private OrderOverlay.ScreenProjector _proj;
    // The key of the list. Snapshots are pooled: the same object comes back with other content, so its publishing time is in the key.
    private SimSnapshot? _snap;
    private long _stamp;
    private Camera3 _cam;
    private int _w, _h;

    /// <summary>Times the list was built, units judged at their drawn place (tests).</summary>
    public int Builds { get; private set; }
    public int Judged { get; private set; }

    /// <summary>Index in <c>snap.Units</c> of the unit under <paramref name="mouse"/>, -1 = none. <paramref name="poses"/> = the table of
    /// <paramref name="snap"/>, <paramref name="alpha"/> = the part of the tick that is drawn.</summary>
    public int Pick(SimSnapshot snap, BlueprintDb db, PoseTable poses, float alpha, in Camera3 cam, int w, int h, Vector2 mouse)
    {
        using var _ = LoopTimer.Time(UnitLoop.Picking);
        if (snap != _snap || snap.PublishedAt != _stamp || w != _w || h != _h || !Same(cam, _cam)) Build(snap, db, poses, cam, w, h);
        float best = float.MaxValue;
        int result = -1;
        foreach (ref readonly var s in _spots.AsSpan(0, _count))
        {
            if (!(Vector2.DistanceSquared(s.At, mouse) < s.Reach * s.Reach)) continue;
            Judged++;
            ref var v = ref snap.Units[s.Unit];
            if (!Measure(db[v.Bp], poses.PlaceAt(v.Index, alpha), out var at, out float radius)) continue;
            float d = Vector2.Distance(at, mouse);
            if (d < radius && d < best) { best = d; result = s.Unit; }
        }
        return result;
    }

    private void Build(SimSnapshot snap, BlueprintDb db, PoseTable poses, in Camera3 cam, int w, int h)
    {
        (_snap, _stamp, _cam, _w, _h) = (snap, snap.PublishedAt, cam, w, h);
        Builds++;
        _count = 0;
        if (_spots.Length < snap.UnitCount) _spots = new Spot[Math.Max(snap.UnitCount, _spots.Length * 2)];
        _proj = OrderOverlay.ScreenProjector.From(cam, w, h);
        if (_size.Length != db.Count) _size = Array.ConvertAll([.. Enumerable.Range(0, db.Count)], i => SizeOf(db[i]));
        ReadOnlySpan<UnitRow> before = poses.Before, now = poses.Now;
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref readonly var v = ref snap.Units[k];
            ref readonly var row = ref now[v.Index];
            var (up, r) = _size[v.Bp];
            float way = (row.Flags & UnitRow.NoPreviousPose) != 0 ? 0 : Vector3.Distance(before[v.Index].Position, row.Position);
            if (!_proj.ProjectAround(row.Position + new Vector3(0, up, 0), way + r, out var at, out float perUnit)) continue;
            // Its centre is within the way of the tick's place, its edge within r more: so the radius on the screen is less than both ways and r.
            float reach = perUnit == float.PositiveInfinity ? perUnit : way * perUnit + MathF.Max(MinRadiusPx, (2 * way + r) * perUnit) + 1;
            _spots[_count++] = new Spot { At = at, Reach = reach, Unit = k };
        }
    }

    /// <summary>From the place to the centre, and the radius.</summary>
    private static (float Up, float R) SizeOf(UnitBlueprint bp) => (bp.Visual.Size.Y * 0.5f, MathF.Max(bp.Radius, bp.Visual.Size.X * 0.5f));

    /// <summary>Centre and radius on the screen of a unit that stands at <paramref name="place"/>; false = behind the camera.</summary>
    private bool Measure(UnitBlueprint bp, Vector3 place, out Vector2 at, out float radius)
    {
        var (up, r) = SizeOf(bp);
        var center = place + new Vector3(0, up, 0);
        radius = MinRadiusPx;
        if (!_proj.Project(center, out at)) return false;
        if (_proj.Project(center + new Vector3(r, 0, 0), out var edge))
            radius = MathF.Max(MinRadiusPx, Vector2.Distance(at, edge));
        return true;
    }

    private static bool Same(in Camera3 a, in Camera3 b) =>
        a.Position == b.Position && a.Target == b.Target && a.Up == b.Up && a.FovY == b.FovY && a.Projection == b.Projection;
}

/// <summary>(R3) Which units of the snapshot lie on a part of the screen, by the place they are drawn at: box selection, double-click,
/// the "on screen" selection keys. Asked on a click or a key, not every frame. A unit behind the camera is on no part of it.</summary>
public readonly struct ScreenSelection(SimSnapshot snap, PoseTable poses, float alpha, OrderOverlay.ScreenProjector projector)
{
    public static ScreenSelection Of(GameContext ctx) => new(ctx.Snapshots.Current, ctx.Snapshots.Poses!, ctx.Snapshots.Alpha,
        OrderOverlay.ScreenProjector.From(ctx.Camera.Camera, GameWindow.Width(), GameWindow.Height()));

    public bool OnScreen(in UnitView v) => projector.Project(poses.PlaceAt(v.Index, alpha), out var s) && projector.OnScreen(s, 0);

    /// <summary>Adds the units of a blueprint and an army that are on the screen.</summary>
    public void AddType(List<UnitHandle> selected, int bp, int army)
    {
        var have = new SlotSet();
        have.Fill(snap, selected);
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var u = ref snap.Units[k];
            if (u.Army == army && u.Bp == bp && !have.Contains(u.Index) && OnScreen(in u)) selected.Add(new UnitHandle(u.Index, u.Gen));
        }
    }

    /// <summary>Adds the units in the box of the armies that <paramref name="controls"/> names: the mobile ones, or the structures when
    /// there is no mobile one (as in SupCom).</summary>
    public void AddBox(List<UnitHandle> selected, RectF box, BlueprintDb db, Func<int, bool> controls)
    {
        SlotSet have = new(), mobiles = new(), structures = new();
        have.Fill(snap, selected);
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var v = ref snap.Units[k];
            if (controls(v.Army) && projector.Project(poses.PlaceAt(v.Index, alpha), out var s) && RectF.Contains(s, box))
                (db[v.Bp].IsMobile ? mobiles : structures).Add(v.Index);
        }
        var picked = mobiles.Next(0) >= 0 ? mobiles : structures;
        for (int slot = picked.Next(0); slot >= 0; slot = picked.Next(slot + 1))
            if (!have.Contains(slot)) selected.Add(new UnitHandle(slot, snap.At(slot).Gen));
    }
}
