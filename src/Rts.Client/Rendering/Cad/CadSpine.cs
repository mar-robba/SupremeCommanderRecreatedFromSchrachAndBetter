using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G3) The bend of one unit's spine between two frames: the heading of the path covered, against the signed
/// distance covered, and the joint values drawn last.</summary>
public sealed class CadSpineState
{
    internal const int Capacity = 128;
    /// <summary>Joint values (degrees), one per <see cref="CadLocomotionRig.Spine"/> entry.</summary>
    public readonly float[] Q;
    internal readonly float[] At = new float[Capacity], Heading = new float[Capacity];
    internal int First, Count;
    /// <summary>Signed distance covered, unwrapped heading (radians) and the recent turn per unit of distance.</summary>
    internal float Distance, Turned, Curve, LastHeading;
    internal Matrix4x4 PrevUnit;
    internal bool Initialized;
    /// <summary>The body covered ground (or turned) this frame: only then does the yaw bend move on.</summary>
    internal bool Moved;
    /// <summary>Distance from the root to the farthest tip of the spine (game units).</summary>
    internal readonly float Reach;
    /// <summary>Yaw joints of a chain, on average.</summary>
    internal readonly float JointsPerChain;

    public CadSpineState(CadLocomotionRig rig)
    {
        Q = new float[rig.Spine.Length];
        foreach (var d in rig.Spine) Reach = MathF.Max(Reach, d.ArcFromRoot + d.SegmentLength);
        Reach = MathF.Max(Reach, 0.1f);
        int yaws = 0;
        foreach (var d in rig.Spine) if (d.Role == CadJointRole.SpineYaw) yaws++;
        JointsPerChain = yaws / (float)Math.Max(1, rig.SpineChains.Length);
    }
}

/// <summary>
/// (Track C, G3) The spine of a moving body. Yaw: the segments behind the middle one take the heading the body had where they are
/// now (a history against distance covered, so it is the same at any frame rate), those ahead bend as the path is turning. Pitch:
/// each segment's far end is held at its straight height above the ground under it, so the body follows hollows and crests. Each
/// joint is aimed from its parent's matrix, so the order of yaw and pitch and the signs of their axes do not matter. A turn on the
/// spot counts as distance covered at the radius of the spine. No allocation; no drawing.
/// </summary>
public static class CadSpine
{
    /// <summary>No spine joint turns faster than this.</summary>
    public const float MaxRateDegPerSec = 60f;
    /// <summary>On legs, the bend moves the farthest foot no faster than this share of the walk's top speed: the legs carry it.</summary>
    public const float BendSpeedShare = 1f;
    /// <summary>History entries are this far apart, as a share of the spine's reach.</summary>
    private const float SpacingShare = 1f / 32f;
    /// <summary>The distance over which the turn of the path ahead follows the body's, as a share of the spine's reach.</summary>
    private const float CurveShare = 1f;

    /// <summary>Advances the bend to this frame and writes the matrix of every spine node into <paramref name="world"/> (model
    /// frame; <c>world[0]</c> must be set). <paramref name="ground"/> null = flat, at the unit's own height.</summary>
    public static void Step(
        CadPose pose, CadLocomotionRig rig, CadSpineState s, Span<Matrix4x4> world,
        in Matrix4x4 unit, float dt, bool snap, Func<float, float, float>? ground)
    {
        var spine = rig.Spine;
        if (spine.Length == 0) return;
        snap |= !s.Initialized;
        bool paused = !snap && dt <= 0f && unit == s.PrevUnit;
        if (!paused) Follow(s, unit, ref snap);

        float pitchMost = snap ? float.PositiveInfinity : MaxRateDegPerSec * MathF.Max(dt, 0f);
        // the joints of a chain add up at its tip
        float yawRate = rig.Legs.Length == 0 ? MaxRateDegPerSec
            : MathF.Min(MaxRateDegPerSec, BendSpeedShare * rig.MaxWalkSpeed / s.Reach * (180f / MathF.PI) / MathF.Max(1f, s.JointsPerChain));
        float yawMost = snap ? float.PositiveInfinity : s.Moved ? yawRate * MathF.Max(dt, 0f) : 0f; // a body that stands keeps its bend
        for (int i = 0; i < spine.Length; i++)
        {
            var def = spine[i];
            int n = def.Node, parent = def.ParentNode;
            // a parent that is no spine joint stands where the straight body has it
            if (parent > 0 && rig.SpineAtNode[parent] < 0) world[parent] = rig.StraightWorld[parent] * world[0];
            if (snap) s.Q[i] = def.StraightValue;
            if (!paused)
            {
                var node = pose.Asset.Nodes[n];
                float want = def.Role == CadJointRole.SpineYaw ? Yaw(pose, s, def, world) : Pitch(pose, rig, s, i, world, unit, ground);
                want = CadPose.Limit(node, want);
                float most = def.Role == CadJointRole.SpineYaw ? yawMost : pitchMost;
                s.Q[i] = snap ? want : s.Q[i] + Math.Clamp(want - s.Q[i], -most, most);
            }
            pose.ComputeNode(n, s.Q[i], world);
        }
    }

    /// <summary>Takes this frame's movement of the unit into the path's history.</summary>
    private static void Follow(CadSpineState s, in Matrix4x4 unit, ref bool snap)
    {
        float heading = MathF.Atan2(unit.M31, unit.M33);
        float dx = unit.M41 - s.PrevUnit.M41, dz = unit.M43 - s.PrevUnit.M43;
        float dist = MathF.Sqrt(dx * dx + dz * dz);
        float turn = MathF.IEEERemainder(heading - s.LastHeading, MathF.Tau);
        if (!snap && (dist > s.Reach + 1f || MathF.Abs(turn) > 1.5f)) snap = true; // a jump is no walk
        s.PrevUnit = unit;
        s.LastHeading = heading;
        if (snap)
        {
            s.Initialized = true;
            s.First = s.Count = 0;
            s.Distance = s.Turned = s.Curve = 0f;
            return;
        }
        float sign = dx * MathF.Sin(heading) + dz * MathF.Cos(heading) < -0.25f * dist ? -1f : 1f;
        // a turn in place is no walk: the body turns as it is, or a turret on its tail would still face where the unit did
        // before it turned to aim, past the arc the simulation turned it into (CadTestUnits.YawArc)
        if (dist < 1e-5f) { s.Moved = false; return; }
        float step = sign * MathF.Max(dist, s.Reach * MathF.Abs(turn));
        float fromAt = s.Distance, fromTurned = s.Turned;
        s.Turned += turn;
        s.Moved = MathF.Abs(step) > 1e-5f;
        if (MathF.Abs(step) < 1e-7f) return;
        s.Distance += step;
        float follow = 1f - MathF.Exp(-MathF.Abs(step) / (CurveShare * s.Reach));
        s.Curve += (turn / step - s.Curve) * follow;

        float spacing = SpacingShare * s.Reach;
        // backing up takes the path back: what was ahead is forgotten
        while (s.Count > 0 && s.At[Slot(s, s.Count - 1)] > s.Distance) s.Count--;
        if (s.Count == 0) Push(s, MathF.Min(fromAt, s.Distance), fromAt <= s.Distance ? fromTurned : s.Turned);
        while (s.Distance - s.At[Slot(s, s.Count - 1)] >= spacing)
        {
            float at = s.At[Slot(s, s.Count - 1)] + spacing;
            float f = Math.Clamp((at - fromAt) / (s.Distance - fromAt), 0f, 1f);
            Push(s, at, float.Lerp(fromTurned, s.Turned, f));
        }
    }

    private static int Slot(CadSpineState s, int k) => (s.First + k) % CadSpineState.Capacity;

    private static void Push(CadSpineState s, float at, float turned)
    {
        if (s.Count == CadSpineState.Capacity) { s.First = Slot(s, 1); s.Count--; }
        int k = Slot(s, s.Count++);
        s.At[k] = at;
        s.Heading[k] = turned;
    }

    /// <summary>The heading the body had at this signed distance; beyond the history, as the path was turning.</summary>
    private static float HeadingAt(CadSpineState s, float at)
    {
        float nextAt = s.Distance, next = s.Turned;
        for (int k = s.Count - 1; k >= 0; k--)
        {
            int i = Slot(s, k);
            if (s.At[i] <= at)
                return nextAt - s.At[i] > 1e-7f ? float.Lerp(s.Heading[i], next, (at - s.At[i]) / (nextAt - s.At[i])) : next;
            nextAt = s.At[i];
            next = s.Heading[i];
        }
        return next - s.Curve * (nextAt - at);
    }

    /// <summary>The value that points the joint's segment along the path.</summary>
    private static float Yaw(CadPose pose, CadSpineState s, CadSpineJointDef def, ReadOnlySpan<Matrix4x4> world)
    {
        int n = def.Node;
        var parent = world[def.ParentNode];
        float mid = def.ArcFromRoot + 0.5f * def.SegmentLength;
        float bend = def.ChainSign > 0 ? s.Curve * mid : HeadingAt(s, s.Distance - mid) - s.Turned;
        var target = new Vector3(def.ChainSign * MathF.Sin(bend), 0f, def.ChainSign * MathF.Cos(bend));
        var dir = Vector3.Transform(def.ChildAnchorRest, parent) - Vector3.Transform(pose.Pivots[n], parent);
        dir.Y = 0f;
        var axis = Vector3.TransformNormal(pose.Axes[n], parent);
        if (dir.LengthSquared() < 1e-6f || MathF.Abs(axis.Y) < 0.5f) return def.StraightValue;
        float delta = CadLocomotionRig.SignedAngleAboutAxis(Vector3.Normalize(axis), Vector3.Normalize(dir), target);
        return pose.Asset.Nodes[n].Rest + delta * (180f / MathF.PI);
    }

    /// <summary>The value that puts the segment's far end at its straight height above the ground under it (two Newton steps).</summary>
    private static float Pitch(CadPose pose, CadLocomotionRig rig, CadSpineState s, int i, ReadOnlySpan<Matrix4x4> world,
        in Matrix4x4 unit, Func<float, float, float>? ground)
    {
        var def = rig.Spine[i];
        int n = def.Node;
        var node = pose.Asset.Nodes[n];
        var parent = world[def.ParentNode] * unit;
        var pivot = Vector3.Transform(pose.Pivots[n], parent);
        var axis = Vector3.Normalize(Vector3.TransformNormal(pose.Axes[n], parent));
        var rest = Vector3.Transform(def.ChildAnchorRest, parent) - pivot;
        float height = Vector3.Transform(def.ChildAnchorRest, rig.StraightWorld[n]).Y + pose.Root.M42;
        float value = s.Q[i];
        for (int k = 0; k < 2; k++)
        {
            var v = Vector3.Transform(rest, Quaternion.CreateFromAxisAngle(axis, (value - node.Rest) * (MathF.PI / 180f)));
            var end = pivot + v;
            float per = Vector3.Cross(axis, v).Y; // height gained per radian
            if (MathF.Abs(per) < 0.3f * v.Length() || per == 0f) break;
            float miss = (ground?.Invoke(end.X, end.Z) ?? unit.M42) + height - end.Y;
            value = CadPose.Limit(node, value + Math.Clamp(miss / per, -0.5f, 0.5f) * (180f / MathF.PI));
        }
        return value;
    }
}
