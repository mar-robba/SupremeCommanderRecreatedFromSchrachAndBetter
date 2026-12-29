using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G2) The leg rules of <see cref="CadRecognize"/>: which joint chains are legs, and which chains look like a leg
/// whether a rule took them or not.</summary>
public static partial class CadRecognize
{
    /// <summary>A hinge that raises its part more than it turns it on the ground: its axis is nearer the ground plane than the
    /// vertical (under 45° to it). The plane a leg with such hinges moves in is then nearer upright than flat, so the foot can be
    /// lifted and put down; the legs of a sprawled walker, set on a diagonal of the hull, have axes tilted like this.</summary>
    private static bool IsPitchHinge(Vector3 axis) => MathF.Abs(axis.Z) < MathF.Sqrt(0.5f);

    private static float GroundMm(JointFacts[] facts) =>
        facts.SelectMany(f => f.OwnPieces).Select(p => p.MinMm.Z).DefaultIfEmpty(0f).Min() is var lowest ? MathF.Min(lowest, 0f) : 0f;

    /// <summary>The part moved by this joint comes down to the ground at rest: its lowest point is within a tenth of the height of
    /// <paramref name="fromZ"/> above it.</summary>
    private static bool ReachesGround(JointFacts f, float fromZ, float ground) =>
        f.SubtreePieces.Count > 0 && f.SubtreePieces.Min(p => p.MinMm.Z) - ground <= 0.1f * (fromZ - ground);

    /// <summary>The joints of one limb from <paramref name="start"/> down. At a fork the limb goes on only when all children but one
    /// are side linkages: short (a strut and its rod: at most two joints) and ending well off the ground, as a hydraulic piston
    /// beside a shin does. Any other fork ends the chain.</summary>
    private static List<int> LimbChain(JointFacts[] facts, int start, float ground)
    {
        var chain = new List<int> { start };
        int cur = start;
        while (facts[cur].Children.Count > 0)
        {
            var next = facts[cur].Children;
            if (next.Count > 1)
            {
                float from = facts[cur].Joint.PivotMm.Z;
                next = next.Where(c => facts[c].Subtree.Count > 2 || ReachesGround(facts[c], from, ground)).ToList();
                if (next.Count != 1) break;
            }
            cur = next[0];
            chain.Add(cur);
        }
        return chain;
    }

    /// <summary>The limbs of a model that look like legs, whatever the leg rule says of them: at least three hinges in a row, none
    /// turning all round, that start above the ground and come down to it, with no wheel, belt or barrel under them. Each is the
    /// names of its joints, root first. <see cref="CadCheck"/> fails a model that has one no leg walks.</summary>
    public static string[][] LegLikeLimbs(GlbModel glb, KinematicSheet sheet)
    {
        var facts = BuildJointFacts(sheet, BuildPieceFacts(glb));
        ClassifyAll(facts, sheet);
        float ground = GroundMm(facts);
        var limbs = new List<string[]>();
        var taken = new HashSet<int>();
        for (int i = 0; i < facts.Length; i++)
        {
            if (taken.Contains(i)) continue;
            var chain = LimbChain(facts, i, ground);
            // the hinges at the end of the chain: a slide or a full turn above them (a lifting pelvis) is not part of the leg
            int first = chain.Count;
            while (first > 0 && facts[chain[first - 1]] is var f && f.Joint.Kind == CadJointKind.Rotation && !f.Wraps) first--;
            var hinges = chain.Skip(first).ToList();
            if (hinges.Count < 3) continue;
            var root = facts[hinges[0]];
            if (root.SubHasBarrel || root.Subtree.Any(k => facts[k].Role == CadJointRole.Wheel || facts[k].HasBeltAttached)) continue;
            if (!ReachesGround(facts[hinges[^1]], root.Joint.PivotMm.Z, ground)) continue;
            foreach (int k in hinges) taken.Add(k);
            limbs.Add(hinges.Select(k => facts[k].Joint.Name).ToArray());
        }
        return limbs.ToArray();
    }

    // ------------------------------------------------------------------ the leg rule

    private static void ClassifyLegChains(JointFacts[] facts)
    {
        // A leg chain is a serial chain of 3-5 revolute joints with no barrels/wheels/belts where the lower links
        // share a near-parallel pitch axis (works even on curved spines like centipiede_eroe).
        float ground = GroundMm(facts);
        var used = new HashSet<int>();
        for (int i = 0; i < facts.Length; i++)
        {
            var root = facts[i];
            if (root.Role != CadJointRole.Unknown || used.Contains(i) || root.Joint.Kind != CadJointKind.Rotation) continue;
            if (root.SubHasBarrel || root.Subtree.Any(k => facts[k].Role == CadJointRole.Wheel || facts[k].HasBeltAttached)) continue;
            var chain = LimbChain(facts, i, ground);
            if (chain.Count < 3 || chain.Count > 5) continue;
            if (chain.Any(k => facts[k].Role != CadJointRole.Unknown || facts[k].Joint.Kind != CadJointKind.Rotation)) continue;

            // Check that the last >= 2 links are pitch hinges with mutually parallel axes (dot >= 0.9).
            var lower = chain.Skip(chain.Count >= 4 ? 1 : 0).ToList();
            if (!lower.All(k => IsPitchHinge(facts[k].Joint.Axis))) continue;
            var refAx = facts[lower[0]].Joint.Axis;
            if (!lower.All(k => MathF.Abs(Vector3.Dot(facts[k].Joint.Axis, refAx)) >= 0.90f)) continue;

            // Check name cues or downward geometry (leaf lower than root).
            bool nameLeg = chain.Any(k => HasAny(facts[k].NameTokens, LegGroupTokens) || HasAny(facts[k].NameTokens, LegCoxaTokens) ||
                HasAny(facts[k].NameTokens, LegFemurTokens) || HasAny(facts[k].NameTokens, LegKneeTokens) || HasAny(facts[k].NameTokens, LegAnkleTokens));
            bool downward = facts[chain[^1]].OwnMinMm.Z < facts[chain[0]].Joint.PivotMm.Z - 50f;
            if (!nameLeg && !downward) continue;

            float baseScore = nameLeg && downward ? 0.95f : downward ? 0.80f : 0.72f;
            for (int c = 0; c < chain.Count; c++)
            {
                var jf = facts[chain[c]];
                used.Add(chain[c]);
                CadJointRole role = (chain.Count, c) switch
                {
                    (4, 0) => CadJointRole.LegCoxa,
                    (4, 1) => CadJointRole.LegFemur,
                    (4, 2) => CadJointRole.LegKnee,
                    (4, 3) => CadJointRole.LegAnkle,
                    (3, 0) => CadJointRole.LegFemur,
                    (3, 1) => CadJointRole.LegKnee,
                    (3, 2) => CadJointRole.LegAnkle,
                    _ => c == 0 ? CadJointRole.LegCoxa : c == chain.Count - 1 ? CadJointRole.LegAnkle : c == 1 ? CadJointRole.LegFemur : CadJointRole.LegKnee,
                };
                string ev = nameLeg
                    ? $"link {c + 1}/{chain.Count} of parallel-axis leg chain (downward={downward}, leg name token)"
                    : $"link {c + 1}/{chain.Count} of serial chain with parallel pitch axes reaching downward";
                Set(jf, role, baseScore, ev, "IK gait waits for module G3");
            }
        }
    }
}
