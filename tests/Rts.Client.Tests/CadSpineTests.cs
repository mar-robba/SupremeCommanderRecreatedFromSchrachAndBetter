using System.Diagnostics;
using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) The spine of synthetic walkers: the bend into a turn, the pitch over uneven ground, frame rates.</summary>
public class CadSpineTests(ITestOutputHelper output)
{
    private sealed class Body
    {
        public readonly CadAsset Asset;
        public readonly CadPose Pose;
        public readonly CadLocomotionRig Rig;
        public readonly CadSpineState State;
        public readonly Matrix4x4[] World;
        private Vector3 _at;
        private float _heading;

        public Body(int legs)
        {
            Asset = LegTestModels.CreateAsset($"spine_{legs}", legs, 4, withSpine: true, explicitManifest: true);
            Pose = new CadPose(Asset, 1);
            Rig = Pose.Locomotion!;
            State = new CadSpineState(Rig);
            World = new Matrix4x4[Asset.Nodes.Length];
        }

        /// <summary>One frame of walking at <paramref name="speed"/> units and <paramref name="turn"/> radians a second.</summary>
        public void Walk(float speed, float turn, float dt, Func<float, float, float>? ground = null, bool snap = false)
        {
            _heading += turn * dt;
            _at += new Vector3(MathF.Sin(_heading), 0, MathF.Cos(_heading)) * (speed * dt);
            _at.Y = ground?.Invoke(_at.X, _at.Z) ?? 0;
            World[0] = Pose.Root;
            CadSpine.Step(Pose, Rig, State, World, Matrix4x4.CreateRotationY(_heading) * Matrix4x4.CreateTranslation(_at), dt, snap, ground);
        }

        /// <summary>How far the tip of a chain has moved sideways from the straight body (units).</summary>
        public float Bend(int sign)
        {
            var tip = Rig.Spine.Last(d => d.ChainSign == sign && d.Role == CadJointRole.SpineYaw);
            return Vector3.Transform(tip.ChildAnchorRest, World[tip.Node]).X - Vector3.Transform(tip.ChildAnchorRest, Rig.StraightWorld[tip.Node]).X;
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(22)]
    [InlineData(42)]
    public void BendsIntoATurnInsideLimitsAndRateAndFollowsBehind(int legs)
    {
        var b = new Body(legs);
        float speed = b.Rig.MaxWalkSpeed, turn = speed / b.State.Q.Length;
        b.Walk(0, 0, 1 / 60f);
        var was = (float[])b.State.Q.Clone();
        float rate = 0, frontEarly = 0, rearEarly = 0;
        for (int f = 0; f < 60 * 60; f++)
        {
            b.Walk(speed, turn, 1 / 60f);
            for (int i = 0; i < was.Length; i++)
            {
                var n = b.Asset.Nodes[b.Rig.Spine[i].Node];
                Assert.InRange(b.State.Q[i], n.Min, n.Max);
                rate = MathF.Max(rate, MathF.Abs(b.State.Q[i] - was[i]) * 60);
                was[i] = b.State.Q[i];
            }
            if (f == 5) (frontEarly, rearEarly) = (MathF.Abs(b.Bend(1)), MathF.Abs(b.Bend(-1)));
        }
        output.WriteLine($"legs={legs}: bend front {b.Bend(1):0.00} rear {b.Bend(-1):0.00} units, early {frontEarly:0.000} / {rearEarly:0.000}, rate {rate:0.0}°/s");
        Assert.True(rate <= CadSpine.MaxRateDegPerSec + 0.1f);
        Assert.True(b.Bend(1) > 0.05f && b.Bend(-1) > 0.05f, "both ends must curve to the inside of the turn");
            }

    [Fact]
    public void ThirtyAndSixtyFramesGiveTheSameBendAndAPauseChangesNothing()
    {
        static (float[], Body) Run(int rate)
        {
            var b = new Body(22);
            float speed = b.Rig.MaxWalkSpeed;
            b.Walk(0, 0, 1f / rate);
            for (int f = 1; f <= 8 * rate; f++) b.Walk(speed, f <= 4 * rate ? 0.15f : -0.15f, 1f / rate);
            return (b.State.Q, b);
        }
        var (slow, _) = Run(30);
        var (fast, body) = Run(60);
        float worst = slow.Zip(fast, (x, y) => MathF.Abs(x - y)).Max();
        output.WriteLine($"30 vs 60: worst joint difference {worst:0.00}°");
        Assert.True(worst <= 1.5f, $"{worst:0.00}°");
        var frozen = (float[])fast.Clone();
        for (int i = 0; i < 20; i++) body.Walk(0, 0, 0);
        Assert.Equal(frozen, fast);
    }

    [Theory]
    [InlineData(22)]
    [InlineData(42)]
    public void TheSegmentsFollowHollowsAndCrests(int legs)
    {
        var b = new Body(legs);
        float length = b.State.Q.Length, speed = b.Rig.MaxWalkSpeed;
        Func<float, float, float> ground = (_, z) => 0.3f * MathF.Sin(z * MathF.Tau / 12f);
        b.Walk(0, 0, 1 / 60f, ground, snap: true);
        float stiff = 0, bent = 0;
        for (int f = 0; f < 600; f++)
        {
            b.Walk(speed, 0, 1 / 60f, ground);
            var unit = Matrix4x4.CreateTranslation(0, ground(0, speed * (f + 1) / 60f), speed * (f + 1) / 60f);
            foreach (var leg in b.Rig.Legs)
            {
                var hip = Vector3.Transform(leg.FootRest, b.World[leg.ParentNode] * unit);
                var board = Vector3.Transform(leg.FootRest, b.Rig.StraightWorld[leg.ParentNode] * unit);
                bent = MathF.Max(bent, MathF.Abs(hip.Y - ground(hip.X, hip.Z)));
                stiff = MathF.Max(stiff, MathF.Abs(board.Y - ground(board.X, board.Z)));
            }
        }
        output.WriteLine($"legs={legs}: worst foot rest off the ground {stiff:0.000} stiff, {bent:0.000} with the spine (length {length})");
        Assert.True(bent < 0.5f * stiff, $"{bent:0.000} against {stiff:0.000}");
    }

    [Fact]
    public void ATurnInPlaceTurnsTheBodyAsItIs()
    {
        var b = new Body(22);
        float speed = b.Rig.MaxWalkSpeed;
        b.Walk(0, 0, 1 / 60f);
        for (int f = 0; f < 240; f++) b.Walk(speed, 0.1f, 1 / 60f);
        var was = (float[])b.State.Q.Clone();
        for (int f = 0; f < 600; f++) b.Walk(0, 0.1f, 1 / 60f);
        Assert.Equal(was, b.State.Q);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(22)]
    [InlineData(42)]
    public void AllocatesNothingAndSaysItsTime(int legs)
    {
        var b = new Body(legs);
        var walk = new CadLocomotionState(b.Rig);
        b.Walk(0, 0, 1 / 60f);
        for (int f = 0; f < 30; f++) b.Walk(1, 0.1f, 1 / 60f);
        const int frames = 300;
        Func<float, float, float> ground = (x, z) => 0.05f * x;
        var clock = new Stopwatch();
        long before = GC.GetAllocatedBytesForCurrentThread();
        float z = 0;
        for (int f = 0; f < frames; f++)
        {
            z += 0.01f;
            var unit = Matrix4x4.CreateTranslation(0, 0, z);
            b.World[0] = b.Pose.Root;
            clock.Start();
            CadSpine.Step(b.Pose, b.Rig, walk.Spine, b.World, unit, 1 / 60f, false, ground);
            CadGait.Step(b.Pose, b.Rig, walk, b.World, unit, 1 / 60f, false, ground);
            clock.Stop();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"legs={legs}, {b.Rig.Spine.Length} spine joints: {clock.Elapsed.TotalMicroseconds / frames:0.0} us per unit and frame, {bytes} B");
        Assert.Equal(0, bytes);
    }
}
