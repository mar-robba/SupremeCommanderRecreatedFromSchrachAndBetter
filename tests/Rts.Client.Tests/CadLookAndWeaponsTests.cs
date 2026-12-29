using System.Numerics;
using Rts.Client.Rendering.Cad;

namespace Rts.Client.Tests;

/// <summary>(Track C, exit test round 1) Team colour, material families and weapons on models the first rules missed.</summary>
public class CadLookAndWeaponsTests
{
    private static GlbPiece Box(int index, string mat, string path, Vector3 min, Vector3 max) => new()
    {
        Index = index, Material = mat, Path = path, Local = Matrix4x4.Identity,
        // the top face, so the piece covers pixels seen from above
        Positions = [new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z), min],
        Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
        Indices = [0, 1, 2, 0, 2, 3],
    };

    private static CadRecognitionResult Analyze(string sheet, params GlbPiece[] pieces) =>
        CadRecognize.Analyze("m", new GlbModel { File = "m.glb", Pieces = pieces }, KinematicSheet.Parse(sheet, "m.txt", pieces.Length));

    [Fact]
    public void AModelWithoutSidePanelsStillGetsTeamColourOnArmour()
    {
        var res = Analyze("# none\n",
            Box(0, "corazza", "hull/shell", new(-5, -5, 0), new(5, 5, 1)),
            Box(1, "corazza_secondaria", "deck/plate_sx", new(-2, 0, 1), new(2, 2, 2)),
            Box(2, "corazza_secondaria", "deck/plate_dx", new(-2, -2, 1), new(2, 0, 2)),
            Box(3, "metallo_scuro", "deck/pipe", new(3, 3, 1), new(4, 4, 2)));
        Assert.Equal(["deck/plate_dx", "deck/plate_sx"], res.Manifest.Team);
    }

    [Fact]
    public void MaterialNameFamiliesGetTheirShadeAndUnknownNamesTheHull()
    {
        var res = Analyze("# none\n",
            Box(0, "corazza_uef_secondaria", "a", new(0, 0, 0), new(1, 1, 1)),
            Box(1, "corazza_nera", "b", new(1, 0, 0), new(2, 1, 1)),
            Box(2, "carica_emp", "c", new(2, 0, 0), new(3, 1, 1)),
            Box(3, "insegna", "d", new(3, 0, 0), new(4, 1, 1)),
            Box(4, "legno", "e", new(4, 0, 0), new(5, 1, 1)));
        Assert.Equal(["hull_dark", "dark", "glow_energy", "metal_light", "hull"],
            new[] { "corazza_uef_secondaria", "corazza_nera", "carica_emp", "insegna", "legno" }.Select(res.Manifest.PaletteOf));
        Assert.Contains("d", res.Manifest.Team);
    }

    [Fact]
    public void AnUnpaintedBarrelNamedAsSuchIsAGun()
    {
        var res = Analyze("giunto\tyaw\t-\trotazione\t0 0 0\t0 0 1\t0\t-150\t150\ngiunto\tpitch\tyaw\trotazione\t0 0 0\t0 1 0\t0\t-60\t10\npezzo\t0\tyaw\npezzo\t1\tpitch\n",
            Box(0, "corazza", "cap", new(-0.3f, -0.3f, -0.3f), new(0.3f, 0.3f, 0)),
            Box(1, "metallo_scuro", "turret_canne", new(0, -0.15f, -0.15f), new(1, 0.15f, 0.15f)));
        Assert.Equal("weapon:0:yaw", res.Joint("yaw")!.Driver);
        Assert.Equal("weapon:0:pitch", res.Joint("pitch")!.Driver);
        Assert.Single(res.Manifest.Markers[0]);
    }

    [Fact]
    public void ATelescopicRodPaintedAsBarrelIsNoGun()
    {
        var res = Analyze("giunto\tyaw\t-\trotazione\t0 0 0\t0 0 1\t0\t-180\t180\ngiunto\tboom\tyaw\trotazione\t0 0 0\t0 1 0\t0\t-20\t40\n"
            + "giunto\textend\tboom\ttraslazione\t0 0 0\t1 0 0\t0\t0\t800\npezzo\t0\tboom\npezzo\t1\textend\n",
            Box(0, "corazza", "crane/arm", new(0, -0.1f, 0), new(1, 0.1f, 0.2f)),
            Box(1, "canna", "crane/rod", new(1, -0.05f, 0), new(2, 0.05f, 0.1f)));
        Assert.Empty(res.Manifest.Drivers);
        Assert.Empty(res.Manifest.Markers);
    }

    [Fact]
    public void ALaunchRampWithSlidingMissilesIsAWeapon()
    {
        var res = Analyze("giunto\tramp\t-\trotazione\t0 0 0\t0 -1 0\t0\t0\t60\ngiunto\tmissile_sx\tramp\ttraslazione\t0 0 0\t1 0 0\t0\t0\t5000\n"
            + "pezzo\t0\tramp\npezzo\t1\tmissile_sx\n",
            Box(0, "corazza", "ramp/box", new(0, -1, 0), new(3, 1, 1)),
            Box(1, "insegna", "ramp/missile_sx/body", new(0, 0.2f, 0), new(3, 0.6f, 0.4f)));
        Assert.Equal(CadJointRole.MissilePitch, res.Joint("ramp")!.Role);
        Assert.StartsWith("weapon:0:raise:", res.Joint("ramp")!.Driver);
        Assert.Equal(CadJointRole.Unknown, res.Joint("missile_sx")!.Role);
        Assert.Single(res.Manifest.Markers[0]);
    }

    [Fact]
    public void BarrelsThatSpinBelowTheRecoilSlideGiveTheirWeaponItsMuzzle()
    {
        var res = Analyze("giunto\tyaw\t-\trotazione\t0 0 0\t0 0 1\t0\t-150\t150\ngiunto\tpitch\tyaw\trotazione\t0 0 0\t0 -1 0\t0\t-10\t30\n"
            + "giunto\trinculo\tpitch\ttraslazione\t0 0 0\t1 0 0\t0\t-70\t0\ngiunto\trotazione_canne\trinculo\trotazione\t0 0 0\t1 0 0\t0\t-1440\t1440\n"
            + "pezzo\t0\tyaw\npezzo\t1\tpitch\npezzo\t2\trinculo\npezzo\t3\trotazione_canne\n",
            Box(0, "corazza", "cap", new(-0.3f, -0.3f, -0.3f), new(0.3f, 0.3f, 0)),
            Box(1, "corazza", "arm/shell", new(0, -0.2f, -0.2f), new(0.5f, 0.2f, 0.2f)),
            Box(2, "metallo_scuro", "arm/slide", new(0.4f, -0.15f, -0.15f), new(0.7f, 0.15f, 0.15f)),
            Box(3, "canna", "arm/canne", new(0.7f, -0.1f, -0.1f), new(2, 0.1f, 0.1f)));
        Assert.Equal("weapon:0:recoil:0", res.Joint("rinculo")!.Driver);
        Assert.Equal(["tip:+x:arm/canne"], res.Manifest.Markers[0].Select(p => p.ToString()));
    }

    [Fact]
    public void AWheelHubPaintedAsBarrelIsNoGun()
    {
        var res = Analyze("giunto\tsteer\t-\trotazione\t0 0 0\t0 0 1\t0\t-30\t30\ngiunto\troll\tsteer\trotazione\t0 0 0\t0 1 0\t0\t-10800\t10800\n"
            + "pezzo\t0\tsteer\npezzo\t1\troll\n",
            Box(0, "corazza", "fork", new(-0.2f, -0.2f, 0), new(0.2f, 0.2f, 0.5f)),
            Box(1, "canna", "wheel/hub", new(-0.3f, -0.1f, -0.3f), new(0.3f, 0.1f, 0.3f)));
        Assert.Equal(CadJointRole.Wheel, res.Joint("roll")!.Role);
        Assert.Empty(res.Manifest.Markers);
    }
}
