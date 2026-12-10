using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.World;

namespace Rts.Sim.Systems;

/// <summary>
/// (E6) A moving formation: the virtual leader of one layer of a group Move / AttackMove (GAP2-20 "virtual entity").
/// Plain saved fields (rule 9); the list lives in <c>PathService.Formations</c>. An old save or replay has none: its
/// groups move as today's pace groups.
/// </summary>
public sealed class FormationLeader
{
    public int GroupId;
    public MotionLayer Layer;
    public OrderType Type;
    /// <summary>The order's target (its Pos): a member whose current order has another target has left the formation.</summary>
    public Vector2 Target;
    /// <summary>The final facing (unit vector).</summary>
    public Vector2 Fwd;
    /// <summary>Members (unit indices), the lead first, then front to back, left to right.</summary>
    public readonly List<int> Members = new();
    /// <summary>Per member, its box slot in the final frame: X = to the right, Y = forward (from the target).</summary>
    public readonly List<Vector2> Local = new();
    /// <summary>The leader's path (copied from the lead's first path; empty while it waits for it).</summary>
    public readonly List<Vector2> Path = new();
    public int PathIdx;
    /// <summary>Leader pose and speed (world units per second).</summary>
    public Vector2 Pos;
    public float Heading, Speed;
    /// <summary>Column fold: 0 = the box; else the way ahead is only this many slots wide: the members leave their slots
    /// and file through behind each other on their own paths (E5's crowd steering) while the leader goes on, and take
    /// their slots again after the narrow way. <see cref="Spacing"/> = the largest member's slot pitch.</summary>
    public int Cols;
    public float Spacing, BoxWidth;
    /// <summary>Ticks waiting for the lead's path.</summary>
    public int WaitTicks;
    /// <summary>Folded: the distance the leader has moved since the way (from the leader on) was last narrower than the
    /// columns; it unfolds after its depth + 2 slots (the tail is out of the narrow way before the slots come back).</summary>
    public float OpenDist;
    /// <summary>Distance the leader moved since it last unfolded (it does not wait for stragglers until it has cleared
    /// the narrow way by its own depth: the tail must get out first).</summary>
    public float Clear = 1e9f;
    /// <summary>Depth of the box (front row to back row).</summary>
    public float Depth;
    /// <summary>0 = waiting for the lead's path, 1 = moving, 2 = done (removed).</summary>
    public byte Stage;
    /// <summary>An attack-move member is engaging: the leader holds; on release it counts a re-form.</summary>
    public bool Held;
}

public static partial class MovementSystem
{
    /// <summary>A member steers to its slot when it is this close (and the slot and the way to it fit), else it follows its path.</summary>
    public const float SlotFollowRange = 8f;
    /// <summary>Slot error (world units) above which the leader slows (none at <see cref="FormLagFree"/>, down to
    /// <see cref="FormMinPace"/> x its speed at + <see cref="FormLagSpan"/>: it crawls on, so stragglers catch up and the
    /// formation never parks in front of a choke's exit).</summary>
    public const float FormLagFree = 2.5f, FormLagSpan = 5f, FormMinPace = 0.3f;
    /// <summary>Members farther than this from their slot do not slow the leader (they catch up along their path).</summary>
    public const float FormLagIgnore = 24f;
    /// <summary>Slot steering gain (1 / s): velocity = leader velocity + gain x (slot - position).</summary>
    public const float SlotGain = 1f;
    /// <summary>A member far ahead of its slot follows its own path at this fraction of the leader's speed.</summary>
    public const float AheadPace = 0.8f;

    /// <summary>(E6) Layers that move in formation (ships keep their own hull motion).</summary>
    private static bool FormsUp(UnitBlueprint bp) =>
        Groupable(bp) && bp.Movement.Layer is MotionLayer.Land or MotionLayer.Hover or MotionLayer.Amphibious && !Naval.NavalMotion.IsNaval(bp);

    /// <summary>(E6) After <see cref="AssignGroup"/> for a new (not queued) group Move / AttackMove: one leader per layer
    /// with two members or more. <paramref name="offsets"/> = the members' slots (box or line), <paramref name="facing"/>
    /// = the final facing. SEQUENTIAL (command phase).</summary>
    public static void BeginFormation(SimWorld w, List<int> units, Vector2[] offsets, in Order order, Vector2 facing)
    {
        if (order.Type is not (OrderType.Move or OrderType.AttackMove) || units.Count < 2) return;
        var fwd = DMath.LengthSquared(facing) > 1e-6f ? DMath.Normalize(facing) : Formations.Facing(w, units, order.Pos);
        var right = new Vector2(-fwd.Y, fwd.X);
        Span<MotionLayer> layers = [MotionLayer.Land, MotionLayer.Hover, MotionLayer.Amphibious];
        foreach (var layer in layers)
        {
            var idx = new List<int>();
            for (int k = 0; k < units.Count; k++)
            {
                int i = units[k];
                var bp = w.BpOf(i);
                if (bp.Movement.Layer == layer && FormsUp(bp) && w.Units.Move[i].GroupId != 0) idx.Add(k);
            }
            if (idx.Count < 2) continue;
            var f = new FormationLeader { GroupId = w.Units.Move[units[idx[0]]].GroupId, Layer = layer, Type = order.Type, Target = order.Pos, Fwd = fwd };
            var loc = new (Vector2 l, int i)[idx.Count];
            float maxR = 0.5f, minX = float.MaxValue, maxX = float.MinValue;
            for (int k = 0; k < idx.Count; k++)
            {
                var off = offsets[idx[k]];
                loc[k] = (new Vector2(DMath.Dot(off, right), DMath.Dot(off, fwd)), units[idx[k]]);
                maxR = MathF.Max(maxR, w.BpOf(units[idx[k]]).Radius);
                minX = MathF.Min(minX, loc[k].l.X);
                maxX = MathF.Max(maxX, loc[k].l.X);
            }
            // Front to back (rows), left to right, then index.
            Array.Sort(loc, (a, b) =>
            {
                int c = MathF.Round(b.l.Y * 4f).CompareTo(MathF.Round(a.l.Y * 4f));
                if (c == 0) c = a.l.X.CompareTo(b.l.X);
                return c != 0 ? c : a.i.CompareTo(b.i);
            });
            // The lead: the front row's most central member.
            int lead = 0;
            for (int k = 1; k < loc.Length && MathF.Round(loc[k].l.Y * 4f) == MathF.Round(loc[0].l.Y * 4f); k++)
                if (MathF.Abs(loc[k].l.X) < MathF.Abs(loc[lead].l.X)) lead = k;
            f.Members.Add(loc[lead].i);
            f.Local.Add(loc[lead].l);
            for (int k = 0; k < loc.Length; k++)
                if (k != lead) { f.Members.Add(loc[k].i); f.Local.Add(loc[k].l); }
            f.Spacing = maxR * 2f + Formations.Gap;
            f.BoxWidth = maxX - minX + f.Spacing;
            f.Depth = loc[0].l.Y - loc[^1].l.Y;
            w.Paths.Formations.Add(f);
        }
    }

    /// <summary>(E6) Moves every formation's leader one tick and writes its members' slot targets. SEQUENTIAL, after
    /// <see cref="ComputeGroupPace"/>, before the parallel steps (which only read the slot arrays).</summary>
    private static void UpdateFormations(SimWorld w)
    {
        var paths = w.Paths;
        var list = paths.Formations;
        if (list.Count == 0) return;
        var u = w.Units;
        int cap = u.Pos.Length;
        if (paths.SlotTick == null || paths.SlotTick.Length < cap)
        {
            paths.SlotTick = new int[cap];
            paths.SlotTarget = new Vector2[cap];
            paths.SlotVel = new Vector2[cap];
        }
        bool removeAny = false;
        foreach (var f in list)
        {
            if (!StepLeader(w, f, LayerSync(list, f))) { f.Stage = 2; removeAny = true; }
        }
        if (removeAny) list.RemoveAll(f => f.Stage == 2);
    }

    /// <summary>A group split per layer has one leader per layer, each starting at its own lead: a leader nearer its
    /// path's end than the farthest one goes at most that one's last speed x their remaining ways' ratio, so the layers
    /// arrive together. <see cref="float.MaxValue"/> (no cap) for a group with one layer and for the farthest leader.</summary>
    private static float LayerSync(List<FormationLeader> list, FormationLeader f)
    {
        if (f.Stage != 1) return float.MaxValue;
        float mine = -1, most = 0, mostSpeed = 0;
        foreach (var o in list)
        {
            if (o.GroupId != f.GroupId || o.Stage != 1) continue;
            float rem = 0;
            for (int k = o.PathIdx; k < o.Path.Count - 1; k++) rem += DMath.Distance(k == o.PathIdx ? o.Pos : o.Path[k], o.Path[k + 1]);
            if (o == f) mine = rem;
            if (rem > most) { most = rem; mostSpeed = o.Speed; }
        }
        return most > 1f && mine >= 0 && mine < most ? mostSpeed * mine / most : float.MaxValue;
    }

    /// <summary>True while the member still executes this formation's order.</summary>
    private static bool InFormation(SimWorld w, FormationLeader f, int i)
    {
        var u = w.Units;
        if (!u.IsActive(i) || u.Move[i].GroupId != f.GroupId) return false;
        var q = u.Orders[i];
        return !q.IsEmpty && q.Current.Type == f.Type && q.Current.Pos == f.Target;
    }

    /// <summary>One leader tick; false when the formation is over (no member left, or the leader arrived).</summary>
    private static bool StepLeader(SimWorld w, FormationLeader f, float sync)
    {
        var u = w.Units;
        var paths = w.Paths;
        const float dt = SimWorld.Dt;
        int active = 0;
        float minSpeed = float.MaxValue;
        bool engaged = false;
        for (int k = 0; k < f.Members.Count; k++)
        {
            int i = f.Members[k];
            if (!InFormation(w, f, i)) continue;
            active++;
            var bp = w.BpOf(i);
            minSpeed = MathF.Min(minSpeed, MathF.Max(0.1f, bp.Movement.MaxSpeed));
            if (f.Type == OrderType.AttackMove && OrderSystem.AnyWeaponEngaged(u, i, bp)) engaged = true;
        }
        if (active < 2) return false;
        if (paths.Groups.TryGetValue(f.GroupId, out var gp)) minSpeed = MathF.Min(minSpeed, gp.MinSpeed); // one pace for every layer

        if (f.Stage == 0)
        {
            // The leader's path: the lead's first path (or a straight line when none comes).
            int lead = f.Members[0];
            if (!InFormation(w, f, lead)) return false;
            ref var mv = ref u.Move[lead];
            var pts = paths.PathOf(lead);
            bool ready = !mv.RepathRequested && pts.Length > 0;
            if (!ready && ++f.WaitTicks < 20) return true;
            f.Path.Add(u.Pos[lead]);
            if (ready) for (int k = Math.Min(mv.PathIndex, pts.Length - 1); k < pts.Length; k++) f.Path.Add(pts[k]);
            var end = w.Terrain.Clamp(f.Target + f.Fwd * f.Local[0].Y + new Vector2(-f.Fwd.Y, f.Fwd.X) * f.Local[0].X);
            if (!mv.PathToNearest && DMath.DistanceSquared(f.Path[^1], end) > 1e-4f) f.Path.Add(end);
            f.Pos = f.Path[0];
            f.PathIdx = 0;
            f.Heading = u.Heading[lead];
            if (f.Path.Count > 1 && DMath.DistanceSquared(f.Path[1], f.Pos) > 1e-4f) f.Heading = DMath.HeadingOf(f.Path[1] - f.Pos);
            f.Stage = 1;
            Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FormationFormed);
        }

        // Hold while an attack-move member fights; re-form after.
        if (engaged) f.Held = true;
        else if (f.Held) { f.Held = false; Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FormationReformed); }

        // Slot error of the members that keep up: the leader slows for stragglers, waits for them.
        float maxErr = 0;
        for (int k = 0; k < f.Members.Count; k++)
        {
            int i = f.Members[k];
            if (!InFormation(w, f, i)) continue;
            ref var mv = ref u.Move[i];
            if (mv.StuckTime > 2f || mv.BlockedTime > 1f || !mv.HasGoal) continue;
            var s = SlotOf(f, k);
            var d = s - u.Pos[i];
            float err = DMath.Length(d);
            if (err > FormLagIgnore) continue; // lost or far behind: it catches up along its path
            if (DMath.Dot(d, DMath.Dir(f.Heading)) < -1f) continue; // ahead of its slot: it waits, does not slow us
            maxErr = MathF.Max(maxErr, err);
        }
        // Folded, or not yet clear of the narrow way by the formation's depth: go on (the tail files out behind).
        bool waitsForTail = f.Cols == 0 && f.Clear > f.Depth + 4f;
        float speed = MathF.Min(sync, engaged ? 0 : waitsForTail ? minSpeed * MathF.Max(FormMinPace, 1f - (maxErr - FormLagFree) / FormLagSpan) : minSpeed);

        // Advance along the path; turn at a rate the wings can follow.
        float step = speed * dt;
        while (step > 1e-5f && f.PathIdx < f.Path.Count - 1)
        {
            var to = f.Path[f.PathIdx + 1] - f.Pos;
            float len = DMath.Length(to);
            if (len <= step) { f.Pos = f.Path[f.PathIdx + 1]; f.PathIdx++; step -= len; f.Clear += len; }
            else { f.Pos += to * (step / len); f.Clear += step; step = 0; }
        }
        bool atEnd = f.PathIdx >= f.Path.Count - 1;
        float remaining = 0;
        if (!atEnd)
        {
            remaining = DMath.Distance(f.Pos, f.Path[f.PathIdx + 1]);
            for (int k = f.PathIdx + 1; k < f.Path.Count - 1 && remaining < 4f; k++) remaining += DMath.Distance(f.Path[k], f.Path[k + 1]);
        }
        float finalH = DMath.HeadingOf(f.Fwd);
        float wantH = atEnd || remaining < 3f ? finalH
            : DMath.HeadingOf(f.Path[f.PathIdx + 1] - f.Pos);
        float halfW = f.Cols > 0 ? f.Cols * f.Spacing * 0.5f : f.BoxWidth * 0.5f;
        float omega = Math.Clamp(minSpeed / MathF.Max(2f, halfW), 0.1f, 1.5f);
        f.Heading = DMath.RotateTowards(f.Heading, wantH, omega * dt);
        f.Speed = atEnd ? 0 : speed;
        if (atEnd && MathF.Abs(DMath.AngleDiff(f.Heading, finalH)) < 0.01f) return false; // arrived: members finish on their own paths

        UpdateFold(w, f);
        if (f.Cols > 0) return true; // folded: everyone on its own path

        // This tick's slot targets.
        var vel = DMath.Dir(f.Heading) * f.Speed;
        int tick = w.Tick + 1;
        for (int k = 0; k < f.Members.Count; k++)
        {
            int i = f.Members[k];
            if (!InFormation(w, f, i)) continue;
            paths.SlotTick![i] = tick;
            paths.SlotTarget![i] = SlotOf(f, k);
            paths.SlotVel![i] = vel;
        }
        return true;
    }

    /// <summary>Member k's slot now: the leader pose + its box slot rotated by the leader heading.</summary>
    private static Vector2 SlotOf(FormationLeader f, int k)
    {
        var local = f.Local[k] - f.Local[0];
        var dir = DMath.Dir(f.Heading);
        return f.Pos + new Vector2(-dir.Y, dir.X) * local.X + dir * local.Y;
    }

    /// <summary>Spacing (world units) of the points along the leader's path where the fold measures the free width; the
    /// first is <see cref="FoldLookMin"/> ahead, the last <see cref="FoldLookMin"/> + half the box width + its depth
    /// ahead (a wide or deep box folds early enough for its wings and rear to funnel into the narrow way on their paths,
    /// not abreast against its wall), at least <see cref="FoldLookMinReach"/>.</summary>
    public const float FoldLookStep = 4f, FoldLookMin = 3f, FoldLookMinReach = 23f;

    /// <summary>Column fold: the free width across the way ahead (points along the leader's path) limits the columns;
    /// the box comes back once the leader has moved its depth + 2 slots with the way wide (<see cref="FormationLeader.OpenDist"/>).</summary>
    private static void UpdateFold(SimWorld w, FormationLeader f)
    {
        var grid = w.Paths.GridFor(w.BpOf(f.Members[0]));
        if (grid == null) return;
        float reach = f.BoxWidth * 0.5f + 1f, width = float.MaxValue;
        float look = MathF.Max(FoldLookMinReach, FoldLookMin + f.BoxWidth * 0.5f + f.Depth);
        // Walk the path: a point every FoldLookStep from FoldLookMin on, measured across the path's own direction.
        var p = f.Pos;
        int seg = f.PathIdx;
        float along = 0, next = f.Cols > 0 ? 0f : FoldLookMin; // folded: from the leader on
        var dir = DMath.Dir(f.Heading);
        while (next <= look)
        {
            if (seg < f.Path.Count - 1)
            {
                var to = f.Path[seg + 1] - p;
                float len = DMath.Length(to);
                if (len < 1e-4f) { seg++; continue; }
                dir = to / len;
                float need = next - along;
                if (len < need) { p = f.Path[seg + 1]; along += len; seg++; continue; }
                p += dir * need;
                along = next;
            }
            else { p += dir * (next - along); along = next; } // past the path's end: straight on
            var right = new Vector2(-dir.Y, dir.X);
            float a = 0, b = 0;
            while (a < reach && grid.Fits(p + right * (a + 0.5f), 1)) a += 0.5f;
            while (b < reach && grid.Fits(p - right * (b + 0.5f), 1)) b += 0.5f;
            width = MathF.Min(width, a + b + 0.5f);
            next += FoldLookStep;
        }
        int fit = width >= f.BoxWidth ? 0 : Math.Max(1, (int)(width / f.Spacing));
        int boxCols = (int)MathF.Round(f.BoxWidth / f.Spacing);
        if (fit > 0 && fit >= boxCols) fit = 0;
        bool narrower = fit > 0 && (f.Cols == 0 || fit < f.Cols);
        if (narrower)
        {
            if (f.Cols == 0) Testing.SimCoverage.Hit(w, Testing.CoverageEvent.FormationColumn);
            f.Cols = fit;
            f.OpenDist = 0;
        }
        else if (f.Cols != 0 && fit != f.Cols && (f.OpenDist += f.Speed * SimWorld.Dt) >= f.Depth + 2f * f.Spacing)
        {
            f.Cols = fit;
            f.OpenDist = 0;
            if (fit == 0) f.Clear = 0; // unfolded
        }
        else if (fit == f.Cols) f.OpenDist = 0;
    }

    /// <summary>(E6) StepSurface: a formation member near its slot steers to it (leader velocity + gain x error; never
    /// backwards: a member ahead of its slot waits); far from it, or when the slot or the way to it does not fit, it
    /// follows its own path (the fallback is today's motion). Parallel: reads its own slot entries only.</summary>
    private static bool SteerToSlot(SimWorld w, int i, Pathfinding.NavGrid grid, int req, Vector2 pos, float maxSpeed,
        ref float desiredHeading, ref float desiredSpeed, out bool hold)
    {
        var paths = w.Paths;
        hold = false;
        if (paths.SlotTick == null || i >= paths.SlotTick.Length || paths.SlotTick[i] != w.Tick + 1) return false;
        var s = paths.SlotTarget![i];
        var d = s - pos;
        float dist2 = DMath.LengthSquared(d);
        var vl = paths.SlotVel![i];
        if (dist2 > SlotFollowRange * SlotFollowRange || !grid.LineOfSight(pos, s, req)) // no corner cutting
        {
            // Far ahead of its slot (it started in front of the box, or the box slowed for stragglers): it goes on along
            // its own path, slower than the leader, so its slot catches up instead of it arriving early.
            float vs2 = DMath.LengthSquared(vl);
            if (vs2 > 1e-6f && DMath.Dot(d, vl) < -DMath.Sqrt(vs2))
            {
                desiredSpeed = MathF.Min(desiredSpeed, AheadPace * DMath.Sqrt(vs2));
                hold = true;
            }
            return false;
        }
        paths.SkipPassedWaypoints(i, ref w.Units.Move[i], pos, grid, req);
        hold = dist2 < 2.25f; // holding its slot: waiting there is not being stuck
        var v = vl + d * SlotGain;
        float lead = DMath.LengthSquared(vl) > 1e-6f ? DMath.Dot(v, DMath.Normalize(vl)) : 0;
        if (lead < 0) { v -= DMath.Normalize(vl) * lead; hold = true; } // never back up: wait for the slot to come
        float sp = DMath.Length(v);
        if (sp < 0.05f)
        {
            desiredSpeed = 0;
            if (DMath.LengthSquared(vl) > 1e-6f) desiredHeading = DMath.HeadingOf(vl);
            return true;
        }
        desiredHeading = DMath.HeadingOf(v);
        desiredSpeed = MathF.Min(sp, maxSpeed);
        return true;
    }
}

public static partial class MovementSystem
{
    /// <summary>(E6, tests / movebench) The unit's formation slot of the last movement step; false when it has none.</summary>
    public static bool FormationSlot(SimWorld w, int unit, out Vector2 slot)
    {
        var p = w.Paths;
        slot = default;
        if (p.SlotTick == null || unit >= p.SlotTick.Length || p.SlotTick[unit] < w.Tick || p.SlotTick[unit] == 0) return false;
        slot = p.SlotTarget![unit];
        return true;
    }

    /// <summary>(E6, tests / movebench) Moving formations, and how many of them are folded into a column.</summary>
    public static (int Count, int Folded) FormationStats(SimWorld w)
    {
        int folded = 0;
        foreach (var f in w.Paths.Formations) if (f.Cols > 0) folded++;
        return (w.Paths.Formations.Count, folded);
    }
}
