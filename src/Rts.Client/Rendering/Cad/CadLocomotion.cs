using System.Diagnostics;
using System.Numerics;

namespace Rts.Client.Rendering.Cad;

/// <summary>(Track C, G3) One leg chain measured once from a model's glb and roles, at a given scale (model frame).</summary>
public sealed class CadLegDef
{
    /// <summary>Foot heights off the modelled one (shares of the leg's length, up positive) at which the stride was measured, and the
    /// share of the level stride each way that is left there.</summary>
    public static readonly float[] Heights = [-0.2f, -0.1f, 0f, 0.05f, 0.1f, 0.15f, 0.2f];
    public readonly float[] HeightShareZ = new float[7], HeightShareX = new float[7];

    /// <summary>Pose node indices, ordered root → distal (3..5 joints).</summary>
    public int[] Nodes = [];
    /// <summary>Parent node the leg hangs from (0 = static hull, or a spine segment).</summary>
    public int ParentNode;
    /// <summary>Pivot of the first joint in the model frame at rest.</summary>
    public Vector3 HipRest;
    /// <summary>Contact point measured on the bottom of the distal joint's pieces, in the model frame at rest.</summary>
    public Vector3 FootRest;
    /// <summary>Total articulated chain length (hip → joint pivots → foot), in game units at this scale.</summary>
    public float LinkLength;
    /// <summary>Rest vertical drop from hip to foot (positive when foot is below hip).</summary>
    public float RestDrop;
    /// <summary>Conservative horizontal reach around <see cref="FootRest"/> inside the chain's limits (game units).</summary>
    public float Reach;
    /// <summary>Half the stride along the travel direction (game units), measured with the IK solver.</summary>
    public float MaxHalfStride;
    /// <summary>Half the stride forward and sideways in the parent's frame (game units), 0 where the chain cannot move that way.</summary>
    public float HalfStrideZ, HalfStrideX;
    /// <summary>Recommended swing clearance height above ground (game units).</summary>
    public float StepLift;
    /// <summary>Side relative to the straightened parent segment: +1 left (+X), -1 right (-X), 0 centred.</summary>
    public int Side;
    /// <summary>Longitudinal coordinate along the straightened body (larger = closer to the front +Z).</summary>
    public float BodyZ;
    /// <summary>Pair index from front (0) to back (<see cref="PairCount"/> - 1).</summary>
    public int PairIndex;
    /// <summary>Total longitudinal pairs in the rig.</summary>
    public int PairCount;
    /// <summary>Cycle phase offset in [0, 1): wave along the body, opposite sides 0.5 apart.</summary>
    public float PhaseOffset;
    /// <summary>The offset the gait really uses: <see cref="StartOffset"/> + share of the way × <see cref="JoinShift"/>. At the start
    /// neighbours and the two sides alternate (two groups), so every leg lifts before it is out of reach; while walking each leg's turns
    /// come a little sooner until the wave of <see cref="PhaseOffset"/> is formed (every offset moved by the same constant).</summary>
    public float StartOffset, JoinShift;
    /// <summary>Rest hip and foot positions in the straightened body frame (model frame).</summary>
    public Vector3 StraightHip, StraightFoot;
    /// <summary>The node index of each leg joint that belongs to this leg's <see cref="ParentNode"/> subtree.</summary>
    public float GroundOffset;
}

/// <summary>(Track C, G3) One spine joint (yaw or pitch) belonging to a forward or backward branch from the root.</summary>
public sealed class CadSpineJointDef
{
    /// <summary>Pose node index.</summary>
    public int Node;
    /// <summary>Parent pose node index (0 = static hull, or the preceding spine joint).</summary>
    public int ParentNode;
    /// <summary><see cref="CadJointRole.SpineYaw"/> or <see cref="CadJointRole.SpinePitch"/>.</summary>
    public CadJointRole Role;
    /// <summary>Branch index (0, 1, ...) from the root.</summary>
    public int ChainIndex;
    /// <summary>+1 for a forward chain (toward +Z when straightened), -1 for a rear chain (toward -Z).</summary>
    public int ChainSign;
    /// <summary>Joint value (degrees) that makes this segment straight along the body axis (may differ from <c>Rest</c>).</summary>
    public float StraightValue;
    /// <summary>Rest pivot in the straightened body frame (model frame).</summary>
    public Vector3 StraightPivot;
    /// <summary>Distance along the straightened spine from the root (game units, always ≥ 0).</summary>
    public float ArcFromRoot;
    /// <summary>Segment length to the next spine pivot (or tip) in game units.</summary>
    public float SegmentLength;
    /// <summary>Measured local forward direction of the segment carried by this joint, at rest (unit XZ).</summary>
    public Vector3 RestSegmentDir;
    /// <summary>Horizontal pivot point of the next segment (or tip centroid) in model rest frame.</summary>
    public Vector3 ChildAnchorRest;
}

/// <summary>(Track C, G3) One branch of the spine starting at a direct child of the root.</summary>
public sealed class CadSpineChainDef
{
    /// <summary>+1 forward (+Z), -1 rear (-Z).</summary>
    public int Sign;
    /// <summary>Indices into <see cref="CadLocomotionRig.Spine"/>, ordered parents first.</summary>
    public int[] JointIndices = [];
    /// <summary>Total arc length from root to the tip of this chain (game units).</summary>
    public float TotalLength;
}

/// <summary>
/// (Track C, G3) Immutable locomotion rig built once per (<see cref="CadAsset"/>, scale) from explicit
/// <c>model.json</c> <c>locomotion</c> roles or from <see cref="CadRecognize.ClassifyRoles"/>. Pure, headless,
/// zero model names. A model with no qualifying legs and no spine gets <c>null</c> (unchanged to the bit).
/// </summary>
public sealed class CadLocomotionRig
{
    /// <summary>Minimum G2 recognition score accepted automatically (Medium band: 0.55).</summary>
    public const float MinConfidence = 0.55f;

    public readonly CadLegDef[] Legs;
    public readonly CadSpineJointDef[] Spine;
    public readonly CadSpineChainDef[] SpineChains;
    /// <summary>Node index → index in <see cref="Legs"/> if the node is the FIRST joint of a leg, else -1.</summary>
    public readonly int[] LegStartAtNode;
    /// <summary>Node index → index in <see cref="Legs"/> if the node belongs to any leg, else -1.</summary>
    public readonly int[] LegOfNode;
    /// <summary>Node index → index in <see cref="Spine"/> if the node is a spine joint, else -1.</summary>
    public readonly int[] SpineAtNode;
    /// <summary>Rest ground height in model frame (the lowest measured foot Y).</summary>
    public readonly float GroundY;
    /// <summary>Average articulated leg length (game units).</summary>
    public readonly float AvgLegLength;
    /// <summary>Stance share of the gait cycle (0..1).</summary>
    public readonly float Duty;
    /// <summary>Where the cycle waits while the body stands: from here the longest wait of a foot for its first step is the
    /// shortest, so no leg is left far behind when the body sets off.</summary>
    public float StartCycle { get; private set; }
    /// <summary>Gait cycles from the start until the legs are in their wave; 0 = they start in it (one or two pairs).</summary>
    public float JoinCycles { get; private set; }
    /// <summary>Body travel per full gait cycle (game units).</summary>
    public readonly float CycleDistance;
    /// <summary>Most gait cycles a second its legs can follow under <see cref="CadGait.MaxJointRateDegPerSec"/> (measured with the
    /// solver along every way each leg can stride). The gait never runs faster; 0 = no legs.</summary>
    public float MaxCycleRate { get; private set; }
    /// <summary>The fastest straight walk with no foot sliding (game units a second). Above it the planted feet slip by the excess.</summary>
    public float MaxWalkSpeed { get; private set; }
    /// <summary>Maximum distance of any leg hip from the body origin in the XZ plane (game units).</summary>
    public readonly float MaxHipRadius;
    /// <summary>Node → it is a leg joint or hangs from one: posed after the gait, which needs the matrices of all the others.</summary>
    public readonly bool[] AfterLegs;
    /// <summary>Straightened-pose matrices for every node (model frame, computed once at load).</summary>
    public readonly Matrix4x4[] StraightWorld;
    /// <summary>Joint values for the straightened pose (degrees / mm).</summary>
    public readonly float[] StraightValues;
    /// <summary>Skipped low-confidence chains/joints reported once at build time.</summary>
    public readonly string[] Warnings;
    /// <summary>Wall time of <see cref="Build"/> in milliseconds (includes recognition when inferred).</summary>
    public readonly double BuildMs;
    /// <summary>Part of <see cref="BuildMs"/> spent walking each leg's strides (<see cref="WalkableHalf"/>).</summary>
    public double StrideCheckMs { get; private set; }

    private CadLocomotionRig(
        CadLegDef[] legs,
        CadSpineJointDef[] spine,
        CadSpineChainDef[] spineChains,
        int nodeCount,
        float groundY,
        float avgLegLength,
        float duty,
        float cycleDistance,
        float maxHipRadius,
        Matrix4x4[] straightWorld,
        float[] straightValues,
        string[] warnings,
        double buildMs)
    {
        Legs = legs;
        Spine = spine;
        SpineChains = spineChains;
        GroundY = groundY;
        AvgLegLength = avgLegLength;
        Duty = duty;
        CycleDistance = cycleDistance;
        MaxHipRadius = maxHipRadius;
        StraightWorld = straightWorld;
        StraightValues = straightValues;
        Warnings = warnings;
        BuildMs = buildMs;

        LegStartAtNode = new int[nodeCount];
        LegOfNode = new int[nodeCount];
        SpineAtNode = new int[nodeCount];
        Array.Fill(LegStartAtNode, -1);
        Array.Fill(LegOfNode, -1);
        Array.Fill(SpineAtNode, -1);
        for (int i = 0; i < legs.Length; i++)
        {
            LegStartAtNode[legs[i].Nodes[0]] = i;
            foreach (int n in legs[i].Nodes) LegOfNode[n] = i;
        }
        for (int i = 0; i < spine.Length; i++) SpineAtNode[spine[i].Node] = i;
        AfterLegs = new bool[nodeCount];
    }

    /// <summary>Builds the rig for <paramref name="pose"/>, or returns <c>null</c> when the model has no usable legs or spine.</summary>
    public static CadLocomotionRig? Build(CadAsset a, CadPose pose, bool logWarnings = true)
    {
        var sw = Stopwatch.StartNew();
        var strideCheck = new Stopwatch();
        var warnings = new List<string>();
        var nodes = a.Nodes;
        int nCount = nodes.Length;
        if (nCount <= 1 || a.Glb == null) return null; // no geometry (a test asset): nothing to walk on

        var rawLegs = new List<int[]>();
        var rawSpine = new List<(int Node, CadJointRole Role)>();

        if (a.Manifest.Locomotion != null)
        {
            foreach (var chain in a.Manifest.Locomotion.Legs)
            {
                var ids = chain.Select(a.NodeIndex).ToArray();
                if (ids.All(i => i > 0)) rawLegs.Add(ids);
            }
            foreach (var (jn, role) in a.Manifest.Locomotion.Spine)
            {
                int idx = a.NodeIndex(jn);
                if (idx > 0 && role is CadJointRole.SpineYaw or CadJointRole.SpinePitch) rawSpine.Add((idx, role));
            }
        }
        else
        {
            var roles = CadRecognize.ClassifyRoles(a.Glb, a.Sheet);
            var roleByNode = new CadJointRole[nCount];
            var scoreByNode = new float[nCount];
            for (int i = 0; i < roles.Length; i++)
            {
                int idx = a.NodeIndex(roles[i].Joint);
                if (idx <= 0) continue;
                roleByNode[idx] = roles[i].Role;
                scoreByNode[idx] = roles[i].Score;
            }
            ExtractFromRoles(nodes, roleByNode, scoreByNode, rawLegs, rawSpine, warnings);
        }

        if (rawLegs.Count == 0 && rawSpine.Count == 0)
        {
            LogWarnings(a.Name, warnings, logWarnings);
            return null;
        }

        // Build children lists once.
        var children = new List<int>[nCount];
        for (int i = 0; i < nCount; i++) children[i] = new List<int>();
        for (int i = 1; i < nCount; i++) children[nodes[i].Parent].Add(i);

        // Build spine definitions & compute straightened pose (handles curled rest poses like centipiede_eroe).
        var straightValues = new float[nCount];
        pose.Rest(straightValues);
        var straightWorld = new Matrix4x4[nCount];
        pose.Compute(straightValues, straightWorld);

        var (spineDefs, spineChains) = BuildSpine(a, pose, rawSpine, children, straightValues, straightWorld);

        // Measure legs using both rest (for local contact/length) and straightened pose (for side & longitudinal order).
        var legs = new List<CadLegDef>(rawLegs.Count);
        foreach (var chain in rawLegs)
        {
            var def = MeasureLeg(a, pose, chain, straightWorld, spineDefs, strideCheck);
            legs.Add(def);
        }

        float groundY = legs.Count > 0 ? legs.Min(l => l.FootRest.Y) : 0f;
        float avgLen = legs.Count > 0 ? legs.Average(l => l.LinkLength) : 0f;
        foreach (var l in legs) l.GroundOffset = l.FootRest.Y - groundY;

        // Sort legs front → back, then left → right, and assign pairs & wave phase offsets.
        var (duty, cycleDist) = AssignGaitLayout(legs);

        float maxHipR = 0f;
        foreach (var l in legs)
        {
            float r = MathF.Sqrt(l.StraightHip.X * l.StraightHip.X + l.StraightHip.Z * l.StraightHip.Z);
            if (r > maxHipR) maxHipR = r;
        }
        maxHipR = MathF.Max(maxHipR, avgLen * 0.5f);

        LogWarnings(a.Name, warnings, logWarnings);
        var rig = new CadLocomotionRig(
            legs.ToArray(), spineDefs, spineChains, nCount, groundY, avgLen, duty, cycleDist, maxHipR,
            straightWorld, straightValues, warnings.ToArray(), sw.Elapsed.TotalMilliseconds);
        for (int n = 1; n < nCount; n++) rig.AfterLegs[n] = rig.LegOfNode[n] >= 0 || rig.AfterLegs[nodes[n].Parent];
        if (rig.Legs.Length > 0)
        {
            rig.StartCycle = BestStart(rig.Legs, duty);
            rig.JoinCycles = rig.Legs.Max(l => l.JoinShift) / JoinRate;
            rig.MeasureTopSpeed(pose);
            if (logWarnings)
                Console.WriteLine(FormattableString.Invariant(
                    $"cad: locomotion '{a.Name}': max walk speed {rig.MaxWalkSpeed:0.00} units/s ({rig.MaxWalkSpeed / rig.AvgLegLength:0.00} leg lengths/s)"));
        }
        rig.StrideCheckMs = strideCheck.Elapsed.TotalMilliseconds;
        return rig;
    }

    private static float BestStart(CadLegDef[] legs, float duty)
    {
        const int steps = 200;
        float best = 0f, bestWait = float.MaxValue, swing = 1f - duty;
        for (int k = 0; k < steps; k++)
        {
            float c = k / (float)steps, longest = 0f, sum = 0f;
            foreach (var leg in legs)
            {
                float p = c + leg.StartOffset;
                p -= MathF.Floor(p);
                // a turn that began a little ago is taken at once (from the ground, with what is left of it); a later one is lost until next cycle
                float wait = p < duty ? duty - p : p < duty + 0.4f * swing ? 0f : 1f - p + duty;
                longest = MathF.Max(longest, wait);
                sum += wait;
            }
            float cost = longest + 0.01f * sum / legs.Length;
            if (cost < bestWait) (best, bestWait) = (c, cost);
        }
        return best;
    }

    /// <summary>The most a leg's turns come sooner while it joins the wave (share of a cycle per cycle): its stance and swing are then
    /// shorter by 1 + this, which the margin of <see cref="RateShare"/> covers.</summary>
    public const float JoinRate = 0.15f;
    /// <summary>Share of the joint rate cap a straight walk may use: the rest is for turning, slopes and a late step.</summary>
    public const float RateShare = 0.75f;
    private const int PathSamples = 24;

    /// <summary>Walks every leg through one cycle in its parent's frame, along each way it can stride, and finds how much the fastest
    /// joint turns per cycle: that and the rate cap give the cycle rate the legs can follow.</summary>
    private void MeasureTopSpeed(CadPose pose)
    {
        float worst = 1e-3f, stride = float.MaxValue;
        foreach (var leg in Legs)
        {
            float floor = CadGait.MinHalfStrideShare * leg.LinkLength;
            // forward where the leg can, sideways for a leg that only moves that way
            stride = MathF.Min(stride, 2f * (leg.HalfStrideZ >= floor ? leg.HalfStrideZ : MathF.Max(leg.HalfStrideX, floor)));
            if (leg.HalfStrideZ >= floor)
                worst = MathF.Max(worst, MathF.Max(Walk(pose, leg, Vector3.UnitZ, leg.HalfStrideZ, Duty).Settled,
                    Walk(pose, leg, -Vector3.UnitZ, leg.HalfStrideZ, Duty).Settled));
            if (leg.HalfStrideX >= floor)
                worst = MathF.Max(worst, MathF.Max(Walk(pose, leg, Vector3.UnitX, leg.HalfStrideX, Duty).Settled,
                    Walk(pose, leg, -Vector3.UnitX, leg.HalfStrideX, Duty).Settled));
        }
        MaxCycleRate = RateShare * CadGait.MaxJointRateDegPerSec / worst;
        MaxWalkSpeed = MaxCycleRate * stride / Duty;
    }

    /// <summary>How much more a joint may turn per unit of foot travel over a whole stride than over its first quarter. A joint
    /// path without a break needs about the same all along (up to about twice, near the end of the reach); a solver that changes
    /// pose on the way turns many times more in one place.</summary>
    private const float MaxTurnGrowth = 2f;
    /// <summary>The share of a cycle a foot is down, as the probe walks it (the gait's, for two pairs of legs or more).</summary>
    private const float ProbeDuty = 0.6f;

    /// <summary>The longest half stride up to <paramref name="half"/> that the leg can walk along <paramref name="dir"/> and back:
    /// every point within <paramref name="tol"/> and no joint turning more than <see cref="MaxTurnGrowth"/> allows.</summary>
    private static float WalkableHalf(CadPose pose, CadLegDef leg, Vector3 dir, float half, float tol)
    {
        if (half <= 0f) return 0f;
        float near = 0.25f * half;
        float ahead = MaxTurnGrowth * Walk(pose, leg, dir, near, ProbeDuty).Turn / near;
        float back = MaxTurnGrowth * Walk(pose, leg, -dir, near, ProbeDuty).Turn / near;
        bool Walkable(float h)
        {
            var a = Walk(pose, leg, dir, h, ProbeDuty);
            if (a.Error > tol || a.Turn > ahead * h) return false;
            var b = Walk(pose, leg, -dir, h, ProbeDuty);
            return b.Error <= tol && b.Turn <= back * h;
        }
        if (Walkable(half)) return half;
        float lo = 0f, hi = half;
        for (int iter = 0; iter < 6; iter++)
        {
            float mid = (lo + hi) * 0.5f;
            if (Walkable(mid)) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    /// <summary>Walks a stride of this half length as the gait does: from standing to its start, then two cycles of swing and stance
    /// without a break, each solve warm-started from the last. Turns are the largest joint turn per unit of gait cycle (degrees),
    /// over both cycles and over the second (settled) one; the error is the largest distance left to a point.</summary>
    private static (float Turn, float Settled, float Error) Walk(CadPose pose, CadLegDef leg, Vector3 dir, float half, float duty)
    {
        const int approach = 8;
        var nodes = pose.Asset.Nodes;
        int m = leg.Nodes.Length;
        Span<float> q = stackalloc float[CadLegSolver.MaxChain];
        Span<float> was = stackalloc float[CadLegSolver.MaxChain];
        for (int j = 0; j < m; j++) q[j] = nodes[leg.Nodes[j]].Rest;
        for (int k = 1; k <= approach; k++) CadLegSolver.Solve(pose, leg, leg.FootRest - dir * (half * k / approach), q[..m]);
        float swing = 1f - duty, cycle = 2f * half / duty, most = 0f, settled = 0f, error = 0f;
        for (int pass = 0; pass < 2; pass++)
        {
            settled = 0f;
            for (int k = 1; k <= 2 * PathSamples; k++)
            {
                bool inSwing = k <= PathSamples;
                float s = (inSwing ? k : k - PathSamples) / (float)PathSamples;
                float along = inSwing ? -half + cycle * (s * s * (3f - 2f * s) - s * swing) : half - 2f * half * s;
                var at = leg.FootRest + dir * along;
                if (inSwing) at.Y += MathF.Sin(MathF.PI * s) * leg.StepLift;
                q[..m].CopyTo(was);
                error = MathF.Max(error, CadLegSolver.Solve(pose, leg, at, q[..m]));
                float share = (inSwing ? swing : duty) / PathSamples;
                for (int j = 0; j < m; j++)
                    if (nodes[leg.Nodes[j]].Kind != CadJointKind.Translation)
                        settled = MathF.Max(settled, MathF.Abs(q[j] - was[j]) / share);
            }
            most = MathF.Max(most, settled);
        }
        return (most, settled, error);
    }

    private static void LogWarnings(string name, List<string> warnings, bool log)
    {
        if (!log) return;
        foreach (var w in warnings) Console.WriteLine($"cad: locomotion '{name}': {w}");
    }

    private static bool IsLegRole(CadJointRole r) =>
        r is CadJointRole.LegCoxa or CadJointRole.LegFemur or CadJointRole.LegKnee or CadJointRole.LegAnkle;

    private static void ExtractFromRoles(
        CadNode[] nodes,
        CadJointRole[] roleByNode,
        float[] scoreByNode,
        List<int[]> rawLegs,
        List<(int Node, CadJointRole Role)> rawSpine,
        List<string> warnings)
    {
        var children = new List<int>[nodes.Length];
        for (int i = 0; i < nodes.Length; i++) children[i] = new List<int>();
        for (int i = 1; i < nodes.Length; i++) children[nodes[i].Parent].Add(i);

        var visited = new HashSet<int>();
        for (int n = 1; n < nodes.Length; n++)
        {
            if (visited.Contains(n) || !IsLegRole(roleByNode[n])) continue;
            if (nodes[n].Parent > 0 && IsLegRole(roleByNode[nodes[n].Parent])) continue;

            var chain = new List<int>();
            float minScore = float.MaxValue;
            int cur = n;
            while (cur > 0 && IsLegRole(roleByNode[cur]))
            {
                visited.Add(cur);
                chain.Add(cur);
                minScore = MathF.Min(minScore, scoreByNode[cur]);
                int next = -1;
                foreach (int c in children[cur])
                    if (IsLegRole(roleByNode[c])) { next = c; break; }
                cur = next;
            }
            if (chain.Count < 3 || chain.Count > 5)
            {
                warnings.Add($"skipped leg starting at '{nodes[n].Name}' ({chain.Count} joints, expected 3..5)");
                continue;
            }
            if (minScore < MinConfidence)
            {
                warnings.Add(FormattableString.Invariant($"skipped leg starting at '{nodes[n].Name}' (confidence {minScore:0.00} < {MinConfidence:0.00})"));
                continue;
            }
            rawLegs.Add(chain.ToArray());
        }

        for (int n = 1; n < nodes.Length; n++)
        {
            var r = roleByNode[n];
            if (r is not (CadJointRole.SpineYaw or CadJointRole.SpinePitch)) continue;
            if (scoreByNode[n] < MinConfidence)
            {
                warnings.Add(FormattableString.Invariant($"skipped spine joint '{nodes[n].Name}' (confidence {scoreByNode[n]:0.00} < {MinConfidence:0.00})"));
                continue;
            }
            rawSpine.Add((n, r));
        }
    }

    private static (CadSpineJointDef[] Defs, CadSpineChainDef[] Chains) BuildSpine(
        CadAsset a,
        CadPose pose,
        List<(int Node, CadJointRole Role)> rawSpine,
        List<int>[] children,
        float[] straightValues,
        Matrix4x4[] straightWorld)
    {
        if (rawSpine.Count == 0) return ([], []);
        var nodes = a.Nodes;
        var roleOf = new Dictionary<int, CadJointRole>();
        foreach (var (n, r) in rawSpine) roleOf[n] = r;

        // Collect direct spine branch roots (spine nodes whose parent is NOT a spine node).
        var branchRoots = rawSpine.Select(s => s.Node)
            .Where(n => !roleOf.ContainsKey(nodes[n].Parent))
            .OrderBy(n => n)
            .ToList();

        var defs = new List<CadSpineJointDef>(rawSpine.Count);
        var chains = new List<CadSpineChainDef>(branchRoots.Count);

        for (int ci = 0; ci < branchRoots.Count; ci++)
        {
            int rootNode = branchRoots[ci];
            int parentOfRoot = nodes[rootNode].Parent;
            // Determine forward (+1) vs rear (-1) branch from root pivot's Z relative to parent origin.
            float relZ = pose.Pivots[rootNode].Z - (parentOfRoot > 0 ? pose.Pivots[parentOfRoot].Z : 0f);
            int sign = relZ >= 0f ? 1 : -1;
            var targetDir = new Vector3(0f, 0f, sign);

            // Walk this branch in topological (parent-first) order.
            var branchNodes = new List<int>();
            var queue = new Queue<int>();
            queue.Enqueue(rootNode);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                branchNodes.Add(cur);
                foreach (int ch in children[cur])
                    if (roleOf.ContainsKey(ch)) queue.Enqueue(ch);
            }
            branchNodes.Sort(); // Nodes are ordered parents first in CadAsset.

            var chainJointIndices = new List<int>(branchNodes.Count);
            float arc = 0f;
            Vector3 prevPivot = Vector3.Zero;
            bool hasPrev = false;

            foreach (int n in branchNodes)
            {
                var role = roleOf[n];
                int parent = nodes[n].Parent;
                var pivotRest = pose.Pivots[n];

                // Find the next distinct spine pivot downstream (or piece centroid if tip segment).
                Vector3 anchorRest = FindChildAnchorRest(a, pose, n, pivotRest, roleOf, children);
                var segRestVec = anchorRest - pivotRest;
                segRestVec.Y = 0f;
                Vector3 segRestDir = segRestVec.LengthSquared() > 1e-6f ? Vector3.Normalize(segRestVec) : targetDir;
                float segLen = segRestVec.Length();

                // Straighten yaw joint incrementally in world frame (parents are already straightened).
                float straightVal = nodes[n].Rest;
                if (role == CadJointRole.SpineYaw)
                {
                    var pw = straightWorld[parent];
                    var curPivot = Vector3.Transform(pivotRest, pw);
                    var curAnchor = Vector3.Transform(anchorRest, pw);
                    var curDir = curAnchor - curPivot;
                    curDir.Y = 0f;
                    if (curDir.LengthSquared() > 1e-6f)
                    {
                        curDir = Vector3.Normalize(curDir);
                        var ax = Vector3.TransformNormal(pose.Axes[n], pw);
                        if (ax.LengthSquared() > 1e-6f)
                        {
                            ax = Vector3.Normalize(ax);
                            float deltaDeg = SignedAngleAboutAxis(ax, curDir, targetDir) * (180f / MathF.PI);
                            straightVal = CadPose.Limit(nodes[n], nodes[n].Rest + deltaDeg);
                        }
                    }
                }
                straightValues[n] = straightVal;
                pose.ComputeNode(n, straightVal, straightWorld);

                var straightPivot = Vector3.Transform(pivotRest, straightWorld[parent]);
                if (!hasPrev)
                {
                    arc = MathF.Sqrt(straightPivot.X * straightPivot.X + straightPivot.Z * straightPivot.Z);
                    hasPrev = true;
                }
                else
                {
                    var d = straightPivot - prevPivot;
                    d.Y = 0f;
                    arc += d.Length();
                }
                prevPivot = straightPivot;

                int di = defs.Count;
                chainJointIndices.Add(di);
                defs.Add(new CadSpineJointDef
                {
                    Node = n,
                    ParentNode = parent,
                    Role = role,
                    ChainIndex = ci,
                    ChainSign = sign,
                    StraightValue = straightVal,
                    StraightPivot = straightPivot,
                    ArcFromRoot = arc,
                    SegmentLength = segLen,
                    RestSegmentDir = segRestDir,
                    ChildAnchorRest = anchorRest,
                });
            }

            chains.Add(new CadSpineChainDef
            {
                Sign = sign,
                JointIndices = chainJointIndices.ToArray(),
                TotalLength = arc,
            });
        }

        // Update all non-spine nodes in straightWorld so legs inherit straightened parent matrices.
        for (int n = 1; n < nodes.Length; n++)
            if (!roleOf.ContainsKey(n)) pose.ComputeNode(n, straightValues[n], straightWorld);

        return (defs.ToArray(), chains.ToArray());
    }

    /// <summary>Metres of the model: a point this near a spine pivot, seen from above, gives no direction to its segment.</summary>
    private const float NearAnchorM = 0.1f;

    private static Vector3 FindChildAnchorRest(
        CadAsset a,
        CadPose pose,
        int node,
        Vector3 pivotRest,
        Dictionary<int, CadJointRole> spineRoles,
        List<int>[] children)
    {
        // Prefer the first descendant spine pivot at a different horizontal position (more than NearAnchorM of the model). A point
        // nearer than that says nothing about the direction: a hinge's own pieces centre a few centimetres off its pivot.
        var queue = new Queue<int>();
        foreach (int ch in children[node]) queue.Enqueue(ch);
        Vector3 bestDiffPivot = pivotRest;
        float near = NearAnchorM * pose.Scale; // scaled: the stage (metres) and the game must build the same rig
        float bestDistSq = near * near;
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            if (spineRoles.ContainsKey(cur))
            {
                var p = pose.Pivots[cur];
                var d = p - pivotRest;
                d.Y = 0f;
                float ls = d.LengthSquared();
                if (ls > bestDistSq) return p; // direct child segment pivot!
                foreach (int ch in children[cur]) queue.Enqueue(ch);
            }
        }
        // Tip segment: average centroid of own pieces (and immediate non-spine children's pivots) that differ from pivot.
        Vector3 sum = Vector3.Zero;
        int count = 0;
        foreach (int pi in a.Nodes[node].Pieces)
        {
            var piece = a.Glb.Pieces[pi];
            var xf = CadFrame.PieceToModel(piece.Local, pose.Scale);
            for (int v = 0; v < piece.Positions.Length; v += Math.Max(1, piece.Positions.Length / 32))
            {
                sum += Vector3.Transform(piece.Positions[v], xf);
                count++;
            }
        }
        if (count > 0)
        {
            var c = sum / count;
            if ((new Vector2(c.X - pivotRest.X, c.Z - pivotRest.Z)).LengthSquared() > bestDistSq) return c;
        }
        // Fallback: mirror from parent pivot outward.
        int parent = a.Nodes[node].Parent;
        if (parent > 0)
        {
            var outVec = pivotRest - pose.Pivots[parent];
            outVec.Y = 0f;
            if (outVec.LengthSquared() > bestDistSq) return pivotRest + outVec;
        }
        return bestDiffPivot;
    }

    /// <summary>Share of the measured reach a stride uses: the margin is for turning and for a landing that leads the body.</summary>
    public const float StrideShare = 0.92f;

    private static CadLegDef MeasureLeg(
        CadAsset a,
        CadPose pose,
        int[] chain,
        Matrix4x4[] straightWorld,
        CadSpineJointDef[] spineDefs,
        Stopwatch strideCheck)
    {
        int parent = a.Nodes[chain[0]].Parent;
        var hipRest = pose.Pivots[chain[0]];
        var footRest = MeasureFootRest(a, pose, chain);

        float linkLen = 0f;
        for (int i = 0; i < chain.Length - 1; i++)
            linkLen += Vector3.Distance(pose.Pivots[chain[i]], pose.Pivots[chain[i + 1]]);
        linkLen += Vector3.Distance(pose.Pivots[chain[^1]], footRest);
        linkLen = MathF.Max(linkLen, 1e-4f);

        float restDrop = hipRest.Y - footRest.Y;

        float stepLift = Math.Clamp(linkLen * 0.07f, 0.03f * pose.Scale, linkLen * 0.14f);

        var pw = straightWorld[parent];
        var sHip = Vector3.Transform(hipRest, pw);
        var sFoot = Vector3.Transform(footRest, pw);

        // Determine left (+1) / right (-1) / centre (0) relative to the straightened parent segment.
        int side = 0;
        float lateral = sFoot.X - (parent > 0 ? sHip.X : 0f);
        if (MathF.Abs(lateral) > 0.05f * linkLen) side = lateral > 0f ? 1 : -1;
        else if (MathF.Abs(sFoot.X) > 0.05f * linkLen) side = sFoot.X > 0f ? 1 : -1;

        var def = new CadLegDef
        {
            Nodes = chain,
            ParentNode = parent,
            HipRest = hipRest,
            FootRest = footRest,
            LinkLength = linkLen,
            RestDrop = restDrop,
            Reach = linkLen * 0.25f,
            MaxHalfStride = linkLen * 0.12f,
            StepLift = stepLift,
            Side = side,
            BodyZ = sHip.Z,
            StraightHip = sHip,
            StraightFoot = sFoot,
        };

        // Measure actual reachable radius and forward/backward half-stride with the IK solver inside joint limits.
        // Uses 80% of the verified IK-solvable distance so both stance and swing arc stay well inside limits.
        var restQ = new float[chain.Length];
        for (int i = 0; i < chain.Length; i++) restQ[i] = a.Nodes[chain[i]].Rest;
        float tol = 0.005f * linkLen; // 0.5% margin (half the 1% acceptance cap)

        float probeMax = MathF.Max(linkLen * 0.45f, 0.1f);
        float zFwd = ProbeReach(pose, def, restQ, new Vector3(0f, 0f, 1f), stepLift, probeMax, tol);
        float zBack = ProbeReach(pose, def, restQ, new Vector3(0f, 0f, -1f), stepLift, probeMax, tol);
        float xOut = ProbeReach(pose, def, restQ, new Vector3(1f, 0f, 0f), stepLift, probeMax, tol);
        float xIn = ProbeReach(pose, def, restQ, new Vector3(-1f, 0f, 0f), stepLift, probeMax, tol);

        float zSym = MathF.Min(zFwd, zBack);
        float xSym = MathF.Min(xOut, xIn);
        // Planar legs (no coxa, e.g. 3-joint legs swinging in XY) may have tiny Z reach and large X reach.
        float primary = MathF.Max(zSym, xSym);
        def.Reach = MathF.Max(primary * 0.90f, linkLen * 0.08f);
        // Half-stride along forward (+Z) axis when the leg can move in Z; otherwise fall back to X so planar legs still step.
        // The probe reached each point from rest; the gait walks from one to the next, which may end in another pose of the leg.
        strideCheck.Start();
        def.HalfStrideZ = WalkableHalf(pose, def, Vector3.UnitZ, zSym * StrideShare, tol);
        def.HalfStrideX = WalkableHalf(pose, def, Vector3.UnitX, xSym * StrideShare, tol);
        strideCheck.Stop();
        // How the stride shrinks with a foot higher or lower than modelled (a long body on a slope).
        for (int h = 0; h < CadLegDef.Heights.Length; h++)
        {
            float dy = CadLegDef.Heights[h] * linkLen;
            float At(Vector3 dir) => ProbeReach(pose, def, restQ, dir, stepLift, probeMax, tol, dy);
            def.HeightShareZ[h] = dy == 0f || zSym <= 0f ? 1f : MathF.Min(1f, MathF.Min(At(Vector3.UnitZ), At(-Vector3.UnitZ)) / zSym);
            def.HeightShareX[h] = dy == 0f || xSym <= 0f ? 1f : MathF.Min(1f, MathF.Min(At(Vector3.UnitX), At(-Vector3.UnitX)) / xSym);
        }
        float walked = zSym >= 0.04f * linkLen ? def.HalfStrideZ : MathF.Max(def.HalfStrideZ, def.HalfStrideX);
        def.MaxHalfStride = MathF.Max(walked, linkLen * 0.04f);
        return def;
    }

    /// <summary>A swing at duty 0.6, in the body's frame: (share of the half stride, share of the lift), from the middle outwards.</summary>
    private static readonly (float Along, float Up)[] SwingProfile =
        [(0f, 1f), (0.5f, 0.95f), (0.81f, 0.71f), (1.04f, 0.31f), (1f, 0f)];

    /// <summary>Binary-searches the largest distance along unit horizontal <paramref name="dir"/> at which
    /// a stride's ground contact and swing arc solve within <paramref name="tol"/> inside joint limits.</summary>
    private static float ProbeReach(
        CadPose pose,
        CadLegDef leg,
        ReadOnlySpan<float> restQ,
        Vector3 dir,
        float lift,
        float maxDist,
        float tol,
        float height = 0f)
    {
        Span<float> q = stackalloc float[CadLegSolver.MaxChain];
        float lo = 0f, hi = maxDist;
        for (int iter = 0; iter < 8; iter++)
        {
            float mid = (lo + hi) * 0.5f;
            restQ.CopyTo(q);
            // The points a stride of this half length passes through: its end on the ground, and on the way a swing's arc (which
            // is high only near the middle, never at the ends).
            bool ok = true;
            foreach (var (along, up) in SwingProfile)
                if (CadLegSolver.Solve(pose, leg, leg.FootRest + dir * (mid * along) + new Vector3(0f, height + lift * up, 0f), q, tol * 0.25f, 24) > tol)
                {
                    ok = false;
                    break;
                }
            if (ok) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    /// <summary>Measures the ground contact point on the bottom of the distal joint's pieces (or nearest ancestor with pieces).</summary>
    public static Vector3 MeasureFootRest(CadAsset a, CadPose pose, int[] chain)
    {
        for (int ci = chain.Length - 1; ci >= 0; ci--)
        {
            var pieces = a.Nodes[chain[ci]].Pieces;
            if (pieces.Length == 0) continue;
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (int pi in pieces)
            {
                var piece = a.Glb.Pieces[pi];
                var xf = CadFrame.PieceToModel(piece.Local, pose.Scale);
                foreach (var v in piece.Positions)
                {
                    float y = Vector3.Transform(v, xf).Y;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            float band = MathF.Max((maxY - minY) * 0.08f, 0.005f * pose.Scale);
            float sumX = 0f, sumZ = 0f;
            int count = 0;
            foreach (int pi in pieces)
            {
                var piece = a.Glb.Pieces[pi];
                var xf = CadFrame.PieceToModel(piece.Local, pose.Scale);
                foreach (var v in piece.Positions)
                {
                    var w = Vector3.Transform(v, xf);
                    if (w.Y <= minY + band)
                    {
                        sumX += w.X;
                        sumZ += w.Z;
                        count++;
                    }
                }
            }
            if (count > 0) return new Vector3(sumX / count, minY, sumZ / count);
        }
        return pose.Pivots[chain[^1]];
    }

    private static (float Duty, float CycleDistance) AssignGaitLayout(List<CadLegDef> legs)
    {
        if (legs.Count == 0) return (0.65f, 1f);
        // Group longitudinal pairs using BodyZ tolerance (15% of average leg length).
        float avgLen = legs.Average(l => l.LinkLength);
        float pairTol = MathF.Max(0.15f * avgLen, 1e-3f);
        var sorted = legs.OrderByDescending(l => l.BodyZ).ThenByDescending(l => l.Side).ToList();

        var pairZs = new List<float>();
        foreach (var l in sorted)
        {
            int pair = -1;
            for (int p = 0; p < pairZs.Count; p++)
                if (MathF.Abs(pairZs[p] - l.BodyZ) <= pairTol) { pair = p; break; }
            if (pair < 0) { pair = pairZs.Count; pairZs.Add(l.BodyZ); }
            l.PairIndex = pair;
        }
        int pairCount = pairZs.Count;
        foreach (var l in legs) l.PairCount = pairCount;

        // Duty factor & wave step guarantee:
        //   - For N >= 4 (pairCount >= 2): two neighbours on the same side NEVER swing together (swing < min(step, 1 - step)),
        //     and at least half of all feet stay planted at every phase.
        //   - Opposite sides of a pair are exactly 0.5 apart.
        // One fixed duty, not one that changes with pace: a duty that moves would shift lift points in mid walk (and with them the
        // footholds at different frame rates). 0.6 leaves a swing of 0.4 of the cycle, the longest the wave below allows with a margin:
        // a shorter one makes the joints race.
        float duty = legs.Count == 1 ? 0.65f : 0.60f;
        float step = pairCount switch
        {
            <= 1 => 0f,
            2 => 0.50f,
            _ => 0.42f, // metachronal wave: swing 0.40 < 0.42, so neighbours of a side never overlap
        };

        // In each pair, assign L (+1 or 0) base phase and R (-1) base + 0.5.
        var pairCountsSide = new Dictionary<(int Pair, int Side), int>();
        foreach (var l in sorted)
        {
            float basePhase = (l.PairIndex * step) % 1f;
            float sideOff = l.Side < 0 ? 0.5f : 0f;
            var key = (l.PairIndex, l.Side);
            pairCountsSide.TryGetValue(key, out int extra);
            pairCountsSide[key] = extra + 1;
            // If a synthetic model puts multiple legs at the same side & Z, offset them half-cycle apart.
            float phase = (basePhase + sideOff + (extra % 2) * 0.5f) % 1f;
            l.PhaseOffset = phase < 0f ? phase + 1f : phase;
            // The start has two alternating groups (a half cycle from neighbour to neighbour) instead of the wave; the way from one to
            // the other goes only forward in phase (a turn that comes sooner is always within reach) and evenly from pair to pair, so
            // neighbours stay at least a swing apart all the way.
            float apart = step - 0.5f;
            float start = l.PhaseOffset - l.PairIndex * MathF.Min(apart, 0f);
            l.StartOffset = start - MathF.Floor(start);
            l.JoinShift = -MathF.Min(apart, 0f) * (pairCount - 1 - l.PairIndex);
        }

        // Cycle distance derived from the smallest safe half-stride across all legs so fast units step faster.
        float minStride = legs.Min(l => l.MaxHalfStride * 2f);
        float cycleDist = MathF.Max(minStride / MathF.Max(duty, 0.25f), avgLen * 0.25f);
        return (duty, cycleDist);
    }

    /// <summary>Signed angle (radians, -π..π) about unit <paramref name="axis"/> turning horizontal <paramref name="from"/> onto <paramref name="to"/>.</summary>
    public static float SignedAngleAboutAxis(Vector3 axis, Vector3 from, Vector3 to)
    {
        float s = Vector3.Dot(axis, Vector3.Cross(from, to));
        float c = Vector3.Dot(from, to);
        return MathF.Atan2(s, c);
    }
}
