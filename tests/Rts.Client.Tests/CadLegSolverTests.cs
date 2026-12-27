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
