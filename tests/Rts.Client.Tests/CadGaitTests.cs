using System.Diagnostics;
using System.Numerics;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) The gait and the ground contact on small synthetic walkers (1 to 42 legs, 3 and 4 joints): what the brief
/// asks of them, measured on the SOLVED feet (forward kinematics of the joint values), never on the gait's own flags alone.</summary>
public class CadGaitTests
{
    private readonly ITestOutputHelper _out;
    public CadGaitTests(ITestOutputHelper output) => _out = output;

    /// <summary>One unit walking: a pose, its state, and the node matrices built the way the animator builds them.</summary>
    private sealed class Walker
    {
        public readonly CadAsset Asset;
        public readonly CadPose Pose;
        public readonly CadLocomotionRig Rig;
        public readonly CadLocomotionState State;
        public readonly float[] Values;
        public readonly Matrix4x4[] World;
        public Matrix4x4 Unit = Matrix4x4.Identity;

        public Walker(int legs, int joints)
        {
            Asset = LegTestModels.CreateAsset($"gait_{legs}_{joints}", legs, joints, withSpine: legs >= 6, explicitManifest: true);
            Pose = new CadPose(Asset, 1f);
            Rig = Pose.Locomotion!;
            State = new CadLocomotionState(Rig);
            Values = new float[Asset.Nodes.Length];
            World = new Matrix4x4[Asset.Nodes.Length];
        }

        public void Step(Matrix4x4 unit, float dt, bool snap = false, Func<float, float, float>? ground = null)
        {
            Unit = unit;
            World[0] = Pose.Root;
            CadSpine.Step(Pose, Rig, State.Spine, World, unit, dt, snap, ground);
            for (int n = 1; n < Values.Length; n++)
                if (!Rig.AfterLegs[n])
                    Pose.ComputeNode(n, Values[n] = Rig.SpineAtNode[n] >= 0 ? State.Spine.Q[Rig.SpineAtNode[n]] : Asset.Nodes[n].Rest, World);
            CadGait.Step(Pose, Rig, State, World, unit, dt, snap, ground);
            for (int n = 1; n < Values.Length; n++)
            {
                if (!Rig.AfterLegs[n]) continue;
                int leg = Rig.LegOfNode[n];
                Values[n] = leg < 0 ? (Rig.SpineAtNode[n] >= 0 ? State.Spine.Q[Rig.SpineAtNode[n]] : Asset.Nodes[n].Rest) : State.LegQSpan(leg)[Array.IndexOf(Rig.Legs[leg].Nodes, n)];
                Pose.ComputeNode(n, Values[n], World);
            }
        }

        /// <summary>A share of the rig's own top walking speed (units a second).</summary>
        public float Speed(float share) => share * Rig.MaxWalkSpeed;

        /// <summary>The top speed sideways: the same cycle rate on the sideways stride.</summary>
        public float SideSpeed(float share) => share * Rig.MaxCycleRate * Rig.Legs.Min(l => 2f * l.HalfStrideX) / Rig.Duty;

        /// <summary>How far the farthest foot stands from the middle: it sets how fast a body may turn.</summary>
        public float FootRadius => Rig.Legs.Max(l => new Vector2(l.StraightFoot.X, l.StraightFoot.Z).Length());

        public Vector3 Foot(int i)
        {
            var leg = Rig.Legs[i];
            var local = CadLegSolver.ForwardFoot(Pose, leg, State.LegQSpan(i)[..leg.Nodes.Length]);
            return Vector3.Transform(local, World[leg.ParentNode] * Unit);
        }
    }

    /// <summary>What a walk did, over all its frames.</summary>
    private sealed class Measure
    {
        public float Slide, Penetration, Residual, Rate, LateRate;
        public int Steps, Early, MinDown = int.MaxValue;
        public bool Neighbours;
        public int Frames, BadFirst = -1, BadLast = -1, Bad;

        public override string ToString() => FormattableString.Invariant(
            $"slide={Slide:0.000}% pen={Penetration:0.000}% footToTarget={Residual:0.000}% rate={Rate:0}deg/s steps={Steps} minDown={MinDown} bad={Bad}@{BadFirst}..{BadLast}");
    }

    /// <summary>Follows a walker frame by frame: how far a foot that is down drifts from where it came down, how far under the ground
    /// any foot goes, and how far the solved foot is from the point it is asked to be at (all in % of the leg's length).</summary>
    private sealed class Watch
    {
        private readonly Walker _w;
        private readonly Vector3[] _down;
        private readonly bool[] _up;
        private readonly float[] _values;
        public readonly List<(int Leg, Vector3 At)> Footholds = [];

        public Watch(Walker w)
        {
            _w = w;
            _down = new Vector3[w.Rig.Legs.Length];
            _up = new bool[w.Rig.Legs.Length];
            _values = (float[])w.Values.Clone();
            for (int i = 0; i < _down.Length; i++) _down[i] = w.Foot(i);
        }

        public void Frame(Measure m, float dt, Func<float, float, float>? ground = null)
        {
            var legs = _w.Rig.Legs;
            m.Frames++;
            for (int i = 0; i < legs.Length; i++)
                if (Vector3.Distance(_w.Foot(i), _w.State.TargetWorld[i]) > 0.01f * legs[i].LinkLength)
                {
                    m.Bad++;
                    if (m.BadFirst < 0) m.BadFirst = m.Frames;
                    m.BadLast = m.Frames;
                }
            for (int n = 1; n < _values.Length; n++)
            {
                var node = _w.Asset.Nodes[n];
                Assert.InRange(_w.Values[n], node.Min, node.Max);
                float rate = MathF.Abs(_w.Values[n] - _values[n]) / dt;
                m.Rate = MathF.Max(m.Rate, rate);
                if (m.Frames > SettingOff) m.LateRate = MathF.Max(m.LateRate, rate);
                _values[n] = _w.Values[n];
            }
            int count = 0;
            for (int i = 0; i < legs.Length; i++)
            {
                var foot = _w.Foot(i);
                float percent = 100f / legs[i].LinkLength;
                float height = (ground?.Invoke(foot.X, foot.Z) ?? _w.Unit.M42) + _w.Pose.Root.M42 + legs[i].FootRest.Y;
                m.Penetration = MathF.Max(m.Penetration, (height - foot.Y) * percent);
                m.Residual = MathF.Max(m.Residual, Vector3.Distance(foot, _w.State.TargetWorld[i]) * percent);
                bool up = _w.State.Legs[i].Swinging;
                if (!up)
                {
                    count++;
                    if (_up[i])
                    {
                        _down[i] = foot;
                        m.Steps++;
                        Footholds.Add((i, _w.State.Legs[i].PlantedWorld));
                    }
                    else m.Slide = MathF.Max(m.Slide, new Vector2(foot.X - _down[i].X, foot.Z - _down[i].Z).Length() * percent);
                }
                _up[i] = up;
            }
            m.MinDown = Math.Min(m.MinDown, count);
            for (int i = 0; i < legs.Length; i++)
                for (int j = i + 1; j < legs.Length; j++)
                    m.Neighbours |= legs.Length >= 4 && _up[i] && _up[j] && legs[i].Side == legs[j].Side && Math.Abs(legs[i].PairIndex - legs[j].PairIndex) == 1;
        }
    }

    private const float Dt = 1f / 60f;
    /// <summary>Known limit, % of the leg, on a 30 % slope (17°) where every leg still reaches: a long body slides a planted foot up
    /// to 1.75 (12 legs down) or sinks it 2.14 (6 legs across, turning) and the joint rate guard may act under way (6 legs across).</summary>
    private const float SteepSlopeLimit = 2.2f;
    /// <summary>Frames of a manoeuvre that count as setting off (the ramp of the speed and the first cycle).</summary>
    private const int SettingOff = 130;

    /// <param name="startLimit">% of the leg a foot may slide, sink or miss its point: 1, except where a test states why not.</param>
    private void Check(string what, Walker w, Measure m, float startLimit = 1f, bool guarded = true)
    {
        _out.WriteLine($"{what}: {m}");
        int legs = w.Rig.Legs.Length;
        Assert.True(m.Slide <= startLimit, $"{what}: a planted foot slides {m.Slide:0.00}% of the leg");
        Assert.True(m.Penetration <= startLimit, $"{what}: a foot goes {m.Penetration:0.00}% under the ground");
        Assert.True(m.Residual <= (startLimit > 1f ? 2f * startLimit : 1f), $"{what}: a foot is {m.Residual:0.00}% off its point");
        // The quick first steps of a body setting off may brush the rate guard (the feet stay on their points: asserted above);
        // a walk under way never does.
        Assert.True(!guarded || m.LateRate < CadGait.MaxJointRateDegPerSec - 1f, $"{what}: the rate guard acted under way ({m.LateRate:0} deg/s)");
        Assert.False(m.Neighbours, $"{what}: two neighbours of a side in the air");
        if (legs >= 4) Assert.True(m.MinDown * 2 >= legs, $"{what}: {m.MinDown}/{legs} feet down");
        else if (legs > 1) Assert.True(m.MinDown >= 1, $"{what}: no foot down");
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 3)]
    [InlineData(2, 4)]
    [InlineData(4, 3)]
    [InlineData(4, 4)]
    [InlineData(6, 3)]
    [InlineData(6, 4)]
    [InlineData(8, 4)]
    [InlineData(12, 4)]
    [InlineData(22, 4)]
    [InlineData(42, 4)]
    public void WalksForwardAndStopsOnFlatGround(int legs, int joints)
    {
        foreach (float share in new[] { 0.5f, 1f })
            Forward(legs, joints, share);
    }

    private void Forward(int legs, int joints, float share)
    {
        var w = new Walker(legs, joints);
        w.Step(Matrix4x4.Identity, Dt);
        var watch = new Watch(w);
        var m = new Measure();
        float z = 0, speed = w.Speed(share);
        for (int f = 1; f <= 360; f++)
        {
            z += speed * Math.Clamp(MathF.Min(f, 270 - f) / 30f, 0, 1) * Dt; // half a second to get going and to stop
            w.Step(Matrix4x4.CreateTranslation(0, 0, z), Dt);
            watch.Frame(m, Dt);
        }
        Check($"legs={legs} j={joints} at {share} of {w.Rig.MaxWalkSpeed:0.00} u/s ({w.Rig.MaxWalkSpeed / w.Rig.AvgLegLength:0.00} leg/s)", w, m);
        Assert.True(m.Steps >= legs * 2, $"legs={legs}: only {m.Steps} steps in {z / w.Rig.AvgLegLength:0.0} leg lengths");
        for (int i = 0; i < legs; i++)
        {
            Assert.False(w.State.Legs[i].Swinging, $"leg {i} still in the air 2 s after stopping");
            var rest = Vector3.Transform(w.Rig.Legs[i].FootRest, w.World[w.Rig.Legs[i].ParentNode] * w.Unit);
            Assert.True(Vector3.Distance(w.Foot(i), rest) <= 0.03f * w.Rig.Legs[i].LinkLength, $"leg {i} stopped away from rest");
        }
    }

    /// <summary>Speed and turn rate ramp up and down as a unit's do (half a second), each manoeuvre from standing to standing.</summary>
    [Theory]
    [InlineData(2, 3)]
    [InlineData(2, 4)]
    [InlineData(4, 4)]
    [InlineData(6, 4)]
    [InlineData(42, 4)]
    public void HoldsItsFeetBackwardSidewaysTurningAndOnASlope(int legs, int joints)
    {
        static float Slope(float x, float z) => z * 0.06f + x * 0.03f;
        // Forward / left: share of the top speed that way. Turn: share of the top speed for the farthest foot.
        (string Name, float Forward, float Left, float Turn, Func<float, float, float>? Ground)[] moves =
        [
            ("backward", -1f, 0, 0, null),
            ("sideways", 0, 1f, 0, null),
            ("turn on the spot", 0, 0, 0.8f, null),
            ("turn walking", 0.6f, 0, 0.3f, null),
            ("forward on a slope", 0.9f, 0, 0, Slope),
            ("turn on a slope", 0.5f, 0, -0.3f, Slope),
        ];
        foreach (var move in moves)
        {
            // a leg without a coxa moves in one plane: it cannot walk sideways, only take early steps (the brief's "nearest pose")
            if (joints == 3 && move.Left != 0) continue;
            var w = new Walker(legs, joints);
            var pos = Vector3.Zero;
            float heading = 0;
            Matrix4x4 Unit() => Standing(pos, heading, move.Ground);
            w.Step(Unit(), Dt, ground: move.Ground);
            var watch = new Watch(w);
            var m = new Measure();
            float turn = move.Turn * w.Rig.MaxWalkSpeed / w.FootRadius;
            for (int f = 1; f <= 420; f++)
            {
                float share = Math.Clamp(MathF.Min(f, 300 - f) / 30f, 0, 1);
                heading += turn * share * Dt;
                var ahead = new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading));
                var left = new Vector3(ahead.Z, 0, -ahead.X);
                pos += (ahead * w.Speed(move.Forward) + left * (move.Left != 0 ? w.SideSpeed(move.Left) : 0)) * (share * Dt);
                w.Step(Unit(), Dt, ground: move.Ground);
                watch.Frame(m, Dt, move.Ground);
            }
            // A leg with no coxa turns about lateral axes only: its foot never leaves one plane, so a turn (which asks it
            // to move sideways, walking or not) cannot be walked. Proven here; the contact is printed, not asked.
            if (joints == 3 && move.Turn != 0)
            {
                AssertFeetStayInOnePlane(w);
                _out.WriteLine($"legs={legs} j={joints} {move.Name} (geometric, not asked): {m}");
            }
            else Check($"legs={legs} j={joints} {move.Name}", w, m);
            Assert.True(w.State.Legs.All(l => !l.Swinging), $"{move.Name}: a foot still in the air");
        }
    }

    /// <summary>Setting off at full speed (half a second) every way, on the flat: with many pairs the wave alone gives some legs their
    /// first turn long after they are out of reach.</summary>
    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(22)]
    [InlineData(42)]
    public void SettingOffHoldsItsFeetEveryWay(int legs)
    {
        foreach (var (name, forward, left) in new[] { ("forward", 1f, 0f), ("backward", -1f, 0f), ("sideways", 0f, 1f) })
        {
            var w = new Walker(legs, 4);
            w.Step(Matrix4x4.Identity, Dt);
            var watch = new Watch(w);
            var m = new Measure();
            var pos = Vector3.Zero;
            var velocity = Vector3.UnitZ * w.Speed(forward) + Vector3.UnitX * (left != 0 ? w.SideSpeed(left) : 0);
            for (int f = 1; f <= 420; f++)
            {
                pos += velocity * (Math.Clamp(MathF.Min(f, 300 - f) / 30f, 0, 1) * Dt);
                w.Step(Matrix4x4.CreateTranslation(pos), Dt);
                watch.Frame(m, Dt);
            }
            Check($"legs={legs} setting off {name}", w, m);
        }
    }

    /// <summary>A unit's matrix as the game builds it (<see cref="PoseRules"/>: it takes part of the ground's tilt). Heading 0 = +Z.</summary>
    private static Matrix4x4 Standing(Vector3 pos, float heading, Func<float, float, float>? ground)
    {
        if (ground == null) return Matrix4x4.CreateRotationY(heading) * Matrix4x4.CreateTranslation(pos.X, 0, pos.Z);
        const float e = 0.5f;
        var normal = Vector3.Normalize(new Vector3(
            (ground(pos.X - e, pos.Z) - ground(pos.X + e, pos.Z)) / (2 * e), 1f,
            (ground(pos.X, pos.Z - e) - ground(pos.X, pos.Z + e)) / (2 * e)));
        pos.Y = ground(pos.X, pos.Z);
        return PoseRules.Body(pos, MathF.PI * 0.5f - heading, PoseRules.Lean(normal));
    }

    /// <summary>Straight slopes, the body leaning as in the game: up, down, across and diagonal, walking and turning. A long body
    /// takes only part of the ground's tilt (<see cref="PoseRules.Lean"/>), so its end legs find the ground higher or lower than it
    /// holds them; where that is more than the leg can fold, contact cannot be asked (proven with the reach, see
    /// <see cref="Reaches"/>): the joints stay inside limits and rate and no foot is farther from its point than the leg is.</summary>
    [Theory]
    [InlineData(4, 0.06f)]
    [InlineData(6, 0.06f)]
    [InlineData(8, 0.06f)]
    [InlineData(12, 0.06f)]
    [InlineData(22, 0.06f)]
    [InlineData(42, 0.06f)]
    [InlineData(4, 0.15f)]
    [InlineData(6, 0.15f)]
    [InlineData(8, 0.15f)]
    [InlineData(12, 0.15f)]
    [InlineData(22, 0.15f)]
    [InlineData(42, 0.15f)]
    [InlineData(4, 0.30f)]
    [InlineData(6, 0.30f)]
    [InlineData(8, 0.30f)]
    [InlineData(12, 0.30f)]
    [InlineData(22, 0.30f)]
    [InlineData(42, 0.30f)]
    public void StraightSlopesUnderALeaningBody(int legs, float grade)
    {
        foreach (var (name, gx, gz) in new[] { ("up", 0f, 1f), ("down", 0f, -1f), ("across", 1f, 0f), ("diagonal", 0.7071f, 0.7071f) })
        foreach (var (walk, forward, turning) in new[] { ("forward", 0.9f, 0f), ("turning", 0.5f, -0.3f) })
        {
            Func<float, float, float> g = (x, z) => grade * (gx * x + gz * z);
            var w = new Walker(legs, 4);
            var pos = Vector3.Zero;
            float heading = 0, excess = 0;
            w.Step(Standing(pos, 0, g), Dt, ground: g);
            var watch = new Watch(w);
            var m = new Measure();
            var raise = new float[legs];
            var far = new bool[legs];
            float turn = turning * w.Rig.MaxWalkSpeed / w.FootRadius;
            for (int f = 1; f <= 420; f++)
            {
                float share = Math.Clamp(MathF.Min(f, 300 - f) / 30f, 0, 1);
                heading += turn * share * Dt;
                pos += new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading)) * (w.Speed(forward) * share * Dt);
                w.Step(Standing(pos, heading, g), Dt, ground: g);
                watch.Frame(m, Dt, g);
                for (int i = 0; i < legs; i++)
                {
                    float r = w.State.Legs[i].Raise;
                    if (MathF.Abs(r) > MathF.Abs(raise[i])) raise[i] = r;
                }
            }
            for (int i = 0; i < legs; i++) far[i] = !Reaches(w, i, raise[i]);
            string what = $"legs={legs} slope {grade * 100:0}% {name} {walk}";
            if (!far.Any(x => x)) Check(what, w, m, grade >= 0.30f ? SteepSlopeLimit : 1f, guarded: grade < 0.30f);
            else
            {
                // the same walk again, each foot against what its leg can do for the very point it was asked
                w = new Walker(legs, 4);
                pos = Vector3.Zero;
                heading = 0;
                w.Step(Standing(pos, 0, g), Dt, ground: g);
                for (int f = 1; f <= 420; f++)
                {
                    float share = Math.Clamp(MathF.Min(f, 300 - f) / 30f, 0, 1);
                    heading += turn * share * Dt;
                    pos += new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading)) * (w.Speed(forward) * share * Dt);
                    w.Step(Standing(pos, heading, g), Dt, ground: g);
                    for (int i = 0; i < legs; i++)
                    {
                        var leg = w.Rig.Legs[i];
                        // what the solver found for this point (the joints may still be on their way there: the rate guard)
                        float off = w.State.Legs[i].Residual;
                        if (off <= 0.01f * leg.LinkLength) continue;
                        var local = Vector3.Transform(w.State.TargetWorld[i], CadLegSolver.InverseRigid(w.World[leg.ParentNode] * w.Unit));
                        float e = 100f * (off - Nearest(w, i, local)) / leg.LinkLength;
                        excess = MathF.Max(excess, e);
                    }
                }
                _out.WriteLine($"{what} (out of reach: {far.Count(x => x)} legs, raise up to {raise.Max(MathF.Abs):0.000} of the leg): {m} beyondReach={excess:0.00}%");
                Assert.True(excess <= 1f, $"{what}: a foot is {excess:0.00}% farther from its point than its leg is");
                Assert.True(m.Rate <= CadGait.MaxJointRateDegPerSec + 1, $"{what}: a joint jumps ({m.Rate:0} deg/s)");
                Assert.False(m.Neighbours, $"{what}: two neighbours of a side in the air");
                Assert.True(m.MinDown * 2 >= legs, $"{what}: {m.MinDown}/{legs} feet down");
            }
        }
    }

    /// <summary>Whether the leg, its foot this much (share of its length) higher or lower than modelled, still reaches both ends of
    /// a stride of 40 % of the level one.</summary>
    private static bool Reaches(Walker w, int i, float raise)
    {
        var leg = w.Rig.Legs[i];
        foreach (float along in new[] { -0.4f, 0.4f })
            if (Nearest(w, i, leg.FootRest + new Vector3(0, raise * leg.LinkLength, along * leg.HalfStrideZ)) > 0.005f * leg.LinkLength)
                return false;
        return true;
    }

    /// <summary>How near the leg's foot can get to a point of its parent's frame: the best of the solver from many poses.</summary>
    private static float Nearest(Walker w, int i, Vector3 local)
    {
        var leg = w.Rig.Legs[i];
        var random = new Random(11);
        Span<float> q = stackalloc float[CadLegSolver.MaxChain];
        float best = float.MaxValue;
        for (int t = 0; t < 8 && best > 0.005f * leg.LinkLength; t++)
        {
            for (int j = 0; j < leg.Nodes.Length; j++)
            {
                var n = w.Asset.Nodes[leg.Nodes[j]];
                q[j] = t == 0 ? n.Rest : float.Lerp(n.Min, n.Max, random.NextSingle());
            }
            best = MathF.Min(best, CadLegSolver.Solve(w.Pose, leg, local, q[..leg.Nodes.Length], maxIterations: 48));
        }
        return best;
    }

    private static void AssertFeetStayInOnePlane(Walker w)
    {
        var random = new Random(7);
        Span<float> q = stackalloc float[CadLegSolver.MaxChain];
        foreach (var leg in w.Rig.Legs)
            for (int k = 0; k < 200; k++)
            {
                for (int j = 0; j < leg.Nodes.Length; j++)
                {
                    var n = w.Asset.Nodes[leg.Nodes[j]];
                    q[j] = float.Lerp(n.Min, n.Max, random.NextSingle());
                }
                Assert.Equal(leg.FootRest.X, CadLegSolver.ForwardFoot(w.Pose, leg, q[..leg.Nodes.Length]).X, 3);
            }
    }

    /// <summary>A reversal in one frame puts feet out of reach: they step early; joints stay inside their limits and under the rate.
    /// Contact is printed, not asked (out of reach by construction).</summary>
    [Theory]
    [InlineData(4, 4)]
    [InlineData(42, 4)]
    public void SuddenReversalStepsEarlyWithoutBreakingInvariants(int legs, int joints)
    {
        var w = new Walker(legs, joints);
        w.Step(Matrix4x4.Identity, Dt);
        var watch = new Watch(w);
        var m = new Measure();
        float z = 0, speed = w.Speed(1f);
        for (int f = 1; f <= 300; f++)
        {
            z += (f <= 150 ? speed : -speed) * Dt;
            w.Step(Matrix4x4.CreateTranslation(0, 0, z), Dt);
            watch.Frame(m, Dt);
        }
        _out.WriteLine($"reversal legs={legs}: {m}");
        Assert.False(m.Neighbours);
        Assert.True(m.MinDown * 2 >= legs);
        Assert.True(m.Rate <= CadGait.MaxJointRateDegPerSec + 1);
    }

    /// <summary>Three times faster than the legs can follow: the cycle holds its top rate and the feet slip by the excess, evenly.</summary>
    [Theory]
    [InlineData(2, 4)]
    [InlineData(4, 4)]
    [InlineData(6, 3)]
    [InlineData(42, 4)]
    public void AboveTopSpeedTheFeetSlipEvenly(int legs, int joints)
    {
        var w = new Walker(legs, joints);
        w.Step(Matrix4x4.Identity, Dt);
        var watch = new Watch(w);
        var m = new Measure();
        var start = new Measure();
        float z = 0, speed = w.Speed(3f), cycle = 0, unevenness = 0;
        var planted = new Vector3[legs];
        for (int f = 1; f <= 300; f++)
        {
            z += speed * Dt;
            float before = w.State.Cycle;
            var was = w.State.Legs.Select(l => (l.Swinging, l.PlantedWorld)).ToArray();
            w.Step(Matrix4x4.CreateTranslation(0, 0, z), Dt);
            watch.Frame(f <= SettingOff ? start : m, Dt);
            if (f <= SettingOff) continue;
            cycle = MathF.Max(cycle, (w.State.Cycle - before + 1f) % 1f / Dt);
            for (int i = 0; i < legs; i++)
                if (!was[i].Swinging && !w.State.Legs[i].Swinging)
                    unevenness = MathF.Max(unevenness, MathF.Abs((w.State.Legs[i].PlantedWorld.Z - was[i].PlantedWorld.Z) / (speed * Dt) - 2f / 3f));
        }
        _out.WriteLine($"3x top speed, legs={legs} j={joints}, setting off: {start}");
        // Set off at three times the top speed in one frame: no foot under the ground or off its point, from the first frame.
        Assert.True(start.Penetration <= 1f && start.Residual <= 1f, start.ToString());
        Assert.False(start.Neighbours);
        _out.WriteLine($"3x top speed, legs={legs} j={joints}: {m} cycles/s={cycle:0.000} of {w.Rig.MaxCycleRate:0.000}; a planted foot goes along at 2/3 of the body +- {unevenness:0.000}");
        Assert.True(cycle <= w.Rig.MaxCycleRate * 1.001f);
        Assert.True(unevenness < 0.02f, "the slip is not even");
        Assert.True(m.Penetration <= 1f && m.Residual <= 1f, m.ToString());
        Assert.False(m.Neighbours);
        if (legs >= 4) Assert.True(m.MinDown * 2 >= legs);
    }

    [Fact]
    public void SameInputSamePosesPauseAndSeek()
    {
        var a = new Walker(4, 4);
        var b = new Walker(4, 4);
        float speed = a.Speed(1f);
        for (int f = 0; f < 90; f++)
        {
            var u = Matrix4x4.CreateTranslation(0, 0, f * speed * Dt);
            a.Step(u, Dt);
            b.Step(u, Dt);
            Assert.Equal(a.Values, b.Values);
        }

        var frozen = (float[])a.Values.Clone();
        float cycle = a.State.Cycle;
        for (int f = 0; f < 10; f++) a.Step(a.Unit, 0f);
        Assert.Equal(frozen, a.Values);
        Assert.Equal(cycle, a.State.Cycle);

        a.Step(Matrix4x4.CreateRotationY(2f) * Matrix4x4.CreateTranslation(50, 0, -30), Dt, snap: true);
        for (int i = 0; i < 4; i++)
        {
            var rest = Vector3.Transform(a.Rig.Legs[i].FootRest, a.World[a.Rig.Legs[i].ParentNode] * a.Unit);
            Assert.True(Vector3.Distance(a.Foot(i), rest) < 0.001f * a.Rig.Legs[i].LinkLength);
            Assert.False(a.State.Legs[i].Swinging);
        }
    }

    /// <summary>The footholds of the same walk at 30 and at 60 pictures a second. Lifts and landings are placed at their exact point
    /// inside the frame; what is left is the ramp of the first cycle (integrated frame by frame) and the chord of a turn.</summary>
    [Theory]
    [InlineData(4, 0f, 1f)]
    [InlineData(6, 0f, 1.5f)]
    [InlineData(4, 1f, 1.5f)]
    [InlineData(6, 1f, 1.5f)]
    public void ThirtyAndSixtyFramesGiveTheSameFootholds(int legs, float turn, float tolerance)
    {
        List<(int Leg, Vector3 At)> Run(int rate)
        {
            var w = new Walker(legs, 4);
            float dt = 1f / rate, speed = w.Speed(turn == 0 ? 1f : 0.6f), heading = 0;
            var pos = Vector3.Zero;
            w.Step(Matrix4x4.Identity, dt);
            var watch = new Watch(w);
            var m = new Measure();
            for (int f = 1; f <= 6 * rate; f++)
            {
                heading += turn * w.Speed(0.3f) / w.FootRadius * dt;
                pos += new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading)) * (speed * dt);
                w.Step(Matrix4x4.CreateRotationY(heading) * Matrix4x4.CreateTranslation(pos), dt);
                watch.Frame(m, dt);
            }
            return watch.Footholds;
        }

        var (slow, fast) = (Run(30), Run(60));
        var rig = new Walker(legs, 4).Rig;
        float worst = 0;
        int compared = 0;
        for (int i = 0; i < legs; i++)
        {
            var s = slow.Where(f => f.Leg == i).ToArray();
            var f60 = fast.Where(f => f.Leg == i).ToArray();
            Assert.True(Math.Abs(s.Length - f60.Length) <= 1, $"leg {i}: {s.Length} steps at 30, {f60.Length} at 60");
            for (int k = 0; k < Math.Min(s.Length, f60.Length); k++, compared++)
                worst = MathF.Max(worst, Vector3.Distance(s[k].At, f60[k].At) / rig.Legs[i].LinkLength * 100);
        }
        _out.WriteLine($"30 vs 60, legs={legs} turn={turn}: worst foothold difference {worst:0.00}% of the leg over {compared} steps");
        Assert.True(compared >= legs * 3);
        Assert.True(worst <= tolerance, $"footholds differ by {worst:0.00}% of the leg");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(22)]
    [InlineData(42)]
    public void AllocatesNothingPerFrame(int legs)
    {
        var w = new Walker(legs, 4);
        float speed = w.Speed(1f);
        for (int f = 0; f < 5; f++) w.Step(Matrix4x4.CreateTranslation(0, 0, f * speed * Dt), Dt);

        const int frames = 100;
        var world = w.World;
        long time = 0, before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 5; f < 5 + frames; f++)
        {
            var unit = Matrix4x4.CreateTranslation(0, 0, f * speed * Dt);
            long start = Stopwatch.GetTimestamp();
            CadGait.Step(w.Pose, w.Rig, w.State, world, unit, Dt, false, null);
            time += Stopwatch.GetTimestamp() - start;
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        _out.WriteLine($"gait legs={legs}: {time * 1e6 / Stopwatch.Frequency / frames:0.0} us per unit and frame, {after - before} B over {frames} frames");
        Assert.Equal(0, after - before);
    }
}
