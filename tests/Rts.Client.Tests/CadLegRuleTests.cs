using System.Globalization;
using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, G2/G5) Which chains the leg rule takes, and the check that fails a model whose legs it missed.</summary>
public class CadLegRuleTests
{
    /// <summary>Two legs, one each side, of three hinges with the pitch axis <paramref name="axis"/> (left side; CAD), with or
    /// without a piston (a rod that slides in a strut) hung beside the first link.</summary>
    private static (GlbModel Glb, KinematicSheet Sheet) Legs(Vector3 axis, bool piston)
    {
        var lines = new List<string> { "# legs" };
        var pieces = new List<GlbPiece>();
        void Joint(string name, string parent, float x, float y, float z, Vector3 ax, string kind = "rotazione") =>
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"giunto\t{name}\t{parent}\t{kind}\t{x * 1000} {y * 1000} {z * 1000}\t{ax.X} {ax.Y} {ax.Z}\t0\t-60\t60"));
        void Box(string joint, Vector3 a, Vector3 b)
        {
            lines.Add($"pezzo\t{pieces.Count}\t{joint}");
            pieces.Add(LegTestModels.BoxPiece(pieces.Count, "corazza", joint, Vector3.Min(a, b), Vector3.Max(a, b)));
        }
        pieces.Add(LegTestModels.BoxPiece(0, "corazza", "hull", new Vector3(-1, -0.4f, 1), new Vector3(1, 0.4f, 1.4f)));
        foreach (var (side, s) in new[] { ("l", 1f), ("r", -1f) })
        {
            var ax = Vector3.Normalize(new Vector3(axis.X * s, axis.Y, axis.Z * s));
            Joint($"{side}_a", "-", 0, 0.5f * s, 1.1f, ax);
            Box($"{side}_a", new Vector3(-0.05f, 0.5f * s, 0.8f), new Vector3(0.05f, 0.8f * s, 1.1f));
            Joint($"{side}_b", $"{side}_a", 0, 0.8f * s, 0.8f, ax);
            Box($"{side}_b", new Vector3(-0.05f, 0.8f * s, 0.3f), new Vector3(0.05f, 1.0f * s, 0.8f));
            Joint($"{side}_c", $"{side}_b", 0, 1.0f * s, 0.3f, ax);
            Box($"{side}_c", new Vector3(-0.1f, 0.95f * s, 0), new Vector3(0.1f, 1.1f * s, 0.3f));
            if (!piston) continue;
            Joint($"{side}_strut", $"{side}_a", 0.1f, 0.5f * s, 1.0f, ax);
            Box($"{side}_strut", new Vector3(0.08f, 0.5f * s, 0.85f), new Vector3(0.12f, 0.6f * s, 1.0f));
            Joint($"{side}_rod", $"{side}_strut", 0.1f, 0.6f * s, 0.85f, Vector3.UnitZ, "traslazione");
            Box($"{side}_rod", new Vector3(0.08f, 0.55f * s, 0.7f), new Vector3(0.12f, 0.65f * s, 0.85f));
        }
        var sheet = KinematicSheet.Parse(string.Join('\n', lines), "legs.cinematica.txt", pieces.Count);
        return (new GlbModel { File = "legs.glb", Root = CadFrame.ExpectedRoot, Pieces = pieces.ToArray() }, sheet);
    }

    private static int LegJoints(GlbModel glb, KinematicSheet sheet) => CadRecognize.ClassifyRoles(glb, sheet)
        .Count(r => r.Role is CadJointRole.LegCoxa or CadJointRole.LegFemur or CadJointRole.LegKnee or CadJointRole.LegAnkle);

    [Theory]
    [InlineData(1f, 0f, false)]     // the plain case
    [InlineData(0.86f, 0.51f, false)] // a sprawled leg set on the hull's diagonal: the axis is 31° off the ground plane
    [InlineData(1f, 0f, true)]      // a piston beside the shin is a fork, not the end of the leg
    public void TiltedAxesAndPistonsAreStillLegs(float x, float z, bool piston)
    {
        var (glb, sheet) = Legs(new Vector3(x, 0, z), piston);
        Assert.Equal(6, LegJoints(glb, sheet));
    }

    private static CadCheckResult Feet((GlbModel Glb, KinematicSheet Sheet) m)
    {
        var manifest = CadManifest.Default("legs", m.Glb, m.Sheet, out _);
        manifest.FallbackShape = "tank";
        var a = LegTestModels.Assemble("legs", m.Glb, m.Sheet, manifest);
        return CadCheck.Run(a).Single(r => r.Check == "feet");
    }

    [Fact]
    public void ALimbThatReachesTheGroundAndNoLegWalksFails()
    {
        // hinges nearer vertical than flat: no leg rule takes them, and the model would slide
        var r = Feet(Legs(new Vector3(0.45f, 0, 0.89f), piston: false));
        Assert.Equal(CadVerdict.Fail, r.Verdict);
        Assert.Contains("l_a", string.Join('\n', r.Faults));
        Assert.Contains("r_a", string.Join('\n', r.Faults));
    }

    [Fact]
    public void LegsThatReachSidewaysOnlyWalkNoFasterThanTheirForwardStride()
    {
        // every hinge lies along the way of travel: much reach sideways, none forward. The body walks forward, so the top speed
        // comes from the forward stride (here the gait's floor), or the planted feet are dragged along.
        var m = Legs(Vector3.UnitX, piston: false);
        var manifest = CadManifest.Default("legs", m.Glb, m.Sheet, out _);
        manifest.FallbackShape = "tank";
        var rig = new CadPose(LegTestModels.Assemble("legs", m.Glb, m.Sheet, manifest), 1).Locomotion!;
        float floor = CadGait.MinHalfStrideShare;
        Assert.All(rig.Legs, l => Assert.True(l.HalfStrideZ < floor * l.LinkLength && l.HalfStrideX > 1.2f * floor * l.LinkLength));
        float most = rig.MaxCycleRate * 2f * floor * rig.Legs.Min(l => l.LinkLength) / rig.Duty;
        Assert.InRange(rig.MaxWalkSpeed, 0.5f * most, 1.001f * most);
    }
}
