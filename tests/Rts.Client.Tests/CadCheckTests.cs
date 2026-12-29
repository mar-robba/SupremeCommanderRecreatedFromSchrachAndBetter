using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(Track C, G5) The motion checks: a sound model passes each, a model broken in one way is caught by the one that looks for it.</summary>
public class CadCheckTests
{
    private const string Turret = "giunto\tturret\t-\trotazione\t0 0 1000\t0 0 1\t0\t-90\t90";

    /// <summary>A hull box and a box standing on it, moved by the sheet's first joint (boxes in CAD metres, z up).</summary>
    private static CadAsset Model(params string[] sheetLines) => ModelOnHull(1, sheetLines);

    private static CadAsset ModelOnHull(float halfLength, params string[] sheetLines)
    {
        var sheet = KinematicSheet.Parse(string.Join('\n', ["# test", .. sheetLines, "pezzo\t1\tturret"]), "m.cinematica.txt", 2);
        var glb = new GlbModel
        {
            File = "m.glb", Root = CadFrame.ExpectedRoot,
            Pieces =
            [
                LegTestModels.BoxPiece(0, "corazza", "hull", new Vector3(-halfLength, -1, 0), new Vector3(halfLength, 1, 1)),
                LegTestModels.BoxPiece(1, "corazza", "turret", new Vector3(-0.4f, -0.4f, 1), new Vector3(0.4f, 0.4f, 1.5f)),
            ],
        };
        var manifest = CadManifest.Default("m", glb, sheet, out _);
        manifest.FallbackShape = "tank";
        return LegTestModels.Assemble("m", glb, sheet, manifest);
    }

    private static CadCheckResult Of(CadAsset a, string check) => CadCheck.Run(a).Single(r => r.Check == check);

    private static string[] Clip(int cyclic, params (float T, float V)[] keys) =>
        [FormattableString.Invariant($"clip\tc\t2\t{cyclic}"), .. keys.Select(k => FormattableString.Invariant($"chiave\tc\tturret\t{k.T}\t{k.V}\tmorbida"))];

    [Fact]
    public void ASoundModelPasses()
    {
        var a = Model([Turret, .. Clip(1, (0, 0), (1, 45), (2, 0))]);
        var all = CadCheck.Run(a);
        Assert.DoesNotContain(all, r => r.Verdict == CadVerdict.Fail);
        Assert.Equal(CadVerdict.Pass, Of(a, "limits").Verdict);
        Assert.Equal(CadVerdict.Pass, Of(a, "jumps").Verdict);
        Assert.Equal(CadVerdict.Pass, Of(a, "pivots").Verdict);
        Assert.Equal(CadVerdict.NotApplicable, Of(a, "feet").Verdict);
    }

    [Fact]
    public void AClipKeyOutsideTheLimitsIsCaught()
    {
        var r = Of(Model([Turret, .. Clip(0, (0, 0), (1, 120), (2, 0))]), "limits");
        Assert.Equal(CadVerdict.Fail, r.Verdict);
        Assert.Contains("turret", Assert.Single(r.Faults));
        Assert.Contains("120", r.Faults[0]);
    }

    [Fact]
    public void ADriverThatAsksTooMuchIsCaught()
    {
        var a = Model(Turret);
        a.Manifest.Drivers.Add(("turret", new CadDriverRule(new CadDriver(CadDriverKind.Scan, A: 4, B: 100), null)));
        Assert.Equal(CadVerdict.Fail, Of(a, "limits").Verdict);
    }

    [Theory]
    [InlineData(1, 0f, 80f, "seam")]   // a loop that does not come back
    [InlineData(0, 0.01f, 80f, "clip c")] // eighty degrees in a hundredth of a second
    public void AJumpInAClipIsCaught(int cyclic, float time, float value, string where)
    {
        var keys = time == 0f ? Clip(cyclic, (0, 0), (2, value)) : Clip(cyclic, (0, 0), (time, value), (2, value));
        var r = Of(Model([Turret, .. keys]), "jumps");
        Assert.Equal(CadVerdict.Fail, r.Verdict);
        Assert.Contains(where, Assert.Single(r.Faults));
    }

    /// <summary>Barrels that spin are a rotor: their clip may turn them faster than a mechanism swings, but their loop must still close.</summary>
    [Theory]
    [InlineData(true, 1440f, CadVerdict.Pass)]
    [InlineData(false, 1440f, CadVerdict.Fail)] // the same turn on a joint no spin driver owns
    [InlineData(true, 1400f, CadVerdict.Fail)]  // the seam: it ends 40 degrees short of its start
    [InlineData(true, 6000f, CadVerdict.Fail)]  // past a quarter turn a picture
    public void ARotorMayTurnFastInAClip(bool spins, float end, CadVerdict expected)
    {
        var a = Model("giunto\tturret\t-\trotazione\t0 0 1000\t0 0 1\t0\t-7200\t7200", "clip\tc\t1\t1",
            "chiave\tc\tturret\t0\t0\tlineare", FormattableString.Invariant($"chiave\tc\tturret\t1\t{end}\tlineare"));
        if (spins) a.Manifest.Drivers.Add(("turret", new CadDriverRule(new CadDriver(CadDriverKind.Spin, A: 720), null)));
        var r = Of(a, "jumps");
        Assert.True(r.Verdict == expected, string.Join("; ", r.Faults.Prepend(r.Detail)));
    }

    /// <summary>300 degrees a picture reads as -60: the driver's own rate is what is asked.</summary>
    [Theory]
    [InlineData(2700f, CadVerdict.Pass)]
    [InlineData(9000f, CadVerdict.Fail)]
    [InlineData(-9000f, CadVerdict.Fail)]
    public void ASpinDriverFasterThanARotorIsCaught(float rate, CadVerdict expected)
    {
        var a = Model("giunto\tturret\t-\trotazione\t0 0 1000\t0 0 1\t0\t-7200\t7200");
        a.Manifest.Drivers.Add(("turret", new CadDriverRule(new CadDriver(CadDriverKind.Spin, A: rate), null)));
        var r = Of(a, "jumps");
        Assert.True(r.Verdict == expected, string.Join("; ", r.Faults.Prepend(r.Detail)));
    }

    /// <summary>A slide drawn forwards has its travel below rest, one drawn backwards above it: both kick.</summary>
    [Theory]
    [InlineData(-300f, 0f, -300f)]
    [InlineData(0f, 300f, 300f)]
    [InlineData(0f, 0f, 0f)]
    public void ARecoilKicksTowardItsTravel(float min, float max, float travel)
    {
        var a = Model(FormattableString.Invariant($"giunto\tturret\t-\ttraslazione\t0 0 1000\t1 0 0\t0\t{min}\t{max}"));
        Assert.Equal(travel, CadDrivers.RecoilTravel(a.Nodes[1]));
        a.Manifest.Drivers.Add(("turret", new CadDriverRule(new CadDriver(CadDriverKind.WeaponRecoil, 0, 0), null)));
        Assert.Equal(travel == 0 ? CadVerdict.Fail : CadVerdict.Pass, Of(a, "limits").Verdict);
    }

    [Theory]
    [InlineData("3000 0 1000")] // beside the part
    [InlineData("0 0 4000")]    // above it, for a pitch
    public void APivotThatDoesNotHoldIsCaught(string pivot)
    {
        string axis = pivot.StartsWith('0') ? "0 1 0" : "0 0 1";
        var r = Of(Model($"giunto\tturret\t-\trotazione\t{pivot}\t{axis}\t0\t-90\t90"), "pivots");
        Assert.Equal(CadVerdict.Fail, r.Verdict);
        Assert.Contains("turret", Assert.Single(r.Faults));
    }

    /// <summary>The allowance follows the size of the part, not of the model: a small part on a 60 m hull that lifts 0.3 m off.</summary>
    [Fact]
    public void ASmallPartThatComesOffABigModelIsCaught()
    {
        Assert.Equal(CadVerdict.Pass, Of(ModelOnHull(30, "giunto\tturret\t-\trotazione\t0 0 1000\t0 1 0\t0\t-90\t90"), "pivots").Verdict);
        var r = Of(ModelOnHull(30, "giunto\tturret\t-\trotazione\t0 0 1700\t0 1 0\t0\t-90\t90"), "pivots");
        Assert.True(r.Verdict == CadVerdict.Fail, r.Detail);
    }

    [Fact]
    public void ASlideThatLeavesItsGuideIsCaught()
    {
        Assert.Equal(CadVerdict.Pass, Of(Model("giunto\tturret\t-\ttraslazione\t0 0 1000\t1 0 0\t0\t0\t500"), "pivots").Verdict);
        Assert.Equal(CadVerdict.Fail, Of(Model("giunto\tturret\t-\ttraslazione\t0 0 1000\t0 0 1\t0\t0\t800"), "pivots").Verdict);
    }

    [Fact]
    public void FeetHoldOnASoundWalker()
    {
        var r = Of(LegTestModels.CreateAsset("four", 4, 4, withSpine: false, explicitManifest: true), "feet");
        Assert.True(r.Verdict == CadVerdict.Pass, string.Join("; ", r.Faults.Prepend(r.Detail)));
    }

    [Fact]
    public void FeetThatSlideAreCaught()
    {
        var a = LegTestModels.CreateAsset("stiff", 4, 4, withSpine: false, explicitManifest: true);
        foreach (var n in a.Nodes.Skip(1)) (n.Min, n.Max) = (n.Rest - 0.2f, n.Rest + 0.2f); // joints that hardly turn
        var r = Of(a, "feet");
        Assert.True(r.Verdict == CadVerdict.Fail, r.Detail);
        Assert.Contains("slides", r.Faults[0]);
    }

    [Fact]
    public void TheCommandReportsOneLineACheckAndRefusesAModelItCannotLoad()
    {
        var a = Model(Turret);
        string report = CadCheck.Report("m", CadCheck.Run(a));
        Assert.Equal(4, report.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("m\tpivots\tPASS", report);
        Assert.False(CadCheck.TryRun(["--other"], out _));
        Assert.True(CadCheck.TryRun(["--cad-check", "no_such_model"], out int exit));
        Assert.Equal(1, exit);
    }
}
