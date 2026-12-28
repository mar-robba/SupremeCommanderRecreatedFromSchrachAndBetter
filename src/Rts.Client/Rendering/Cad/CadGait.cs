using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G3) One leg of one unit between two frames (world frame).</summary>
public struct CadLegState
{
    /// <summary>The foot is off the ground, going to its next foothold.</summary>
    public bool Swinging;
    /// <summary>Its turn to lift has come and it has not lifted yet: kept until it lifts or the turn passes.</summary>
    public bool Pending;
    /// <summary>Where the foot stands (while down).</summary>
    public Vector3 PlantedWorld;
    /// <summary>Where the current swing left the ground.</summary>
    public Vector3 FromWorld;
    /// <summary>Progress of the swing (0..1) and its length as a share of the gait cycle.</summary>
    public float Swing, SwingLength;
    /// <summary>Where the foot would stand at rest under the body, last frame.</summary>
    public Vector3 RestWorld;
    /// <summary>How far the solved foot was from its target, last frame.</summary>
    public float Residual;
    /// <summary>How far above where the body would hold it the ground puts this foot, in shares of the leg's length.</summary>
    public float Raise;
}

/// <summary>(Track C, G3) The walking state of one unit, allocated once when a unit with a rig appears.</summary>
public sealed class CadLocomotionState
{
    public readonly CadLegState[] Legs;
    /// <summary>Joint values (degrees / mm), <see cref="CadLegSolver.MaxChain"/> slots per leg: the warm start of the next frame.</summary>
    public readonly float[] LegQ;
    /// <summary>Where each foot is asked to be this frame.</summary>
    public readonly Vector3[] TargetWorld;
    /// <summary>The gait cycle of the whole body, 0..1: it advances with the ground the feet's rest points cover.</summary>
    public float Cycle;
    /// <summary>Cycles gone by since the body last stood still (for the short first steps).</summary>
    public float Awake;
    public bool Initialized;
    public Matrix4x4 PrevUnit;
    /// <summary>The bend of the spine (<see cref="CadSpine"/>); empty without one.</summary>
    public readonly CadSpineState Spine;
    /// <summary>Where each foot's rest point is now, and how far it goes in one cycle at this pace.</summary>
    internal readonly Vector3[] Rest, PerCycle;

    public CadLocomotionState(CadLocomotionRig rig)
    {
        Spine = new CadSpineState(rig);
        Legs = new CadLegState[rig.Legs.Length];
        LegQ = new float[rig.Legs.Length * CadLegSolver.MaxChain];
        TargetWorld = new Vector3[rig.Legs.Length];
        Rest = new Vector3[rig.Legs.Length];
        PerCycle = new Vector3[rig.Legs.Length];
    }

    public Span<float> LegQSpan(int leg) => LegQ.AsSpan(leg * CadLegSolver.MaxChain, CadLegSolver.MaxChain);
}

/// <summary>
/// (Track C, G3) The gait of any number of legs, and their contact with the ground. One cycle for the whole body, advanced by the
/// distance covered (the leg that is farthest along its own stride sets the pace), with a fixed share for each leg
/// (<see cref="CadLegDef.PhaseOffset"/>; setting off, two alternating groups that turn into it, see
/// <see cref="CadLegDef.StartOffset"/>): neighbours never lift together and half the feet stay down by construction. A foot that is down
/// keeps its world point; one that swings goes to where it will be needed. A foot that runs out of reach (a sharp change of direction)
/// steps early if its neighbours let it. No allocation; no drawing.
/// </summary>
public static class CadGait
{
    /// <summary>No leg joint turns faster: 12° a picture at 60 a second. Normal walking stays under it; only a jump of the target meets it.</summary>
    public const float MaxJointRateDegPerSec = 720f;
    /// <summary>One cycle takes this long when the body does not move and a foot has still to come down or home.</summary>
    public const float SettleSeconds = 1f;
    /// <summary>The first cycle after standing is shorter by this share: a foot then waits less for its first turn than a stride lasts.</summary>
    public const float FirstStepShare = 0.6f;
    /// <summary>The first cycles after standing, in which both starting groups take their first steps: they may use part of the rate
    /// margin, and no leg starts towards its wave before they are over (its swings would be shorter still).</summary>
    public const float OpeningCycles = 0.4f;
    /// <summary>The shortest stride, as a share of the leg's length: a leg that cannot follow this way steps in place, not endlessly fast.</summary>
    public const float MinHalfStrideShare = 0.06f;

    /// <summary>The raise (share of the leg) at which a swing would have no lift left, and the lift always kept.</summary>
    public const float LiftRaise = 0.05f, MinLiftShare = 0.15f;
    /// <summary>How much faster than on the level the cycle may go where the ground shortens the strides.</summary>
    public const float SlopeRateShare = 1.6f;
    /// <summary>A leg out of reach does not shorten its stride below this share: the rest of the body would pay for it.</summary>
    public const float MinHeightShare = 0.5f;

    /// <summary>Advances the unit's gait to this frame and solves every leg's joints into <paramref name="state"/>.
    /// <paramref name="world"/> must already hold the matrices of the nodes the legs hang from (this frame's).
    /// <paramref name="ground"/> gives the ground's height at world (x, z); null = flat, at the unit's own height.</summary>
    public static void Step(
        CadPose pose, CadLocomotionRig rig, CadLocomotionState state, ReadOnlySpan<Matrix4x4> world,
        in Matrix4x4 unit, float dt, bool snap, Func<float, float, float>? ground)
    {
        var legs = rig.Legs;
        if (legs.Length == 0) return;
        snap |= !state.Initialized;
        if (!snap && dt <= 0f && unit == state.PrevUnit) return; // paused: nothing changes

        // Where each foot would stand at rest now.
        for (int i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            var rest = Vector3.Transform(leg.FootRest, world[leg.ParentNode] * unit);
            float held = rest.Y;
            rest.Y = Height(pose, leg, unit, ground, rest.X, rest.Z);
            state.Legs[i].Raise = ground == null ? 0f : (rest.Y - held) / leg.LinkLength;
            state.Rest[i] = rest;
            // a jump of more than a leg in one frame is no walk
            if (!snap && Flat(rest - state.Legs[i].RestWorld).Length() > leg.LinkLength) snap = true;
        }
        state.PrevUnit = unit;

        if (snap)
        {
            Reset(pose, rig, state, world, unit);
            return;
        }

        float duty = rig.Duty, swingShare = 1f - duty;

        // The pace: the distance each rest point has covered, against the stride its leg can take that way.
        float advance = 0f, fastest = 0f;
        bool needs = false;
        float shorter = 1f;
        for (int i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            ref var ls = ref state.Legs[i];
            var moved = Flat(state.Rest[i] - ls.RestWorld);
            float d = moved.Length();
            if (d > 1e-7f)
            {
                float half = HalfStride(leg, moved, world[leg.ParentNode] * unit);
                float there = HalfStride(leg, moved, world[leg.ParentNode] * unit, ls.Raise);
                shorter = MathF.Max(shorter, half / there);
                float cycle = 2f * there / duty;
                advance = fastest = MathF.Max(fastest, d / cycle);
            }
            needs |= ls.Swinging || Flat(ls.PlantedWorld - state.Rest[i]).Length() > StepTolerance(leg);
        }
        if (dt > 0f)
        {
            advance /= FirstStepShare + (1f - FirstStepShare) * MathF.Min(1f, state.Awake);
            if (needs) advance = MathF.Max(advance, dt / SettleSeconds);
        }
        else advance = fastest = 0f;
        // Faster than the legs can follow: the cycle holds its top rate and the ground under the planted feet goes along by the
        // excess, evenly. The rest of the gait is then exactly the walk at top speed.
        // Where the ground shortens strides the body steps more often: the joints turn with the ground covered, not with the cycle.
        float top = rig.MaxCycleRate * MathF.Min(shorter, SlopeRateShare) * dt;
        float carry = fastest > top && fastest > 0f ? 1f - top / fastest : 0f;
        // never so fast that a swing is over in one frame
        // The first cycle may use part of the rate margin (see CadLocomotionRig.RateShare): its short first steps have to be quick.
        // Where legs have still to join their wave, only the opening half: a swing shortened by the join has no margin left.
        advance = MathF.Min(advance, MathF.Min(state.Awake < (rig.JoinCycles > 0f ? OpeningCycles : 1f) ? 1.25f * top : top, 0.5f * swingShare));
        if (carry > 0f)
            for (int i = 0; i < legs.Length; i++)
            {
                ref var ls = ref state.Legs[i];
                var along = Flat(state.Rest[i] - ls.RestWorld) * carry;
                ls.PlantedWorld += along;
                ls.FromWorld += along;
                ls.RestWorld += along;
            }

        bool idle = !needs && advance < 1e-5f;
        if (idle) Stand(rig, state);
        else state.Awake += advance;

        float previousAwake = idle ? state.Awake : state.Awake - advance;
        float previous = state.Cycle;
        state.Cycle = Frac(previous + advance);

        // Turns that come or pass, and swings that move on or land.
        for (int i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            ref var ls = ref state.Legs[i];
            float offset = Offset(rig, leg, previousAwake);
            // how far the leg's own phase goes this frame: a little more than the body's while it joins the wave
            float own = advance + (Offset(rig, leg, state.Awake) - offset);
            float rate = advance > 1e-7f ? own / advance : 1f;
            float before = Frac(previous + offset), after = before + own;
            if (after >= 1f) ls.Pending = false;
            bool turn = before < duty && after >= duty;
            if (turn) ls.Pending = true;

            var restBefore = ls.RestWorld;
            ls.RestWorld = state.Rest[i];
            var perCycle = state.PerCycle[i] = advance > 1e-7f ? Flat(state.Rest[i] - restBefore) / advance : Vector3.Zero;

            if (ls.Swinging)
            {
                float was = ls.Swing;
                ls.Swing = was + advance / ls.SwingLength;
                float landPhase = Frac(before + (1f - was) * ls.SwingLength * rate);
                var lead = Lead(leg, perCycle, landPhase, duty, world[leg.ParentNode] * unit, ls.Raise);
                var from = ls.FromWorld;
                if (ls.Swing >= 1f)
                {
                    // the landing happened inside the frame: where the body was then
                    float f = advance > 1e-7f ? Math.Clamp((1f - was) * ls.SwingLength / advance, 0f, 1f) : 1f;
                    var land = Vector3.Lerp(restBefore, state.Rest[i], f) + lead;
                    land.Y = Height(pose, leg, unit, ground, land.X, land.Z);
                    ls.PlantedWorld = land;
                    ls.Swinging = false;
                    ls.Swing = 0f;
                    state.TargetWorld[i] = land;
                }
                else state.TargetWorld[i] = SwingPoint(pose, leg, unit, ground, from, state.Rest[i] + perCycle * ((1f - ls.Swing) * ls.SwingLength) + lead, ls.Swing, ls.Raise);
            }
            else
            {
                ls.PlantedWorld.Y = Height(pose, leg, unit, ground, ls.PlantedWorld.X, ls.PlantedWorld.Z);
                state.TargetWorld[i] = ls.PlantedWorld;
            }
        }

        // Lifts.
        for (int i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            ref var ls = ref state.Legs[i];
            if (ls.Swinging) continue;
            float away = Flat(ls.PlantedWorld - state.Rest[i]).Length();
            // Setting off, the legs whose turn is on go at once: waiting until they are behind would cost them the turn.
            float enough = ls.Pending && state.Awake < 1f && advance > 0f ? 0.1f * StepTolerance(leg) : StepTolerance(leg);
            if (away <= enough) continue;

            float phase = Frac(state.Cycle + Offset(rig, leg, state.Awake));
            float rate = state.Awake > OpeningCycles && state.Awake < OpeningCycles + rig.JoinCycles ? 1f + leg.JoinShift / rig.JoinCycles : 1f;
            var parent = world[leg.ParentNode] * unit;
            bool urgent = away > 1.05f * HalfStride(leg, ls.PlantedWorld - state.Rest[i], parent, ls.Raise) || ls.Residual > 0.008f * leg.LinkLength;
            bool inTurn = ls.Pending && phase >= duty && phase < duty + 0.5f * swingShare;
            if (!(inTurn || urgent) || !CanLift(rig, state, i)) continue;

            // When the cycle passed the lift inside this frame, the swing counts from that point; any later lift starts on the
            // ground (never half way through the arc) and ends with the turn.
            bool crossing = inTurn && phase - duty <= advance * rate + 1e-5f;
            float length = !crossing && phase >= duty ? MathF.Max(1f - phase, 0.5f * swingShare) : swingShare;
            ls.Swinging = true;
            ls.Pending = false;
            ls.FromWorld = ls.PlantedWorld;
            ls.SwingLength = length / rate; // in the body's cycle
            ls.Swing = crossing ? (phase - duty) / length : 0f;
            if (ls.Swing > 0f)
            {
                var lead = Lead(leg, state.PerCycle[i], Frac(phase + (1f - ls.Swing) * length), duty, parent, ls.Raise);
                state.TargetWorld[i] = SwingPoint(pose, leg, unit, ground, ls.FromWorld,
                    state.Rest[i] + state.PerCycle[i] * ((1f - ls.Swing) * ls.SwingLength) + lead, ls.Swing, ls.Raise);
            }
        }

        Solve(pose, rig, state, world, unit, dt);
    }

    /// <summary>Every foot down at rest under the body, and the joints solved from the modelled pose.</summary>
    private static void Reset(CadPose pose, CadLocomotionRig rig, CadLocomotionState state, ReadOnlySpan<Matrix4x4> world, in Matrix4x4 unit)
    {
        var nodes = pose.Asset.Nodes;
        state.Initialized = true;
        for (int i = 0; i < rig.Legs.Length; i++)
        {
            var leg = rig.Legs[i];
            var q = state.LegQSpan(i);
            for (int j = 0; j < leg.Nodes.Length; j++) q[j] = nodes[leg.Nodes[j]].Rest;
            var rest = state.Rest[i];
            state.Legs[i] = new CadLegState { PlantedWorld = rest, FromWorld = rest, RestWorld = rest };
            state.TargetWorld[i] = rest;
            var target = Vector3.Transform(rest, CadLegSolver.InverseRigid(world[leg.ParentNode] * unit));
            state.Legs[i].Residual = CadLegSolver.Solve(pose, leg, target, q[..leg.Nodes.Length], maxIterations: 48);
        }
        Stand(rig, state);
    }

    /// <summary>Standing: the cycle waits where a start is quickest, and a leg whose turn is already on there waits for it.</summary>
    private static void Stand(CadLocomotionRig rig, CadLocomotionState state)
    {
        state.Awake = 0f;
        state.Cycle = rig.StartCycle;
        for (int i = 0; i < rig.Legs.Length; i++)
            state.Legs[i].Pending = Frac(rig.StartCycle + rig.Legs[i].StartOffset) >= rig.Duty;
    }

    /// <summary>A leg's place in the cycle after <paramref name="awake"/> cycles of walking (see <see cref="CadLegDef.StartOffset"/>).</summary>
    private static float Offset(CadLocomotionRig rig, CadLegDef leg, float awake) =>
        leg.StartOffset + (rig.JoinCycles > 0f ? leg.JoinShift * Math.Clamp((awake - OpeningCycles) / rig.JoinCycles, 0f, 1f) : 0f);

    private static void Solve(CadPose pose, CadLocomotionRig rig, CadLocomotionState state, ReadOnlySpan<Matrix4x4> world, in Matrix4x4 unit, float dt)
    {
        var nodes = pose.Asset.Nodes;
        Span<float> was = stackalloc float[CadLegSolver.MaxChain];
        float most = dt > 0f ? MaxJointRateDegPerSec * dt : float.PositiveInfinity;
        for (int i = 0; i < rig.Legs.Length; i++)
        {
            var leg = rig.Legs[i];
            var q = state.LegQSpan(i)[..leg.Nodes.Length];
            q.CopyTo(was);
            var target = Vector3.Transform(state.TargetWorld[i], CadLegSolver.InverseRigid(world[leg.ParentNode] * unit));
            state.Legs[i].Residual = CadLegSolver.Solve(pose, leg, target, q);
            for (int j = 0; j < leg.Nodes.Length; j++)
            {
                var n = nodes[leg.Nodes[j]];
                if (n.Kind == CadJointKind.Translation) continue;
                float dq = q[j] - was[j];
                if (MathF.Abs(dq) > most) q[j] = CadPose.Limit(n, was[j] + MathF.CopySign(most, dq));
            }
        }
    }

    /// <summary>Bodies on 4 or more legs keep half their feet down and no two neighbours of a side in the air; on 2 or 3, one foot
    /// down at least.</summary>
    private static bool CanLift(CadLocomotionRig rig, CadLocomotionState state, int index)
    {
        int n = rig.Legs.Length;
        if (n == 1) return true;
        var leg = rig.Legs[index];
        int down = 0;
        for (int i = 0; i < n; i++)
        {
            if (!state.Legs[i].Swinging) { down++; continue; }
            var other = rig.Legs[i];
            if (n >= 4 && other.Side == leg.Side && Math.Abs(other.PairIndex - leg.PairIndex) == 1) return false;
        }
        return down - 1 >= (n >= 4 ? (n + 1) / 2 : 1);
    }

    /// <summary>How far ahead of its rest point a foot lands: half of what the body will cover while it stands.</summary>
    private static Vector3 Lead(CadLegDef leg, Vector3 perCycle, float landPhase, float duty, in Matrix4x4 parent, float raise)
    {
        float stance = landPhase < duty ? duty - landPhase : duty;
        var lead = perCycle * (0.5f * stance);
        float length = lead.Length();
        if (length < 1e-7f) return Vector3.Zero;
        float half = HalfStride(leg, lead, parent, raise);
        return length > half ? lead * (half / length) : lead;
    }

    private static Vector3 SwingPoint(CadPose pose, CadLegDef leg, in Matrix4x4 unit, Func<float, float, float>? ground,
        Vector3 from, Vector3 to, float s, float raise)
    {
        float u = s * s * (3f - 2f * s);
        to.Y = Height(pose, leg, unit, ground, to.X, to.Z);
        var p = Vector3.Lerp(from, to, u);
        p.Y = MathF.Max(p.Y, Height(pose, leg, unit, ground, p.X, p.Z)) // a foot the ground already holds high has less room to lift
        + MathF.Sin(MathF.PI * s) * leg.StepLift * Math.Clamp(1f - raise / LiftRaise, MinLiftShare, 1f);
        return p;
    }

    /// <summary>Half the stride the leg can take along a world direction (the ellipse of what it was measured to reach forward and sideways).</summary>
    internal static float HalfStride(CadLegDef leg, Vector3 direction, in Matrix4x4 parent, float raise = 0f)
    {
        // into the parent's frame: the transpose of its rotation
        float x = direction.X * parent.M11 + direction.Y * parent.M12 + direction.Z * parent.M13;
        float z = direction.X * parent.M31 + direction.Y * parent.M32 + direction.Z * parent.M33;
        float length = MathF.Sqrt(x * x + z * z);
        float floor = MinHalfStrideShare * leg.LinkLength;
        float halfZ = leg.HalfStrideZ * AtHeight(leg.HeightShareZ, raise), halfX = leg.HalfStrideX * AtHeight(leg.HeightShareX, raise);
        if (length < 1e-9f) return MathF.Max(halfZ, floor);
        x /= length * MathF.Max(halfX, floor);
        z /= length * MathF.Max(halfZ, floor);
        return 1f / MathF.Sqrt(x * x + z * z);
    }

    private static float AtHeight(float[] shares, float raise)
    {
        var at = CadLegDef.Heights;
        if (raise == 0f) return 1f;
        int k = 1;
        while (k < at.Length - 1 && at[k] < raise) k++;
        float f = Math.Clamp((raise - at[k - 1]) / (at[k] - at[k - 1]), 0f, 1f);
        return MathF.Max(MinHeightShare, float.Lerp(shares[k - 1], shares[k], f));
    }

    /// <summary>A foot this close to its rest point is not worth a step.</summary>
    private static float StepTolerance(CadLegDef leg) => 0.015f * leg.LinkLength;

    /// <summary>A foot's height on the ground at (x, z): as high above it as it is modelled above the unit's own.</summary>
    private static float Height(CadPose pose, CadLegDef leg, in Matrix4x4 unit, Func<float, float, float>? ground, float x, float z) =>
        (ground != null ? ground(x, z) : unit.M42) + pose.Root.M42 + leg.FootRest.Y;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    private static float Frac(float x)
    {
        x -= MathF.Floor(x);
        return x < 1f ? x : 0f;
    }
}
