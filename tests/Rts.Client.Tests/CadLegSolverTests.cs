using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) Tests for <see cref="CadLegSolver"/>: Jacobian sign vs finite differences,
/// convergence on 3/4-joint tilted-axis legs, limit safety, out-of-reach behavior, zero allocations, and real cadlab legs.</summary>
public class CadLegSolverTests
{
    private readonly ITestOutputHelper _out;
    public CadLegSolverTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void AStrideAsItIsWalkedNeverFlipsTheLegToAnotherPose()
    {
        // A four-joint leg whose knee and ankle axes are 2.8 degrees off the body's: every point of its sideways stride solves when
        // reached from rest, but walked in one go the solver changes pose half way.
        var asset = LegTestModels.CreateSingleLeg("flip",
            "3637.17 1338.29 2750\t0.0343097 -0.7062739 0.7071068\t0\t-40\t40",
            "3616.58 1762.06 2325.74\t0.9988222 0.0485212 0\t-2.651174\t-60\t60",
            "3548.73 3158.91 2260.98\t0.9988222 0.0485212 0\t-99.30082\t-114\t0",
            "3566.81 2786.58 500\t0.9988222 0.0485212 0\t11.95199\t-90\t110");
        var pose = new CadPose(asset, 1.0f);
        var leg = pose.Locomotion!.Legs[0];
        float floor = CadGait.MinHalfStrideShare * leg.LinkLength;
        foreach (var (name, dir, half) in new[]
        {
            ("+z", Vector3.UnitZ, leg.HalfStrideZ), ("-z", -Vector3.UnitZ, leg.HalfStrideZ),
            ("+x", Vector3.UnitX, leg.HalfStrideX), ("-x", -Vector3.UnitX, leg.HalfStrideX),
        })
        {
            Assert.True(half >= floor, $"{name}: stride {half / leg.LinkLength:0.000} of the leg is under the floor");
            // joint turn per unit of foot travel: what the whole stride needs against what its first quarter needs
            var (nearTurn, _) = WalkCycle(pose, leg, dir, half * 0.25f);
            var (turn, error) = WalkCycle(pose, leg, dir, half);
            float ratio = turn / half / (nearTurn / (half * 0.25f));
            _out.WriteLine($"{name}: half={half / leg.LinkLength:0.000} of the leg, turn {turn:0} deg/cycle, {ratio:0.0}x the near-rest need, error {error / leg.LinkLength:P2}");
            Assert.True(error <= 0.005f * leg.LinkLength, $"{name}: error {error / leg.LinkLength:P2} of the leg");
            Assert.True(ratio <= 2f, $"{name}: a joint turns {ratio:0.0}x more per unit of travel than near rest");
        }
    }

    /// <summary>Walks two cycles (duty 0.6) warm-started from standing: (largest joint turn per unit of cycle, largest error).</summary>
    private static (float Turn, float Error) WalkCycle(CadPose pose, CadLegDef leg, Vector3 dir, float half)
    {
        var q = leg.Nodes.Select(n => pose.Asset.Nodes[n].Rest).ToArray();
        for (int k = 1; k <= 16; k++) CadLegSolver.Solve(pose, leg, leg.FootRest - dir * (half * k / 16f), q);
        var was = new float[q.Length];
        float turn = 0f, error = 0f, cycle = 2f * half / 0.6f;
        for (int pass = 0; pass < 2; pass++)
            for (int k = 1; k <= 120; k++)
            {
                bool swing = k <= 60;
                float s = (swing ? k : k - 60) / 60f;
                float along = swing ? -half + cycle * (s * s * (3f - 2f * s) - s * 0.4f) : half - 2f * half * s;
                var at = leg.FootRest + dir * along;
                if (swing) at.Y += MathF.Sin(MathF.PI * s) * leg.StepLift;
                q.CopyTo(was, 0);
                error = MathF.Max(error, CadLegSolver.Solve(pose, leg, at, q));
                for (int j = 0; j < q.Length; j++) turn = MathF.Max(turn, MathF.Abs(q[j] - was[j]) / ((swing ? 0.4f : 0.6f) / 60f));
            }
        return (turn, error);
    }

    [Fact]
    public void JacobianMatchesFiniteDifferencesOnTiltedFourJointLeg()
    {
        var asset = LegTestModels.CreateAsset("jac", 1, 4, false, explicitManifest: true, biped: false);
        var pose = new CadPose(asset, 1.0f);
        var leg = pose.Locomotion!.Legs[0];
        float[] q = leg.Nodes.Select(n => asset.Nodes[n].Rest).ToArray();
        // Perturb away from rest so all axes are rotated.
        q[0] += 15f; q[1] -= 10f; q[2] += 12f; q[3] -= 8f;

        var cur = Matrix4x4.Identity;
        var locals = new Matrix4x4[q.Length];
        for (int i = 0; i < q.Length; i++)
        {
            int k = leg.Nodes[i];
            float d = q[i] - asset.Nodes[k].Rest;
            cur = Matrix4x4.CreateTranslation(-pose.Pivots[k]) * Matrix4x4.CreateFromAxisAngle(pose.Axes[k], d * MathF.PI / 180f) * Matrix4x4.CreateTranslation(pose.Pivots[k]) * cur;
            locals[i] = cur;
        }
        var foot = Vector3.Transform(leg.FootRest, cur);

        const float epsDeg = 0.01f;
        const float epsRad = epsDeg * MathF.PI / 180f;
        for (int i = 0; i < q.Length; i++)
        {
            var prev = i == 0 ? Matrix4x4.Identity : locals[i - 1];
            var piv = Vector3.Transform(pose.Pivots[leg.Nodes[i]], prev);
            var ax = Vector3.Normalize(Vector3.TransformNormal(pose.Axes[leg.Nodes[i]], prev));
            var analytic = Vector3.Cross(ax, foot - piv);

            float[] qp = (float[])q.Clone(); qp[i] += epsDeg;
            float[] qm = (float[])q.Clone(); qm[i] -= epsDeg;
            var num = (CadLegSolver.ForwardFoot(pose, leg, qp) - CadLegSolver.ForwardFoot(pose, leg, qm)) / (2f * epsRad);
            float diff = Vector3.Distance(analytic, num);
            Assert.True(diff < 1e-3f, $"joint {i}: analytic={analytic} numeric={num} diff={diff}");
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void SolverConvergesWithinLimitsAndAllocatesZeroBytes(int joints)
    {
        var asset = LegTestModels.CreateAsset($"ik_{joints}", 1, joints, false, explicitManifest: true, biped: false);
        var pose = new CadPose(asset, 1.0f);
        var leg = pose.Locomotion!.Legs[0];
        float[] q = leg.Nodes.Select(n => asset.Nodes[n].Rest).ToArray();

        // Only ask a 3-joint planar leg (no coxa) for targets inside its reachable plane (XY).
        Vector3[] offsets = joints == 3
            ? [
                new(leg.MaxHalfStride * 0.8f, 0f, 0f),
                new(-leg.MaxHalfStride * 0.8f, 0f, 0f),
                new(0f, leg.LinkLength * 0.08f, 0f),
                new(leg.MaxHalfStride * 0.4f, leg.LinkLength * 0.06f, 0f),
            ]
            : [
                new(0f, 0f, leg.MaxHalfStride * 0.8f),
                new(0f, 0f, -leg.MaxHalfStride * 0.8f),
                new(0f, leg.LinkLength * 0.08f, leg.MaxHalfStride * 0.4f),
                new(leg.MaxHalfStride * 0.35f, 0f, 0f),
                new(-leg.MaxHalfStride * 0.35f, 0f, 0f),
            ];

        float maxErr = 0f;
        foreach (var off in offsets)
        {
            var target = leg.FootRest + off;
            float err = CadLegSolver.Solve(pose, leg, target, q);
            _out.WriteLine($"  j={joints} off=({off.X:0.00},{off.Y:0.00},{off.Z:0.00}) => err={err:0.0000} ({err / leg.LinkLength * 100f:0.000}%) q=[{string.Join(", ", q.Select(x => $"{x:0.0}"))}]");
            maxErr = MathF.Max(maxErr, err);
            for (int i = 0; i < q.Length; i++)
            {
                var n = asset.Nodes[leg.Nodes[i]];
                Assert.InRange(q[i], n.Min, n.Max);
                Assert.True(float.IsFinite(q[i]));
            }
            float checkErr = Vector3.Distance(CadLegSolver.ForwardFoot(pose, leg, q), target);
            Assert.Equal(err, checkErr, 4);
        }
        _out.WriteLine($"joints={joints} maxErr={maxErr / leg.LinkLength * 100f:0.000}% of legLen ({maxErr:0.0000} u)");
        Assert.True(maxErr <= 0.01f * leg.LinkLength, $"residual {maxErr} > 1% of {leg.LinkLength}");

        // Out-of-reach target stays finite and strictly within limits.
        float farErr = CadLegSolver.Solve(pose, leg, leg.FootRest + new Vector3(0f, 0f, leg.LinkLength * 5f), q);
        Assert.True(float.IsFinite(farErr) && farErr > 0.1f * leg.LinkLength);
        for (int i = 0; i < q.Length; i++)
        {
            var n = asset.Nodes[leg.Nodes[i]];
            Assert.InRange(q[i], n.Min, n.Max);
        }

        // Zero allocations per solve call.
        var t = leg.FootRest + new Vector3(0f, 0.02f, leg.MaxHalfStride * 0.5f);
        CadLegSolver.Solve(pose, leg, t, q);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) CadLegSolver.Solve(pose, leg, t, q);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    [Fact]
    public void RealCadLabLegsReachMeasuredStrideTargetsWhenPresent()
    {
        string lab = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../cadlab"));
        if (!Directory.Exists(lab)) return;
        foreach (string name in new[] { "zampa", "centipiede_tronco", "centipiede", "centipiede_eroe" })
        {
            string dir = Path.Combine(lab, name);
            if (!Directory.Exists(dir)) continue;
            var a = CadAsset.Load(name, dir);
            var pose = new CadPose(a, 1.0f);
            var rig = pose.Locomotion!;
            float maxPct = 0f;
            int tested = 0;
            // Test all legs on smaller models, and a representative subset across front/mid/rear on huge ones.
            foreach (var leg in rig.Legs)
            {
                float[] q = leg.Nodes.Select(n => a.Nodes[n].Rest).ToArray();
                // the points a swing passes through (share of the half stride, share of the lift): it is never high at its ends
                foreach (var (along, up) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0.81f, 0.71f), (-0.81f, 0.71f), (0f, 0f) })
                {
                    var target = leg.FootRest + new Vector3(0f, up * leg.StepLift, along * leg.MaxHalfStride);
                    float err = CadLegSolver.Solve(pose, leg, target, q);
                    float pct = err / leg.LinkLength * 100f;
                    if (pct > maxPct) maxPct = pct;
                    for (int i = 0; i < q.Length; i++)
                        Assert.InRange(q[i], a.Nodes[leg.Nodes[i]].Min, a.Nodes[leg.Nodes[i]].Max);
                    Assert.True(float.IsFinite(err));
                    if (name == "zampa")
                        _out.WriteLine($"  zampa target along={along:0.00} up={up:0.00} => err={err:0.0000} ({pct:0.000}%) q=[{string.Join(", ", q.Select(x => $"{x:0.0}"))}]");
                }
                tested++;
            }
            var l0 = rig.Legs[0];
            _out.WriteLine($"{name}: legs={tested} reach={l0.Reach:0.00}m halfStride={l0.MaxHalfStride:0.00}m lift={l0.StepLift:0.00}m linkLen={l0.LinkLength:0.00}m maxErr={maxPct:0.000}% build={rig.BuildMs:0.0}ms");
            Assert.True(maxPct <= 1.0f, $"{name} max residual {maxPct:0.000}% > 1%");
        }
    }
}
