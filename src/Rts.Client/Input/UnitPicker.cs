using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Sim.Data;
using Rts.Sim.Snapshot;

namespace Rts.Client.Input;

/// <summary>
/// (R1) The unit under the cursor. The units are projected in C#, once per snapshot, camera and window size (so at most once a frame,
/// however many callers ask), and every question walks the projected list: raylib's <c>GetWorldToScreen</c> cost three native calls per
/// unit and per caller. A unit answers within its own radius on the screen, never less than <see cref="MinRadiusPx"/>; the nearest
/// centre wins, the first unit on a tie. A point behind the camera is no answer (raylib's function mirrors it onto the screen): the
/// unit is left out, or keeps the least radius when only its edge is behind.
/// </summary>
public sealed class UnitPicker
{
    public const float MinRadiusPx = 10f;

    private struct Spot { public Vector2 At; public float Radius; public int Unit; }

    private Spot[] _spots = new Spot[256];
    private int _count;
    // The key of the list. Snapshots are pooled: the same object comes back with other content, so its publishing time is in the key.
    private SimSnapshot? _snap;
    private long _stamp;
    private Camera3D _cam;
    private int _w, _h;

    /// <summary>Times the list was built (tests).</summary>
    public int Builds { get; private set; }

    /// <summary>Index in <c>snap.Units</c> of the unit under <paramref name="mouse"/>, -1 = none.</summary>
    public int Pick(SimSnapshot snap, BlueprintDb db, in Camera3D cam, int w, int h, Vector2 mouse)
    {
        using var _ = LoopTimer.Time(UnitLoop.Picking);
        if (snap != _snap || snap.PublishedAt != _stamp || w != _w || h != _h || !Same(cam, _cam)) Build(snap, db, cam, w, h);
        float best = float.MaxValue;
        int result = -1;
        foreach (ref readonly var s in _spots.AsSpan(0, _count))
        {
            float d = Vector2.Distance(s.At, mouse);
            if (d < s.Radius && d < best) { best = d; result = s.Unit; }
        }
        return result;
    }

    private void Build(SimSnapshot snap, BlueprintDb db, in Camera3D cam, int w, int h)
    {
        (_snap, _stamp, _cam, _w, _h) = (snap, snap.PublishedAt, cam, w, h);
        Builds++;
        _count = 0;
        if (_spots.Length < snap.UnitCount) _spots = new Spot[Math.Max(snap.UnitCount, _spots.Length * 2)];
        var proj = OrderOverlay.ScreenProjector.From(cam, w, h);
        for (int k = 0; k < snap.UnitCount; k++)
        {
            ref var v = ref snap.Units[k];
            var bp = db[v.Bp];
            var center = v.Pos + new Vector3(0, bp.Visual.Size.Y * 0.5f, 0);
            if (!proj.Project(center, out var at)) continue;
            float r = MathF.Max(bp.Radius, bp.Visual.Size.X * 0.5f);
            float px = proj.Project(center + new Vector3(r, 0, 0), out var edge) ? Vector2.Distance(at, edge) : 0f;
            _spots[_count++] = new Spot { At = at, Radius = MathF.Max(MinRadiusPx, px), Unit = k };
        }
    }

    private static bool Same(in Camera3D a, in Camera3D b) =>
        a.Position == b.Position && a.Target == b.Target && a.Up == b.Up && a.FovY == b.FovY && a.Projection == b.Projection;
}
