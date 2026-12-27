using System.Globalization;
using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Track C, G2) Tests for <see cref="CadRecognize"/>: verifies the hover tank against its hand-written answer key
/// (<c>data/models/cad/carro_hover/model.json</c>) and tests generality across synthetic assemblies (gimbal, turret
/// with sheet recoil, spinning barrels, curved leg chain, wheels/steering/suspension, torso/head/arms, static model,
/// decimal-comma culture, determinism, CLI errors).
/// </summary>
public class CadRecognizeTests
{
    private readonly ITestOutputHelper _out;
    public CadRecognizeTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void HoverTankMatchesItsHandWrittenAnswerKey()
    {
        var a = CadTestAsset.Asset;
        var res = CadRecognize.Analyze("carro_hover", a.Glb, a.Sheet, fallbackShape: "nitrous");
        var cmp = CadRecognize.Compare(a.Manifest, res);

        _out.WriteLine(res.FormatReport());
        _out.WriteLine($"drivers={cmp.MatchedDriversExact}/{cmp.ExpectedDrivers} exact, {cmp.MatchedDriverKinds}/{cmp.ExpectedDrivers} role+weapon; virtual={cmp.MatchedVirtual}/{cmp.ExpectedVirtual}; markers={cmp.MatchedMarkerWeapons}/{cmp.ExpectedMarkerWeapons}; effects={cmp.MatchedEffects}/{cmp.ExpectedEffects}; team={cmp.MatchedTeam}/{cmp.ExpectedTeam}");
        foreach (var d in cmp.Differences) _out.WriteLine("DIFF: " + d);

        Assert.Equal(cmp.ExpectedDrivers, cmp.MatchedDriverKinds);
        Assert.Equal(cmp.ExpectedDrivers, cmp.MatchedDriversExact);
        Assert.Equal(cmp.ExpectedVirtual, cmp.MatchedVirtual);
        Assert.Equal(cmp.ExpectedMarkerWeapons, cmp.MatchedMarkerWeapons);
        Assert.Equal(cmp.ExpectedEffects, cmp.MatchedEffects);
        Assert.Equal(cmp.ExpectedTeam, cmp.MatchedTeam);
        Assert.Empty(cmp.Differences);
    }

    [Fact]
    public void RecognitionIsDeterministicAndCultureInvariant()
    {
        var a = CadTestAsset.Asset;
        var first = CadRecognize.Analyze("carro_hover", a.Glb, a.Sheet, "nitrous");
        var saved = CultureInfo.CurrentCulture;
        try
        {
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = comma;
            var second = CadRecognize.Analyze("carro_hover", a.Glb, a.Sheet, "nitrous");
            Assert.Equal(first.DraftJson, second.DraftJson);
            Assert.Equal(first.FormatReport(), second.FormatReport());
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    [Fact]
    public void SyntheticStaticModelProducesValidEmptyManifest()
    {
        var glb = Model(Piece(0, "corazza", "body/main", new Vector3(-1, -1, 0), new Vector3(1, 1, 1)));
        var sheet = KinematicSheet.Parse("# static\n", "static.cinematica.txt", 1);
        var res = CadRecognize.Analyze("box", glb, sheet);
        Assert.Empty(res.Joints);
        Assert.Empty(res.Manifest.Drivers);
        Assert.Equal("static", res.Manifest.FitBox);
    }

    [Fact]
    public void SyntheticTurretWithSheetRecoilAndSensorIsRecognizedWithoutItalianNames()
    {
        var glb = Model(
            Piece(0, "corazza", "hull/chassis", new Vector3(-2, -1, 0), new Vector3(2, 1, 1)),
            Piece(1, "corazza", "main_turret/body", new Vector3(-1, -1, 1), new Vector3(1, 1, 2)),
            Piece(2, "metallo_scuro", "main_turret/cradle", new Vector3(0, -0.5f, 1.2f), new Vector3(1, 0.5f, 1.8f)),
            Piece(3, "canna", "main_turret/left_gun", new Vector3(0.5f, 0.2f, 1.4f), new Vector3(4.5f, 0.4f, 1.6f)),
            Piece(4, "canna", "main_turret/right_gun", new Vector3(0.5f, -0.4f, 1.4f), new Vector3(4.5f, -0.2f, 1.6f)),
            Piece(5, "sensore", "optics/head", new Vector3(-0.5f, -0.5f, 2), new Vector3(0.2f, 0.2f, 2.5f)),
            Piece(6, "corazza", "top/door", new Vector3(-0.8f, 0.2f, 2), new Vector3(-0.2f, 0.8f, 2.1f)));
        var sheet = KinematicSheet.Parse("""
            # synthetic
            giunto	j_yaw	-	rotazione	0 0 1000	0 0 1	0	-180	180
            giunto	j_pitch	j_yaw	rotazione	500 0 1500	0 -1 0	0	-10	30
            giunto	j_rec_l	j_pitch	traslazione	500 300 1500	-1 0 0	0	0	300
            giunto	j_rec_r	j_pitch	traslazione	500 -300 1500	-1 0 0	0	0	300
            giunto	j_opt	j_yaw	rotazione	-200 -200 2000	0 0 1	0	-180	180
            giunto	j_lid	j_yaw	rotazione	-800 500 2000	0 -1 0	0	0	100
            pezzo	1	j_yaw
            pezzo	2	j_pitch
            pezzo	3	j_rec_l
            pezzo	4	j_rec_r
            pezzo	5	j_opt
            pezzo	6	j_lid
            """, "syn.cinematica.txt", 7);

        var res = CadRecognize.Analyze("syn_turret", glb, sheet);
        Assert.Equal(CadJointRole.TurretYaw, res.Joint("j_yaw")!.Role);
        Assert.Equal(CadJointRole.GunPitch, res.Joint("j_pitch")!.Role);
        Assert.Equal(CadJointRole.Recoil, res.Joint("j_rec_l")!.Role);
        Assert.Equal(CadJointRole.Recoil, res.Joint("j_rec_r")!.Role);
        Assert.Equal(CadJointRole.SensorYaw, res.Joint("j_opt")!.Role);
        Assert.Equal(CadJointRole.Hatch, res.Joint("j_lid")!.Role);
        Assert.Equal("weapon:0:yaw", res.Joint("j_yaw")!.Driver);
        Assert.Equal("weapon:0:pitch", res.Joint("j_pitch")!.Driver);
        Assert.Equal("weapon:0:recoil:0", res.Joint("j_rec_l")!.Driver);
        Assert.Equal("weapon:0:recoil:1", res.Joint("j_rec_r")!.Driver);
        Assert.Equal("weapon:1:yaw | scan:7:60", res.Joint("j_opt")!.Driver);
        Assert.Equal("state:hatch:80", res.Joint("j_lid")!.Driver);
        Assert.Empty(res.Manifest.VirtualJoints);
    }

    [Fact]
    public void SyntheticSpinningBarrelAndGimbalAndCurvedLegAndWheelsAreRecognized()
    {
        // Spinning barrel
        var mg = Model(
            Piece(0, "metallo_scuro", "housing", new Vector3(-0.3f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)),
            Piece(1, "canna", "barrels", new Vector3(0.1f, -0.05f, -0.05f), new Vector3(1.1f, 0.05f, 0.05f)));
        var mgSheet = KinematicSheet.Parse("giunto\trot\t-\trotazione\t0.1 0 0\t1 0 0\t0\t-360\t360\npezzo\t1\trot\n", "mg.txt", 2);
        var mgRes = CadRecognize.Analyze("mg", mg, mgSheet);
        Assert.Equal(CadJointRole.BarrelSpin, mgRes.Joint("rot")!.Role);
        Assert.Equal("spin:720", mgRes.Joint("rot")!.Driver);

        // 2-axis gimbal
        var gm = Model(
            Piece(0, "metallo_scuro", "base", new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)),
            Piece(1, "metallo_lucido", "ring", new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)),
            Piece(2, "corazza_secondaria", "yoke", new Vector3(-0.1f, -0.1f, -0.1f), new Vector3(0.1f, 0.1f, 0.1f)));
        var gmSheet = KinematicSheet.Parse("""
            giunto	a	-	rotazione	0 0 0	0 -1 0	6	-10	10
            giunto	b	a	rotazione	0 0 0	-0.1045 0 0.9945	18	-25	25
            pezzo	1	a
            pezzo	2	b
            """, "gm.txt", 3);
        var gmRes = CadRecognize.Analyze("gm", gm, gmSheet);
        Assert.Equal(CadJointRole.GimbalPitch, gmRes.Joint("a")!.Role);
        Assert.Equal(CadJointRole.GimbalYaw, gmRes.Joint("b")!.Role);

        // Curved 4-link leg (neutral names, rotated horizontal axis!)
        var ax = Vector3.Normalize(new Vector3(0.6f, 0.8f, 0f));
        var leg = Model(
            Piece(0, "corazza", "p0", new Vector3(0, 0, 0), new Vector3(0.2f, 0.2f, 0.2f)),
            Piece(1, "corazza", "p1", new Vector3(0, 0, -0.5f), new Vector3(0.2f, 0.5f, 0)),
            Piece(2, "corazza", "p2", new Vector3(0, 0, -1.5f), new Vector3(0.2f, 0.8f, -0.5f)),
            Piece(3, "corazza", "p3", new Vector3(0, 0, -2.2f), new Vector3(0.2f, 0.8f, -1.5f)));
        var legSheet = KinematicSheet.Parse(FormattableString.Invariant($"""
            giunto	l0	-	rotazione	0 0 0	0 0.707 0.707	0	-40	40
            giunto	l1	l0	rotazione	0 300 -300	{ax.X:0.####} {ax.Y:0.####} 0	0	-60	60
            giunto	l2	l1	rotazione	0 1000 -500	{ax.X:0.####} {ax.Y:0.####} 0	-90	-140	0
            giunto	l3	l2	rotazione	0 800 -1800	{ax.X:0.####} {ax.Y:0.####} 0	0	-90	90
            pezzo	0	l0
            pezzo	1	l1
            pezzo	2	l2
            pezzo	3	l3
            """), "leg.txt", 4);
        var legRes = CadRecognize.Analyze("leg", leg, legSheet);
        Assert.Equal(CadJointRole.LegCoxa, legRes.Joint("l0")!.Role);
        Assert.Equal(CadJointRole.LegFemur, legRes.Joint("l1")!.Role);
        Assert.Equal(CadJointRole.LegKnee, legRes.Joint("l2")!.Role);
        Assert.Equal(CadJointRole.LegAnkle, legRes.Joint("l3")!.Role);
        Assert.Empty(legRes.Manifest.Drivers); // G3 drives legs

        // Wheels + steering + suspension
        var wh = Model(
            Piece(0, "corazza", "frame", new Vector3(-2, -1, 1), new Vector3(2, 1, 2)),
            Piece(1, "metallo_scuro", "bogie_a", new Vector3(-1, -1, 0.5f), new Vector3(1, 1, 1)),
            Piece(2, "metallo_scuro", "bogie_b", new Vector3(-1, -1, 0.2f), new Vector3(1, 1, 0.6f)),
            Piece(3, "gomma", "wheel_0", new Vector3(-0.3f, -1, 0), new Vector3(0.3f, -0.7f, 0.6f)));
        var whSheet = KinematicSheet.Parse("""
            giunto	s0	-	rotazione	0 0 1000	0 0 1	0	-35	35
            giunto	p0	s0	rotazione	0 0 500	0 1 0	0	-10	10
            giunto	w0	p0	rotazione	0 -800 300	0 1 0	0	-10800	10800
            pezzo	1	s0
            pezzo	2	p0
            pezzo	3	w0
            """, "wh.txt", 4);
        var whRes = CadRecognize.Analyze("wh", wh, whSheet);
        Assert.Equal(CadJointRole.Steering, whRes.Joint("s0")!.Role);
        Assert.Equal(CadJointRole.Suspension, whRes.Joint("p0")!.Role);
        Assert.Equal(CadJointRole.Wheel, whRes.Joint("w0")!.Role);
    }

    [Fact]
    public void SyntheticTorsoHeadAndArmsAreRecognized()
    {
        var glb = Model(
            Piece(0, "corazza", "torso/chest", new Vector3(-0.2f, -0.2f, 0.2f), new Vector3(0.2f, 0.2f, 0.5f)),
            Piece(1, "sensore", "head/visor", new Vector3(-0.1f, -0.1f, 0.55f), new Vector3(0.1f, 0.1f, 0.7f)),
            Piece(2, "corazza", "arm_l/upper", new Vector3(-0.1f, 0.3f, 0.25f), new Vector3(0.1f, 0.45f, 0.45f)),
            Piece(3, "corazza", "arm_r/upper", new Vector3(-0.1f, -0.45f, 0.25f), new Vector3(0.1f, -0.3f, 0.45f)),
            Piece(4, "corazza", "arm_l/forearm", new Vector3(0, 0.3f, 0.15f), new Vector3(0.3f, 0.45f, 0.25f)),
            Piece(5, "corazza", "arm_r/forearm", new Vector3(0, -0.45f, 0.15f), new Vector3(0.3f, -0.3f, 0.25f)));
        var sheet = KinematicSheet.Parse("""
            giunto	waist	-	rotazione	0 0 175	0 0 1	0	-45	45
            giunto	neck	waist	rotazione	10 0 550	0 0 1	0	-45	45
            giunto	sh_l	waist	rotazione	10 340 440	0 -1 0	0	-20	35
            giunto	sh_r	waist	rotazione	10 -340 440	0 -1 0	0	-20	35
            giunto	el_l	sh_l	rotazione	-10 380 270	0 -1 0	-4	-25	25
            giunto	el_r	sh_r	rotazione	-10 -380 270	0 -1 0	-4	-25	25
            pezzo	0	waist
            pezzo	1	neck
            pezzo	2	sh_l
            pezzo	3	sh_r
            pezzo	4	el_l
            pezzo	5	el_r
            """, "body.txt", 6);
        var res = CadRecognize.Analyze("body", glb, sheet);
        Assert.Equal(CadJointRole.TorsoYaw, res.Joint("waist")!.Role);
        Assert.Equal(CadJointRole.HeadYaw, res.Joint("neck")!.Role);
        Assert.Equal(CadJointRole.ArmPitch, res.Joint("sh_l")!.Role);
        Assert.Equal(CadJointRole.ArmPitch, res.Joint("sh_r")!.Role);
        Assert.Equal(CadJointRole.ArmElbow, res.Joint("el_l")!.Role);
        Assert.Equal(CadJointRole.ArmElbow, res.Joint("el_r")!.Role);
    }

    [Fact]
    public void SpineHeadJointWithFixedCannonsStaysSpineYawWithNote()
    {
        var glb = Model(
            Piece(0, "corazza", "seg/body", new Vector3(-1, -1, 0), new Vector3(1, 1, 1)),
            Piece(1, "canna", "head/gun", new Vector3(0.5f, -0.1f, 0.2f), new Vector3(2.0f, 0.1f, 0.4f)));
        var sheet = KinematicSheet.Parse("""
            giunto	spina/0/beccheggio	-	rotazione	0 0 500	0 -1 0	0	-8	8
            giunto	spina/0/imbardata	spina/0/beccheggio	rotazione	0 0 500	0 0 1	0	-20	20
            pezzo	0	spina/0/beccheggio
            pezzo	1	spina/0/imbardata
            """, "spine.txt", 2);
        var res = CadRecognize.Analyze("spine_head", glb, sheet);
        Assert.Equal(CadJointRole.SpinePitch, res.Joint("spina/0/beccheggio")!.Role);
        Assert.Equal(CadJointRole.SpineYaw, res.Joint("spina/0/imbardata")!.Role);
        Assert.Contains("fixed cannon", res.Joint("spina/0/imbardata")!.Note!);
        Assert.Empty(res.Manifest.Drivers);
    }

    [Fact]
    public void TeamAndThrusterGlobsAvoidUnrelatedPieces()
    {
        var glb = Model(
            Piece(0, "corazza", "left/sponson", new Vector3(-1, 1, 0), new Vector3(1, 2, 1)),
            Piece(1, "corazza", "right/sponson", new Vector3(-1, -2, 0), new Vector3(1, -1, 1)),
            Piece(2, "metallo_scuro", "front/sponson", new Vector3(1, -0.5f, 0), new Vector3(1.5f, 0.5f, 0.5f)),
            Piece(3, "energia", "hull/emitter_a/nozzle", new Vector3(-2, 0.5f, 0), new Vector3(-1.8f, 0.7f, 0.2f)),
            Piece(4, "energia", "sub/pod/emitter_b/nozzle", new Vector3(-2, -0.7f, 0), new Vector3(-1.8f, -0.5f, 0.2f)),
            Piece(5, "metallo_scuro", "deco/nozzle", new Vector3(0, 0, 1), new Vector3(0.1f, 0.1f, 1.1f)));
        var sheet = KinematicSheet.Parse("# globs\n", "globs.cinematica.txt", 6);
        var res = CadRecognize.Analyze("globs", glb, sheet);
        // Must not use wildcard */sponson (would catch piece 2) or **/nozzle (would catch piece 5).
        Assert.DoesNotContain("*/sponson", res.Manifest.Team);
        Assert.Equal(["left/sponson", "right/sponson"], res.Manifest.Team);
        var thruster = res.Manifest.Effects.Single(e => e.Effect == "thrusters").Glob;
        Assert.NotEqual("**/nozzle", thruster);
        Assert.False(CadManifest.GlobMatch(thruster, "deco/nozzle"));
    }

    [Fact]
    public void CliReportsMissingArgumentCleanly()
    {
        Assert.True(CadRecognize.TryRun(["--cad-recognize"], out int code));
        Assert.Equal(1, code);
        Assert.False(CadRecognize.TryRun(["--demo"], out _));
    }

    private static GlbModel Model(params GlbPiece[] pieces) => new() { File = "syn.glb", Pieces = pieces };

    private static GlbPiece Piece(int index, string mat, string path, Vector3 min, Vector3 max) => new()
    {
        Index = index,
        Material = mat,
        Path = path,
        Local = Matrix4x4.Identity,
        Positions = [min, max, new Vector3(min.X, max.Y, min.Z)],
        Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
        Indices = [0, 1, 2],
    };
}
