using System.Diagnostics;
using System.Numerics;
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
            for (int n = 1; n < Values.Length; n++)
                if (!Rig.AfterLegs[n]) Pose.ComputeNode(n, Values[n] = Asset.Nodes[n].Rest, World);
            CadGait.Step(Pose, Rig, State, World, unit, dt, snap, ground);
            for (int n = 1; n < Values.Length; n++)
            {
                if (!Rig.AfterLegs[n]) continue;
                int leg = Rig.LegOfNode[n];
                Values[n] = leg < 0 ? Asset.Nodes[n].Rest : State.LegQSpan(leg)[Array.IndexOf(Rig.Legs[leg].Nodes, n)];
                Pose.ComputeNode(n, Values[n], World);
            }
        }

        /// <summary>The speed at which a walker makes this many gait cycles a second: how fast a leg must turn goes with this, not
        /// with the body's speed (the synthetic legs have short strides, so a speed in leg lengths would mean a sewing machine).</summary>
        public float Speed(float cycles) => cycles * 2f * Rig.Legs.Min(l => l.HalfStrideZ) / Rig.Duty;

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
        public float Slide, Penetration, Residual, Rate;
        public int Steps, Early, MinDown = int.MaxValue;
        public bool Neighbours;

        public override string ToString() => FormattableString.Invariant(
            $"slide={Slide:0.000}% pen={Penetration:0.000}% footToTarget={Residual:0.000}% rate={Rate:0}deg/s steps={Steps} minDown={MinDown}");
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
            for (int n = 1; n < _values.Length; n++)
            {
                var node = _w.Asset.Nodes[n];
                Assert.InRange(_w.Values[n], node.Min, node.Max);
                m.Rate = MathF.Max(m.Rate, MathF.Abs(_w.Values[n] - _values[n]) / dt);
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

    private void Check(string what, Walker w, Measure m)
    {
        _out.WriteLine($"{what}: {m}");
        int legs = w.Rig.Legs.Length;
        Assert.True(m.Slide <= 1f, $"{what}: a planted foot slides {m.Slide:0.00}% of the leg");
        Assert.True(m.Penetration <= 1f, $"{what}: a foot goes {m.Penetration:0.00}% under the ground");
        Assert.True(m.Residual <= 1f, $"{what}: a foot is {m.Residual:0.00}% off its point");
        Assert.True(m.Rate < CadGait.MaxJointRateDegPerSec - 1f, $"{what}: the rate guard acted ({m.Rate:0} deg/s)");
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
    [InlineData(42, 4)]
    public void WalksForwardAndStopsOnFlatGround(int legs, int joints)
    {
        var w = new Walker(legs, joints);
        w.Step(Matrix4x4.Identity, Dt);
        var watch = new Watch(w);
        var m = new Measure();
        float z = 0, speed = w.Speed(1f);
        for (int f = 1; f <= 360; f++)
        {
            if (f <= 240) z += speed * Dt;
            w.Step(Matrix4x4.CreateTranslation(0, 0, z), Dt);
            watch.Frame(m, Dt);
        }
        Check($"legs={legs} j={joints}", w, m);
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
        (string Name, float Forward, float Left, float Turn, Func<float, float, float>? Ground)[] moves =
        [
            ("backward", -0.35f, 0, 0, null),
            ("sideways", 0, 0.25f, 0, null),
            ("turn on the spot", 0, 0, 0.5f, null),
            ("turn walking", 0.35f, 0, 0.4f, null),
            ("forward on a slope", 0.4f, 0, 0, Slope),
            ("turn on a slope", 0.3f, 0, -0.4f, Slope),
        ];
        foreach (var move in moves)
        {
            // a leg without a coxa moves in one plane: it cannot walk sideways, only take early steps (the brief's "nearest pose")
            if (joints == 3 && move.Left != 0) continue;
            var w = new Walker(legs, joints);
            var pos = Vector3.Zero;
            float heading = 0;
            Matrix4x4 Unit() => Matrix4x4.CreateRotationY(heading) *
                Matrix4x4.CreateTranslation(pos.X, move.Ground?.Invoke(pos.X, pos.Z) ?? 0, pos.Z);
            w.Step(Unit(), Dt, ground: move.Ground);
            var watch = new Watch(w);
            var m = new Measure();
            float length = w.Speed(1f) / 0.35f; // 0.35 of it: one cycle a second
            for (int f = 1; f <= 420; f++)
            {
                float share = Math.Clamp(MathF.Min(f, 300 - f) / 30f, 0, 1);
                heading += move.Turn * share * Dt;
                var ahead = new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading));
                var left = new Vector3(ahead.Z, 0, -ahead.X);
                pos += (ahead * move.Forward + left * move.Left) * (length * share * Dt);
                w.Step(Unit(), Dt, ground: move.Ground);
                watch.Frame(m, Dt, move.Ground);
            }
            Check($"legs={legs} j={joints} {move.Name}", w, m);
            Assert.True(w.State.Legs.All(l => !l.Swinging), $"{move.Name}: a foot still in the air");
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
    [InlineData(6, 0f, 1f)]
    [InlineData(4, 0.4f, 1.5f)]
    [InlineData(6, 0.4f, 1.5f)]
    public void ThirtyAndSixtyFramesGiveTheSameFootholds(int legs, float turn, float tolerance)
    {
        List<(int Leg, Vector3 At)> Run(int rate)
        {
            var w = new Walker(legs, 4);
            float dt = 1f / rate, speed = w.Speed(1f), heading = 0;
            var pos = Vector3.Zero;
            w.Step(Matrix4x4.Identity, dt);
            var watch = new Watch(w);
            var m = new Measure();
            for (int f = 1; f <= 6 * rate; f++)
            {
                heading += turn * dt;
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
