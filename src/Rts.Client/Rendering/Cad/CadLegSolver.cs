using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>
/// (Track C, G3) General zero-allocation inverse kinematics solver for a 3–5 joint leg chain with arbitrary
/// (including tilted) axes and hard joint limits. Uses adaptive Levenberg-Marquardt Damped Least Squares with
/// active-set limit projection, operating in the local frame of the leg's <see cref="CadLegDef.ParentNode"/>.
/// Always warm-starts from <c>q</c>, runs a fixed maximum number of iterations, and returns the best in-limits pose
/// (never NaN, never snaps on out-of-reach targets).
/// </summary>
public static class CadLegSolver
{
    public const int MaxChain = 6;
    public const int DefaultMaxIterations = 18;
    private const float RadToDeg = 180f / MathF.PI;
    private const float MaxIterStepDeg = 30f;

    /// <summary>Exact inverse of a rigid row-vector matrix (orthonormal 3×3 + translation).</summary>
    public static Matrix4x4 InverseRigid(in Matrix4x4 m)
    {
        float tx = -(m.M41 * m.M11 + m.M42 * m.M12 + m.M43 * m.M13);
        float ty = -(m.M41 * m.M21 + m.M42 * m.M22 + m.M43 * m.M23);
        float tz = -(m.M41 * m.M31 + m.M42 * m.M32 + m.M43 * m.M33);
        return new Matrix4x4(
            m.M11, m.M21, m.M31, 0f,
            m.M12, m.M22, m.M32, 0f,
            m.M13, m.M23, m.M33, 0f,
            tx, ty, tz, 1f);
    }

    /// <summary>Forward kinematics of a leg's foot in its <see cref="CadLegDef.ParentNode"/> frame.</summary>
    public static Vector3 ForwardFoot(CadPose pose, CadLegDef leg, ReadOnlySpan<float> q)
    {
        var nodes = pose.Asset.Nodes;
        var chain = leg.Nodes;
        var cur = Matrix4x4.Identity;
        for (int i = 0; i < chain.Length; i++)
        {
            int k = chain[i];
            var n = nodes[k];
            float d = CadPose.Limit(n, q[i]) - n.Rest;
            if (d != 0f) cur = LocalMatrix(pose, k, d) * cur;
        }
        return Vector3.Transform(leg.FootRest, cur);
    }

    /// <summary>Solves <paramref name="q"/> (degrees / mm, warm-started from the previous frame) so the leg's foot
    /// reaches <paramref name="targetLocal"/> (in <see cref="CadLegDef.ParentNode"/> space). Returns the residual distance.</summary>
    public static float Solve(
        CadPose pose,
        CadLegDef leg,
        Vector3 targetLocal,
        Span<float> q,
        float tolerance = -1f,
        int maxIterations = DefaultMaxIterations)
    {
        var nodes = pose.Asset.Nodes;
        var chain = leg.Nodes;
        int m = chain.Length;
        if (m == 0 || m > MaxChain) return float.PositiveInfinity;

        if (tolerance < 0f) tolerance = 0.0005f * leg.LinkLength;
        float lambda = 0.04f * leg.LinkLength;
        float lambdaMin = 0.001f * leg.LinkLength;
        float lambdaMax = 8.0f * leg.LinkLength;

        Span<Matrix4x4> locals = stackalloc Matrix4x4[MaxChain];
        Span<Vector3> jac = stackalloc Vector3[MaxChain];
        Span<float> weights = stackalloc float[MaxChain];
        Span<float> bestQ = stackalloc float[MaxChain];
        Span<float> tryQ = stackalloc float[MaxChain];
        Span<float> dq = stackalloc float[MaxChain];
        Span<bool> active = stackalloc bool[MaxChain];

        // Lightly bias distal ankle joint(s) lower on 4+ joint legs so the upper leg carries most of the step.
        for (int i = 0; i < m; i++)
        {
            q[i] = CadPose.Limit(nodes[chain[i]], q[i]);
            weights[i] = (m >= 4 && i == m - 1) ? 0.35f : 1.0f;
            bestQ[i] = q[i];
        }

        var foot = EvaluateChain(pose, leg, q, locals);
        var errVec = targetLocal - foot;
        float bestErr = errVec.Length();
        if (bestErr <= tolerance) return bestErr;

        float maxIterStepMm = 0.25f * leg.LinkLength / MathF.Max(CadFrame.MmToM * pose.Scale, 1e-6f);

        for (int iter = 0; iter < maxIterations; iter++)
        {
            if (bestErr <= tolerance) break;

            // Compute weighted 3×m Jacobian in ParentNode space.
            for (int i = 0; i < m; i++)
            {
                int k = chain[i];
                var n = nodes[k];
                var prev = i == 0 ? Matrix4x4.Identity : locals[i - 1];
                var ax = Vector3.TransformNormal(pose.Axes[k], prev);
                float axLen = ax.Length();
                if (axLen > 1e-6f) ax /= axLen;
                if (n.Kind == CadJointKind.Translation)
                {
                    jac[i] = ax * (CadFrame.MmToM * pose.Scale * weights[i]);
                }
                else
                {
                    var piv = Vector3.Transform(pose.Pivots[k], prev);
                    jac[i] = Vector3.Cross(ax, foot - piv) * weights[i];
                }
            }

            // Active-set clamp: exclude joints already pushing past their limit.
            for (int i = 0; i < m; i++) active[i] = true;
            bool solvedStep = false;
            for (int pass = 0; pass < 3; pass++)
            {
                float lam2 = lambda * lambda;
                float a00 = lam2, a01 = 0f, a02 = 0f;
                float a11 = lam2, a12 = 0f, a22 = lam2;
                for (int i = 0; i < m; i++)
                {
                    if (!active[i]) continue;
                    var j = jac[i];
                    a00 += j.X * j.X; a01 += j.X * j.Y; a02 += j.X * j.Z;
                    a11 += j.Y * j.Y; a12 += j.Y * j.Z; a22 += j.Z * j.Z;
                }
                if (!SolveSym3(a00, a01, a02, a11, a12, a22, errVec, out var y)) break;

                bool clampedAny = false;
                float maxScale = 1f;
                for (int i = 0; i < m; i++)
                {
                    if (!active[i]) { dq[i] = 0f; continue; }
                    int k = chain[i];
                    var n = nodes[k];
                    float raw = Vector3.Dot(jac[i], y) * weights[i];
                    float delta = n.Kind == CadJointKind.Translation ? raw : raw * RadToDeg;
                    if (!float.IsFinite(delta)) delta = 0f;
                    // Check if joint is pinned at its limit and trying to go further out.
                    if ((q[i] <= n.Min + 1e-4f && delta < 0f) || (q[i] >= n.Max - 1e-4f && delta > 0f))
                    {
                        active[i] = false;
                        dq[i] = 0f;
                        clampedAny = true;
                        continue;
                    }
                    dq[i] = delta;
                    float cap = n.Kind == CadJointKind.Translation ? maxIterStepMm : MaxIterStepDeg;
                    if (MathF.Abs(delta) > cap)
                    {
                        float s = cap / MathF.Abs(delta);
                        if (s < maxScale) maxScale = s;
                    }
                }
                if (clampedAny) continue;

                for (int i = 0; i < m; i++)
                    tryQ[i] = CadPose.Limit(nodes[chain[i]], q[i] + dq[i] * maxScale);
                solvedStep = true;
                break;
            }

            if (!solvedStep) break;

            var tryFoot = EvaluateChain(pose, leg, tryQ, locals);
            var tryErrVec = targetLocal - tryFoot;
            float tryErr = tryErrVec.Length();

            if (tryErr < bestErr - 1e-7f)
            {
                for (int i = 0; i < m; i++) { q[i] = tryQ[i]; bestQ[i] = tryQ[i]; }
                foot = tryFoot;
                errVec = tryErrVec;
                bestErr = tryErr;
                lambda = MathF.Max(lambdaMin, lambda * 0.5f);
            }
            else
            {
                // Restore locals for current q on next iteration and increase damping.
                foot = EvaluateChain(pose, leg, q, locals);
                errVec = targetLocal - foot;
                lambda = MathF.Min(lambdaMax, lambda * 4.0f);
                if (lambda >= lambdaMax) break;
            }
        }

        for (int i = 0; i < m; i++) q[i] = bestQ[i];
        return bestErr;
    }

    private static Vector3 EvaluateChain(CadPose pose, CadLegDef leg, ReadOnlySpan<float> q, Span<Matrix4x4> locals)
    {
        var nodes = pose.Asset.Nodes;
        var chain = leg.Nodes;
        var cur = Matrix4x4.Identity;
        for (int i = 0; i < chain.Length; i++)
        {
            int k = chain[i];
            var n = nodes[k];
            float d = CadPose.Limit(n, q[i]) - n.Rest;
            if (d != 0f) cur = LocalMatrix(pose, k, d) * cur;
            locals[i] = cur;
        }
        return Vector3.Transform(leg.FootRest, cur);
    }

    private static Matrix4x4 LocalMatrix(CadPose pose, int k, float delta)
    {
        if (pose.Asset.Nodes[k].Kind == CadJointKind.Translation)
            return Matrix4x4.CreateTranslation(pose.Axes[k] * (delta * CadFrame.MmToM * pose.Scale));
        var p = pose.Pivots[k];
        return Matrix4x4.CreateTranslation(-p) * Matrix4x4.CreateFromAxisAngle(pose.Axes[k], delta * (MathF.PI / 180f)) * Matrix4x4.CreateTranslation(p);
    }

    /// <summary>Closed-form solver for a symmetric positive-definite 3×3 linear system A·x = b.</summary>
    private static bool SolveSym3(
        float a00, float a01, float a02,
        float a11, float a12, float a22,
        Vector3 b,
        out Vector3 x)
    {
        float c00 = a11 * a22 - a12 * a12;
        float c01 = a02 * a12 - a01 * a22;
        float c02 = a01 * a12 - a02 * a11;
        float det = a00 * c00 + a01 * c01 + a02 * c02;
        if (!float.IsFinite(det) || MathF.Abs(det) < 1e-18f)
        {
            x = Vector3.Zero;
            return false;
        }
        float c11 = a00 * a22 - a02 * a02;
        float c12 = a01 * a02 - a00 * a12;
        float c22 = a00 * a11 - a01 * a01;
        float invDet = 1f / det;
        x = new Vector3(
            (c00 * b.X + c01 * b.Y + c02 * b.Z) * invDet,
            (c01 * b.X + c11 * b.Y + c12 * b.Z) * invDet,
            (c02 * b.X + c12 * b.Y + c22 * b.Z) * invDet);
        return float.IsFinite(x.X) && float.IsFinite(x.Y) && float.IsFinite(x.Z);
    }
}
