using System.Numerics;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(V5) Rig maths of the unit parts: recoil curve, angle interpolation, gait phase, foot placement, leg IK.</summary>
public class UnitRigTests
{
    [Fact]
    public void RecoilKicksBackThenReturns()
    {
        Assert.Equal(0f, UnitRig.Recoil(-0.01f, 0.3f));
        Assert.Equal(0f, UnitRig.Recoil(float.PositiveInfinity, 0.3f));
        Assert.Equal(0f, UnitRig.Recoil(float.NaN, 0.3f));
        Assert.Equal(0.3f, UnitRig.Recoil(UnitRig.RecoilKick, 0.3f), 4);
        Assert.Equal(0f, UnitRig.Recoil(UnitRig.RecoilKick + UnitRig.RecoilReturn + 0.01f, 0.3f));
        float last = 0.3f;
        for (float t = UnitRig.RecoilKick; t < 0.6f; t += 0.02f)
        {
            float r = UnitRig.Recoil(t, 0.3f);
            Assert.True(r <= last + 1e-5f && r >= 0, $"return not monotonic at {t}");
            last = r;
        }
    }

    [Fact]
    public void SinceShotUsesTheRenderTick()
    {
        Assert.True(float.IsPositiveInfinity(UnitRig.SinceShot(-1, 100)));
        Assert.Equal(0.25f, UnitRig.SinceShot(98, 100.5f), 4);
        Assert.True(UnitRig.SinceShot(101, 100.5f) < 0); // shot in the next snapshot: no recoil yet
    }

    [Fact]
    public void AnglesInterpolateTheShortWay()
    {
        Assert.Equal(MathF.PI, UnitRig.LerpAngle(3f, -3f, 0.5f) % MathF.Tau, 2);
        Assert.Equal(0.5f, UnitRig.LerpAngle(0f, 1f, 0.5f), 4);
    }

    [Fact]
    public void GaitPhaseFollowsTheDistanceWalked()
    {
        Assert.Equal(0f, UnitRig.GaitPhase(0, 2, 0), 4);
        Assert.Equal(MathF.PI, UnitRig.GaitPhase(1, 2, 0), 4);
        Assert.Equal(UnitRig.GaitPhase(1, 2, 0.5f), UnitRig.GaitPhase(2, 2, 0), 3); // half a cycle offset
        float p = UnitRig.GaitPhase(1234.5f, 2, 0.25f);
        Assert.InRange(p, 0f, MathF.Tau);
    }

    [Fact]
    public void FootStandsOnTheGroundOnASlope()
    {
        static float Slope(float x, float z) => 10 + 0.5f * x + 0.25f * z;
        var rest = new Vector3(4, 0, 2);
        var fwd = Vector3.UnitZ;
        for (float ph = 0; ph < MathF.PI; ph += 0.3f) // stance: on the ground
        {
            var f = UnitRig.Foot(rest, fwd, 1.2f, 0.4f, 1, ph, Slope);
            Assert.Equal(Slope(f.X, f.Z), f.Y, 4);
        }
        var swing = UnitRig.Foot(rest, fwd, 1.2f, 0.4f, 1, 1.5f * MathF.PI, Slope);
        Assert.Equal(Slope(swing.X, swing.Z) + 0.4f, swing.Y, 4); // mid-swing: lifted
        var still = UnitRig.Foot(rest, fwd, 1.2f, 0.4f, 0, 1.5f * MathF.PI, Slope);
        Assert.Equal(Slope(rest.X, rest.Z), still.Y, 4); // standing: at rest on the ground
        Assert.Equal(rest.Z, still.Z, 4);
        // Stance moves the foot back (the body walks over it), swing forward.
        Assert.True(UnitRig.Foot(rest, fwd, 1.2f, 0.4f, 1, 0.1f, Slope).Z > UnitRig.Foot(rest, fwd, 1.2f, 0.4f, 1, 3.0f, Slope).Z);
    }

    [Fact]
    public void KneeKeepsTheBoneLengths()
    {
        var hip = new Vector3(0, 3, 0);
        var foot = new Vector3(0.5f, 0.2f, 1.0f);
        var knee = UnitRig.Knee(hip, ref foot, 2f, 1.8f, Vector3.UnitZ);
        Assert.Equal(2f, Vector3.Distance(hip, knee), 3);
        Assert.Equal(1.8f, Vector3.Distance(knee, foot), 3);
        Assert.True(Vector3.Dot(knee - (hip + foot) * 0.5f, Vector3.UnitZ) > 0, "bends forward");
        var far = new Vector3(0, -10, 0); // out of reach: pulled in, bones straight
        UnitRig.Knee(hip, ref far, 2f, 1.8f, Vector3.UnitZ);
        Assert.InRange(Vector3.Distance(hip, far), 3.7f, 3.8f);
    }

    [Fact]
    public void AboutRotatesAroundThePivot()
    {
        var pivot = new Vector3(0, 1, 0.5f);
        var m = UnitRig.About(pivot, Matrix4x4.CreateRotationX(-0.4f), Matrix4x4.CreateTranslation(10, 0, 0));
        Assert.True(Vector3.Distance(pivot + new Vector3(10, 0, 0), Vector3.Transform(pivot, m)) < 1e-4f);
        Assert.Equal(0.3f, UnitRig.ClimbPitch(3, 10), 1);
        Assert.Equal(0.5f, UnitRig.ClimbPitch(30, 1), 4);
        Assert.Equal(0.11f, UnitRig.HoverTilt(2, 4), 4);
    }

    [Fact]
    public void LegPoseKeepsBonesRigidAndPutsTheFootOnASlope()
    {
        var hip = new Vector3(0.3f, 1.0f, 0);
        var knee0 = new Vector3(0.3f, 0.55f, 0.15f);
        var foot0 = new Vector3(0.3f, 0, 0.05f);
        float up = Vector3.Distance(hip, knee0), lo = Vector3.Distance(knee0, foot0);
        var bend = Vector3.UnitZ;
        // Rest: both bones keep the rest pose.
        var f = foot0;
        var (u, l) = UnitRig.LegPose(hip, knee0, foot0, bend, up, lo, ref f);
        Assert.True(Vector3.Distance(Vector3.Transform(knee0, u), knee0) < 1e-3f);
        Assert.True(Vector3.Distance(Vector3.Transform(foot0, l), foot0) < 1e-3f);
        // On a slope (ground = 0.2 x), mid-stance and mid-swing: the lower bone's rest foot lands on the target,
        // the knee of both bones meets, bone lengths hold.
        Func<float, float, float> ground = (x, z) => 0.2f * x + 0.05f * z;
        foreach (float phase in (ReadOnlySpan<float>)[0.3f, 1.5f, 4.0f])
        {
            var t = UnitRig.Foot(foot0, Vector3.UnitZ, 0.3f, 0.2f, 1f, phase, ground);
            var target = t;
            (u, l) = UnitRig.LegPose(hip, knee0, foot0, bend, up, lo, ref t);
            var kneeU = Vector3.Transform(knee0, u);
            var kneeL = Vector3.Transform(knee0, l);
            var footL = Vector3.Transform(foot0, l);
            Assert.True(Vector3.Distance(kneeU, kneeL) < 1e-3f, $"knee joint at phase {phase}");
            Assert.True(Vector3.Distance(footL, t) < 1e-3f, $"foot at phase {phase}");
            Assert.Equal(up, Vector3.Distance(Vector3.Transform(hip, u), kneeU), 3);
            if (phase < MathF.PI) Assert.Equal(ground(footL.X, footL.Z), footL.Y, 2); // stance: on the ground
            Assert.True(Vector3.Distance(target, t) < 0.02f, $"reachable target kept at phase {phase}");
        }
    }

    [Fact]
    public void SplitOffMovesOnlyTheMarkedFaces()
    {
        var b = new MeshBuilder();
        b.Box(Vector3.Zero, Vector3.One, Mat.M(100, 100, 100));
        int v0 = b.VertexCount;
        b.Box(new Vector3(2, 0, 0), Vector3.One, Mat.M(100, 100, 100));
        b.Part("barrel0", v0, RigChannel.Pitch, Vector3.Zero);
        int tris = b.TriangleCount;
        var p = b.SplitOff(b.Parts![0].V0, b.Parts[0].V1);
        Assert.Equal(tris, b.TriangleCount + p.TriangleCount);
        Assert.Equal(tris / 2, p.TriangleCount);
        Assert.All(p.Positions, q => Assert.True(q.X > 1.4f));
    }

    [Fact]
    public void FromToTurnsOneDirectionOntoAnother()
    {
        var a = Vector3.Normalize(new Vector3(0, -1, 0.2f));
        var b = Vector3.Normalize(new Vector3(0.3f, -0.8f, -0.4f));
        Assert.True(Vector3.Distance(Vector3.Transform(a, UnitRig.FromTo(a, b)), b) < 1e-4f);
        Assert.True(Vector3.Distance(Vector3.Transform(a, UnitRig.FromTo(a, -a)), -a) < 1e-4f);
    }

    [Fact]
    public void WalkerStandsOnThePlaneUnderItsFeet()
    {
        // A slope of 0.2 along x with a bump under the centre: the plane ignores the bump and keeps the slope.
        static float Ground(float x, float z) => 0.2f * x + (x * x + z * z < 1f ? 1.5f : 0f);
        var (h, n) = UnitRig.GroundPlane(Ground, 0, 0, 4f);
        Assert.Equal(0f, h, 4);
        Assert.Equal(-0.2f / MathF.Sqrt(1.04f), n.X, 4);
        Assert.Equal(0f, n.Z, 4);
        // A foot on a high bump stays below its hip, a foot in a hole does not hang the leg straight down.
        Assert.Equal(0.45f, UnitRig.FootGround(3f, 1f), 4);
        Assert.Equal(-0.6f, UnitRig.FootGround(-3f, 1f), 4);
        Assert.Equal(0.2f, UnitRig.FootGround(0.2f, 1f), 4);
    }

    [Fact]
    public void TreadPhaseFollowsTheDistanceAndWraps()
    {
        Assert.Equal(0f, UnitRig.TreadPhase(0f), 4);
        Assert.Equal(3.5f, UnitRig.TreadPhase(3.5f), 4);
        Assert.Equal(1f, UnitRig.TreadPhase(UnitRig.TreadWrap + 1f), 3);
        Assert.InRange(UnitRig.TreadPhase(-1f), 0f, UnitRig.TreadWrap);
    }

    [Fact]
    public void StructurePartsMoveOnlyWhileWorking()
    {
        // Factory arm: rest when idle, within ±amount while building.
        Assert.Equal(0f, UnitRig.WorkSlide(3.3f, 0.5f, 7, false));
        for (float t = 0; t < 5; t += 0.37f) Assert.InRange(UnitRig.WorkSlide(t, 0.5f, 7, true), -0.5f, 0.5f);
        Assert.NotEqual(UnitRig.WorkSlide(0.2f, 0.5f, 7, true), UnitRig.WorkSlide(1.2f, 0.5f, 7, true));
        // Build light: steady when idle, off part of the time while building.
        int on = 0;
        for (int i = 0; i < 100; i++) { Assert.True(UnitRig.LightOn(i * 0.037f, 3, 0, false)); if (UnitRig.LightOn(i * 0.037f, 3, 0, true)) on++; }
        Assert.InRange(on, 30, 70);
        // Mex piston: never below its rest pose, up to the stroke while running, still when paused.
        float max = 0;
        for (float t = 0; t < 3; t += 0.05f) { float y = UnitRig.PumpLift(t, 0.2f, 1, UnitRig.PartPhase(new Vector3(1, 0, 1)), true); Assert.InRange(y, 0f, 0.2f); max = MathF.Max(max, y); }
        Assert.True(max > 0.19f);
        Assert.Equal(0f, UnitRig.PumpLift(1.3f, 0.2f, 1, 0, false));
        Assert.NotEqual(UnitRig.PartPhase(new Vector3(1, 0, 1)), UnitRig.PartPhase(new Vector3(-1, 0, 1)));
    }
}
