using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>(Track C, G3) Tests for the locomotion manifest key, <see cref="CadLocomotionRig"/> measurement,
/// confidence filtering, curled spine straightening, and real <c>cadlab/</c> rig construction (skipped when absent).</summary>
public class CadLocomotionRigTests
{
    private readonly ITestOutputHelper _out;
    public CadLocomotionRigTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void ManifestLocomotionParsesValidatesAndRefusesInvalidEntries()
    {
        var glb = LegTestModels.BuildLegs(pairCount: 1, jointsPerLeg: 4, withSpine: true, out var sheet);
        string valid = """
            {
              "format": 1,
              "name": "syn",
              "fallbackShape": "tank",
              "materials": { "corazza": "hull" },
              "locomotion": {
                "legs": [
                  ["p0_l_j0", "p0_l_j1", "p0_l_j2", "p0_l_j3"],
                  ["p0_r_j0", "p0_r_j1", "p0_r_j2", "p0_r_j3"]
                ],
                "spine": {
                  "sp_f_yaw": "yaw",
                  "sp_f_pitch": "pitch"
                }
              }
            }
            """;
        var m = CadManifest.Parse(valid, "m.json");
        m.Check(glb, sheet);
        Assert.NotNull(m.Locomotion);
        Assert.Equal(2, m.Locomotion!.Legs.Length);
        Assert.Equal(2, m.Locomotion.Spine.Count);

        // Round-trip through CadRecognize.SerializeManifest
        string serialized = CadRecognize.SerializeManifest(m);
        var m2 = CadManifest.Parse(serialized, "m2.json");
        m2.Check(glb, sheet);
        Assert.Equal(2, m2.Locomotion!.Legs.Length);
        Assert.Equal(2, m2.Locomotion.Spine.Count);

        // Refusals
        Assert.Throws<CadFormatException>(() => CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","locomotion":{"foo":1}}""", "bad.json"));
        Assert.Throws<CadFormatException>(() => CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","locomotion":{"legs":[["a","b"]]}}""", "bad.json"));
        Assert.Throws<CadFormatException>(() => CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","locomotion":{"spine":{"sp_f_yaw":"roll"}}}""", "bad.json"));

        var dupLeg = CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","materials":{"corazza":"hull"},"locomotion":{"legs":[["p0_l_j0","p0_l_j1","p0_l_j2"],["p0_l_j0","p0_l_j1","p0_l_j3"]]}}""", "dup.json");
        Assert.Throws<CadFormatException>(() => dupLeg.Check(glb, sheet));

        var dupSpine = CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","materials":{"corazza":"hull"},"locomotion":{"legs":[["p0_l_j0","p0_l_j1","p0_l_j2"]],"spine":{"p0_l_j0":"yaw"}}}""", "dup2.json");
        Assert.Throws<CadFormatException>(() => dupSpine.Check(glb, sheet));

        var unknown = CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","materials":{"corazza":"hull"},"locomotion":{"spine":{"nope":"yaw"}}}""", "unk.json");
        Assert.Throws<CadFormatException>(() => unknown.Check(glb, sheet));

        var reversed = CadManifest.Parse(
            """{"format":1,"name":"syn","fallbackShape":"t","materials":{"corazza":"hull"},"locomotion":{"legs":[["p0_l_j2","p0_l_j1","p0_l_j0"]]}}""", "rev.json");
        Assert.Throws<CadFormatException>(() => reversed.Check(glb, sheet));
    }

    [Fact]
    public void HoverTankHasNoLocomotionRig()
    {
        var a = CadTestAsset.Asset;
        var pose = new CadPose(a, 0.22f);
        Assert.Null(pose.Locomotion);
    }

    [Theory]
    [InlineData(1, 4, false)]
    [InlineData(2, 3, false)]
    [InlineData(4, 4, false)]
    [InlineData(6, 4, true)]
    [InlineData(42, 4, true)]
    public void SyntheticModelsBuildValidRigs(int legCount, int jointsPerLeg, bool withSpine)
    {
        var asset = LegTestModels.CreateAsset($"syn_{legCount}_{jointsPerLeg}", legCount, jointsPerLeg, withSpine, explicitManifest: true);
        var pose = new CadPose(asset, 1.0f);
        var rig = pose.Locomotion;
        Assert.NotNull(rig);
        Assert.Equal(legCount, rig!.Legs.Length);
        Assert.Equal(withSpine, rig.Spine.Length > 0);
        foreach (var leg in rig.Legs)
        {
            Assert.Equal(jointsPerLeg, leg.Nodes.Length);
            Assert.True(leg.LinkLength > 0.5f);
            Assert.True(leg.Reach > 0.1f);
            Assert.True(leg.FootRest.Y <= 0.05f && leg.FootRest.Y >= -0.05f, $"foot Y={leg.FootRest.Y}");
        }
        if (legCount >= 4)
        {
            // Verify opposite sides are half a cycle apart within each pair.
            foreach (var grp in rig.Legs.GroupBy(l => l.PairIndex))
            {
                var l = grp.FirstOrDefault(x => x.Side > 0);
                var r = grp.FirstOrDefault(x => x.Side < 0);
                if (l != null && r != null)
                {
                    float diff = MathF.Abs(l.PhaseOffset - r.PhaseOffset);
                    diff = MathF.Min(diff, 1f - diff);
                    Assert.InRange(diff, 0.49f, 0.51f);
                }
            }
        }
        _out.WriteLine($"legs={legCount} joints={jointsPerLeg} spine={rig.Spine.Length} duty={rig.Duty:0.00} cycleDist={rig.CycleDistance:0.00} build={rig.BuildMs:0.00}ms");
    }

    [Fact]
    public void CadLabModelsBuildLocomotionRigsWhenPresent()
    {
        string lab = Path.Combine(AppContext.BaseDirectory, "../../../../../cadlab");
        lab = Path.GetFullPath(lab);
        if (!Directory.Exists(lab))
        {
            _out.WriteLine($"cadlab absent at {lab}: skipped");
            return;
        }
        foreach (var (name, expLegs, expSpine) in new[]
        {
            ("zampa", 1, 0),
            ("centipiede_tronco", 8, 6),
            ("centipiede", 22, 20),
            ("centipiede_eroe", 42, 40),
        })
        {
            string dir = Path.Combine(lab, name);
            if (!Directory.Exists(dir)) continue;
            var a = CadAsset.Load(name, dir);
            var pose = new CadPose(a, 1.0f);
            var rig = pose.Locomotion;
            Assert.NotNull(rig);
            Assert.Equal(expLegs, rig!.Legs.Length);
            Assert.Equal(expSpine, rig.Spine.Length);
            _out.WriteLine($"{name}: load={a.LoadMs:0.0}ms rigBuild(incl.G2)={rig.BuildMs:0.0}ms legs={rig.Legs.Length} spine={rig.Spine.Length} chains={rig.SpineChains.Length} avgLeg={rig.AvgLegLength:0.00}m duty={rig.Duty:0.00} warnings={rig.Warnings.Length}");
            float Share(Func<CadLegDef, float> f, bool max) => (max ? rig.Legs.Max(f) : rig.Legs.Min(f));
            _out.WriteLine($"{name}: walk={rig.MaxWalkSpeed:0.00}u/s ({rig.MaxWalkSpeed / rig.AvgLegLength:0.000} leg/s) cycleRate={rig.MaxCycleRate:0.000} halfZ/L={Share(l => l.HalfStrideZ / l.LinkLength, false):0.000}..{Share(l => l.HalfStrideZ / l.LinkLength, true):0.000} halfX/L={Share(l => l.HalfStrideX / l.LinkLength, false):0.000}..{Share(l => l.HalfStrideX / l.LinkLength, true):0.000} strideCheck={rig.StrideCheckMs:0.0}ms");

            if (name == "centipiede_eroe")
            {
                // Verify straightening actually reduces the spine yaw curl dramatically.
                float restMaxDeg = rig.Spine.Where(s => s.Role == CadJointRole.SpineYaw).Max(s => MathF.Abs(a.Nodes[s.Node].Rest));
                float maxStraightDiff = rig.Spine.Where(s => s.Role == CadJointRole.SpineYaw).Max(s => MathF.Abs(s.StraightValue - a.Nodes[s.Node].Rest));
                _out.WriteLine($"centipiede_eroe restMaxYaw={restMaxDeg:0.0}° maxStraightCorrection={maxStraightDiff:0.0}°");
                Assert.True(maxStraightDiff > 1.0f, "curled hero spine must be straightened away from rest");
                // Check straightened segment Z coordinates are roughly aligned along +Z / -Z (|X| << |Z|).
                var frontTip = rig.Spine.Where(s => s.ChainSign > 0).OrderByDescending(s => s.ArcFromRoot).First();
                var rearTip = rig.Spine.Where(s => s.ChainSign < 0).OrderByDescending(s => s.ArcFromRoot).First();
                _out.WriteLine($"straightened frontTip={frontTip.StraightPivot} rearTip={rearTip.StraightPivot}");
                Assert.True(MathF.Abs(frontTip.StraightPivot.X) < 1.0f, $"front tip X should be near 0, got {frontTip.StraightPivot.X}");
                Assert.True(MathF.Abs(rearTip.StraightPivot.X) < 1.0f, $"rear tip X should be near 0, got {rearTip.StraightPivot.X}");
            }
        }
    }
}

/// <summary>Shared synthetic walking-model builder for G3 tests (1, 2, 4, 6 and 42 legs; 3- and 4-joint legs; with/without spine).</summary>
internal static class LegTestModels
{
    public static GlbModel BuildLegs(int pairCount, int jointsPerLeg, bool withSpine, out KinematicSheet sheet, bool singleLegOnly = false, bool biped = true)
    {
        var pieces = new List<GlbPiece>();
        var lines = new List<string> { "# synthetic walker" };
        int pi = 0;

        // Static hull box resting at z = 1.0..1.5 m (CAD Z-up).
        pieces.Add(BoxPiece(pi++, "corazza", "hull/body", new Vector3(-0.6f, -0.5f, 1.0f), new Vector3(0.6f, 0.5f, 1.5f)));

        var spineJoints = new List<(string Name, float X)>();
        if (withSpine)
        {
            // Forward spine chain from root (x = 0) and rear spine chain.
            int segs = Math.Max(1, pairCount / 2);
            string prevF = "-";
            for (int s = 1; s <= segs; s++)
            {
                float x = s * 1.4f - 0.7f;
                string py = $"sp_f_yaw{(s == 1 ? "" : $"_{s}")}";
                string pp = $"sp_f_pitch{(s == 1 ? "" : $"_{s}")}";
                lines.Add(FormattableString.Invariant($"giunto\t{py}\t{prevF}\trotazione\t{x * 1000:0.#} 0 1200\t0 0 1\t0\t-25\t25"));
                lines.Add(FormattableString.Invariant($"giunto\t{pp}\t{py}\trotazione\t{x * 1000:0.#} 0 1200\t0 -1 0\t0\t-12\t12"));
                pieces.Add(BoxPiece(pi, "corazza", $"spine/f{s}", new Vector3(x - 0.1f, -0.3f, 1.0f), new Vector3(x + 0.5f, 0.3f, 1.4f)));
                lines.Add($"pezzo\t{pi}\t{pp}");
                pi++;
                spineJoints.Add((pp, x + 0.7f));
                prevF = pp;
            }
            string prevB = "-";
            for (int s = 1; s <= segs; s++)
            {
                float x = -(s * 1.4f - 0.7f);
                string py = $"sp_b_yaw{(s == 1 ? "" : $"_{s}")}";
                string pp = $"sp_b_pitch{(s == 1 ? "" : $"_{s}")}";
                lines.Add(FormattableString.Invariant($"giunto\t{py}\t{prevB}\trotazione\t{x * 1000:0.#} 0 1200\t0 0 -1\t0\t-25\t25"));
                lines.Add(FormattableString.Invariant($"giunto\t{pp}\t{py}\trotazione\t{x * 1000:0.#} 0 1200\t0 1 0\t0\t-12\t12"));
                pieces.Add(BoxPiece(pi, "corazza", $"spine/b{s}", new Vector3(x - 0.5f, -0.3f, 1.0f), new Vector3(x + 0.1f, 0.3f, 1.4f)));
                lines.Add($"pezzo\t{pi}\t{pp}");
                pi++;
                spineJoints.Add((pp, x - 0.7f));
                prevB = pp;
            }
        }

        // A leg with no coxa moves in one plane only: it must be the plane it walks in (pitch about the lateral axis, a biped's leg).
        // Legs: each leg reaches downward to CAD z = 0 (model Y = 0).
        int actualPairs = singleLegOnly ? 1 : pairCount;
        for (int p = 0; p < actualPairs; p++)
        {
            float px = actualPairs == 1 ? 0f : (p - (actualPairs - 1) * 0.5f) * 1.4f;
            string parent = "-";
            if (withSpine && spineJoints.Count > 0)
            {
                // Attach to nearest spine joint (or root if closest to 0).
                float bestDist = MathF.Abs(px);
                foreach (var (sn, sx) in spineJoints)
                {
                    float d = MathF.Abs(px - sx);
                    if (d < bestDist) { bestDist = d; parent = sn; }
                }
            }
            foreach (int side in singleLegOnly ? new[] { 1 } : new[] { 1, -1 })
            {
                string tag = side > 0 ? "l" : "r";
                float s = side;
                float hipY = 0.5f * s;
                float hipZ = 1.1f;
                string prefix = $"p{p}_{tag}";

                string? prev = parent;
                var jointNames = new List<string>();
                if (jointsPerLeg == 4)
                {
                    // Tilted 45° coxa axis, just like the real CAD legs!
                    string j0 = $"{prefix}_j0";
                    var ax = Vector3.Normalize(new Vector3(0f, -0.7071068f, 0.7071068f * s));
                    lines.Add(FormattableString.Invariant($"giunto\t{j0}\t{prev}\trotazione\t{px * 1000:0.#} {hipY * 1000:0.#} {hipZ * 1000:0.#}\t{ax.X:0.######} {ax.Y:0.######} {ax.Z:0.######}\t0\t-45\t45"));
                    pieces.Add(BoxPiece(pi, "corazza", $"{prefix}/coxa",
                        new Vector3(px - 0.08f, MathF.Min(hipY, hipY + 0.25f * s), hipZ - 0.08f),
                        new Vector3(px + 0.08f, MathF.Max(hipY, hipY + 0.25f * s), hipZ + 0.08f)));
                    lines.Add($"pezzo\t{pi}\t{j0}");
                    pi++;
                    jointNames.Add(j0);
                    prev = j0;
                }

                // Femur -> Knee -> Ankle, parallel horizontal CAD X axes.
                int start = jointsPerLeg == 4 ? 1 : 0;
                float fY = (jointsPerLeg == 4 ? 0.75f : 0.5f) * s;
                float fZ = 1.1f;
                float kY = fY + 0.7f * s;
                float kZ = 1.25f;
                float aY = fY + 0.45f * s; // tucked back slightly (like real CAD legs) so foot isn't collinear with 45° coxa axis
                float aZ = 0.25f;
                float xSign = s;

                if (jointsPerLeg == 3 && biped)
                {
                    float y = 0.5f * s;
                    (string Name, float X, float Z, float Home, float Min, float Max)[] chain =
                        [($"{prefix}_j0", px, 1.1f, 0, -65, 65), ($"{prefix}_j1", px + 0.45f, 0.7f, -90, -150, 0), ($"{prefix}_j2", px - 0.15f, 0.3f, 0, -90, 90)];
                    for (int i = 0; i < chain.Length; i++)
                    {
                        var c = chain[i];
                        var (ex, ez) = i < chain.Length - 1 ? (chain[i + 1].X, chain[i + 1].Z) : (px, 0f);
                        lines.Add(FormattableString.Invariant($"giunto\t{c.Name}\t{prev}\trotazione\t{c.X * 1000:0.#} {y * 1000:0.#} {c.Z * 1000:0.#}\t0 {s:0.#} 0\t{c.Home}\t{c.Min}\t{c.Max}"));
                        pieces.Add(BoxPiece(pi, "corazza", $"{prefix}/seg{i}",
                            new Vector3(MathF.Min(c.X, ex) - 0.05f, y - 0.06f, i == 2 ? 0f : MathF.Min(c.Z, ez)),
                            new Vector3(MathF.Max(c.X, ex) + 0.05f, y + 0.06f, MathF.Max(c.Z, ez) + 0.05f)));
                        lines.Add($"pezzo\t{pi}\t{c.Name}");
                        pi++;
                        prev = c.Name;
                    }
                    continue;
                }

                string jF = $"{prefix}_j{start}";
                lines.Add(FormattableString.Invariant($"giunto\t{jF}\t{prev}\trotazione\t{px * 1000:0.#} {fY * 1000:0.#} {fZ * 1000:0.#}\t{xSign:0.#} 0 0\t0\t-65\t65"));
                pieces.Add(BoxPiece(pi, "corazza", $"{prefix}/femur",
                    new Vector3(px - 0.06f, MathF.Min(fY, kY), fZ - 0.08f),
                    new Vector3(px + 0.06f, MathF.Max(fY, kY), kZ + 0.08f)));
                lines.Add($"pezzo\t{pi}\t{jF}");
                pi++;
                jointNames.Add(jF);

                string jK = $"{prefix}_j{start + 1}";
                lines.Add(FormattableString.Invariant($"giunto\t{jK}\t{jF}\trotazione\t{px * 1000:0.#} {kY * 1000:0.#} {kZ * 1000:0.#}\t{xSign:0.#} 0 0\t-90\t-150\t0"));
                pieces.Add(BoxPiece(pi, "corazza", $"{prefix}/knee",
                    new Vector3(px - 0.05f, MathF.Min(kY, aY) - 0.05f, aZ),
                    new Vector3(px + 0.05f, MathF.Max(kY, aY) + 0.05f, kZ)));
                lines.Add($"pezzo\t{pi}\t{jK}");
                pi++;
                jointNames.Add(jK);

                string jA = $"{prefix}_j{start + 2}";
                lines.Add(FormattableString.Invariant($"giunto\t{jA}\t{jK}\trotazione\t{px * 1000:0.#} {aY * 1000:0.#} {aZ * 1000:0.#}\t{xSign:0.#} 0 0\t0\t-90\t90"));
                pieces.Add(BoxPiece(pi, "corazza", $"{prefix}/ankle",
                    new Vector3(px - 0.06f, aY - 0.06f, 0.0f),
                    new Vector3(px + 0.06f, aY + 0.06f, aZ + 0.05f)));
                lines.Add($"pezzo\t{pi}\t{jA}");
                pi++;
                jointNames.Add(jA);
            }
        }

        sheet = KinematicSheet.Parse(string.Join('\n', lines), "syn.cinematica.txt", pieces.Count);
        return new GlbModel { File = "syn.glb", Root = CadFrame.ExpectedRoot, Pieces = pieces.ToArray() };
    }

    public static CadAsset CreateAsset(string name, int legCount, int jointsPerLeg, bool withSpine, bool explicitManifest = false, bool biped = true)
    {
        bool single = legCount == 1;
        int pairs = single ? 1 : legCount / 2;
        var glb = BuildLegs(pairs, jointsPerLeg, withSpine, out var sheet, singleLegOnly: single, biped: biped);
        var manifest = CadManifest.Default(name, glb, sheet, out _);
        manifest.FallbackShape = "tank";
        if (explicitManifest)
        {
            var legs = new List<string[]>();
            var spine = new List<(string, CadJointRole)>();
            foreach (var j in sheet.Joints)
            {
                if (j.Name.EndsWith("_j0"))
                {
                    var chain = new List<string> { j.Name };
                    string cur = j.Name;
                    while (true)
                    {
                        var next = sheet.Joints.FirstOrDefault(x => x.Parent == cur && x.Name.Contains("_j"));
                        if (next == null) break;
                        chain.Add(next.Name);
                        cur = next.Name;
                    }
                    legs.Add(chain.ToArray());
                }
                else if (j.Name.Contains("yaw")) spine.Add((j.Name, CadJointRole.SpineYaw));
                else if (j.Name.Contains("pitch")) spine.Add((j.Name, CadJointRole.SpinePitch));
            }
            manifest.Locomotion = new CadLocomotionManifest { Legs = legs.ToArray(), Spine = spine };
        }
        return Assemble(name, glb, sheet, manifest);
    }

    /// <summary>One leg hanging from the root with the given joints (hip first, CAD millimetres) and a small foot on the ground.</summary>
    public static CadAsset CreateSingleLeg(string name, params string[] joints)
    {
        var lines = new List<string> { "# one leg" };
        for (int i = 0; i < joints.Length; i++)
            lines.Add($"giunto\tleg_j{i}\t{(i == 0 ? "-" : $"leg_j{i - 1}")}\trotazione\t{joints[i]}");
        var foot = KinematicSheet.Parse(string.Join('\n', lines), "leg.cinematica.txt", 1).Joints[^1].PivotMm / 1000f;
        lines.Add($"pezzo\t0\tleg_j{joints.Length - 1}");
        var sheet = KinematicSheet.Parse(string.Join('\n', lines), "leg.cinematica.txt", 1);
        var piece = BoxPiece(0, "corazza", "leg/foot", new Vector3(foot.X - 0.05f, foot.Y - 0.05f, 0f), new Vector3(foot.X + 0.05f, foot.Y + 0.05f, foot.Z));
        var glb = new GlbModel { File = "leg.glb", Root = CadFrame.ExpectedRoot, Pieces = [piece] };
        var manifest = CadManifest.Default(name, glb, sheet, out _);
        manifest.FallbackShape = "tank";
        manifest.Locomotion = new CadLocomotionManifest { Legs = [Enumerable.Range(0, joints.Length).Select(i => $"leg_j{i}").ToArray()], Spine = [] };
        return Assemble(name, glb, sheet, manifest);
    }

    internal static CadAsset Assemble(string name, GlbModel glb, KinematicSheet sheet, CadManifest manifest)
    {
        manifest.Check(glb, sheet);
        var a = new CadAsset { Name = name, Folder = "", Glb = glb, Sheet = sheet, Manifest = manifest };
        // Build pose tree directly (same logic as CadAsset.Load without reading disk).
        var nodes = new List<CadNode> { new() { Name = "", Parent = -1, Pivot = new CadPoint(CadPointKind.Literal, default, 0, 0, "") } };
        foreach (var j in sheet.Joints)
            nodes.Add(new CadNode
            {
                Name = j.Name, Parent = j.ParentIndex < 0 ? 0 : j.ParentIndex + 1, Kind = j.Kind,
                Pivot = new CadPoint(CadPointKind.Literal, j.PivotMm, 0, 0, ""), PivotMm = j.PivotMm,
                Axis = j.Axis, Rest = j.Rest, Min = j.Min, Max = j.Max,
            });
        a.Nodes = nodes.ToArray();
        a.NodeOfPiece = new int[glb.Pieces.Length];
        for (int i = 0; i < glb.Pieces.Length; i++)
            a.NodeOfPiece[i] = sheet.PieceJoint.TryGetValue(i, out var jn) ? a.NodeIndex(jn) : 0;
        for (int n = 0; n < a.Nodes.Length; n++)
        {
            var list = new List<int>();
            for (int i = 0; i < a.NodeOfPiece.Length; i++) if (a.NodeOfPiece[i] == n) list.Add(i);
            a.Nodes[n].Pieces = list.ToArray();
        }
        a.TeamPiece = new bool[glb.Pieces.Length];
        return a;
    }

    internal static GlbPiece BoxPiece(int index, string mat, string path, Vector3 min, Vector3 max)
    {
        var pos = new[]
        {
            new Vector3(min.X, min.Y, min.Z),
            new Vector3(max.X, min.Y, min.Z),
            new Vector3(max.X, max.Y, min.Z),
            new Vector3(min.X, max.Y, min.Z),
            new Vector3(min.X, min.Y, max.Z),
            new Vector3(max.X, min.Y, max.Z),
            new Vector3(max.X, max.Y, max.Z),
            new Vector3(min.X, max.Y, max.Z),
        };
        var nrm = new Vector3[8];
        Array.Fill(nrm, Vector3.UnitZ);
        var idx = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 };
        return new GlbPiece { Index = index, Material = mat, Path = path, Local = Matrix4x4.Identity, Positions = pos, Normals = nrm, Indices = idx };
    }
}
