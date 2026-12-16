using System.Globalization;
using System.Numerics;
using Rts.Client.Rendering.Cad;
using Xunit.Abstractions;

namespace Rts.Client.Tests;

/// <summary>
/// (Track C, C1) <see cref="KinematicSheet"/>, the owner's <c>.cinematica.txt</c> (rendering.md "CAD models"): the hover
/// tank's 11 joints, 98 piece lines, 3 clips and 55 keys, parents before children, the same numbers under the Italian
/// number format (decimal comma), and every refusal with its line number.
/// </summary>
public class CadSheetTests
{
    private readonly ITestOutputHelper _out;
    public CadSheetTests(ITestOutputHelper output) => _out = output;

    private static string SheetPath => Path.Combine(CadTestAsset.Dir, CadTestAsset.Name + ".cinematica.txt");

    [Fact]
    public void TheHoverTankSheetReadsWithItsJointsPiecesAndClips()
    {
        var s = KinematicSheet.Load(SheetPath, 148);
        Assert.Equal(11, s.Joints.Length);
        Assert.Equal(98, s.PieceJoint.Count);
        Assert.Equal(3, s.Clips.Length);
        Assert.Equal(55, s.KeyCount);
        Assert.StartsWith("scheda cinematica di 'carro_hover'", s.Title);

        // parents before children; ParentIndex names the parent
        for (int i = 0; i < s.Joints.Length; i++)
        {
            var j = s.Joints[i];
            if (j.Parent == null) Assert.Equal(-1, j.ParentIndex);
            else
            {
                Assert.InRange(j.ParentIndex, 0, i - 1);
                Assert.Equal(j.Parent, s.Joints[j.ParentIndex].Name);
            }
        }
        var el = s.Joints[s.JointIndex("torretta/elevazione")];
        Assert.Equal("torretta/brandeggio", el.Parent);
        Assert.Equal(CadJointKind.Rotation, el.Kind);
        Assert.Equal(new Vector3(2300, 0, 3400), el.PivotMm);
        Assert.Equal(new Vector3(0, -1, 0), el.Axis);
        Assert.Equal((0f, -8f, 25f), (el.Rest, el.Min, el.Max));
        var hatch = s.Joints[s.JointIndex("torretta/botola/cerniera")];
        Assert.Equal((0f, 0f, 110f), (hatch.Rest, hatch.Min, hatch.Max));
        Assert.Equal(-1, s.JointIndex("scafo"));

        Assert.Equal("torretta/elevazione", s.PieceJoint[33]);
        Assert.Equal("remota_sinistra/elevazione", s.PieceJoint[113]);
        Assert.False(s.PieceJoint.ContainsKey(0)); // the hull's core is static

        var yaw = s.Clip("brandeggio")!;
        Assert.Equal((6f, true), (yaw.Duration, yaw.Cyclic));
        var (joint, keys) = Assert.Single(yaw.Tracks);
        Assert.Equal("torretta/brandeggio", joint);
        Assert.Equal(new[] { 0f, 1.5f, 4.5f, 6f }, keys.Select(k => k.Time).ToArray());
        Assert.Equal(new[] { 0f, 20f, -20f, 0f }, keys.Select(k => k.Value).ToArray());
        Assert.All(keys, k => Assert.Equal(CadInterp.Smooth, k.Interp));
        Assert.Equal(new[] { "brandeggio", "puntamento", "dimostrazione" }, s.Clips.Select(c => c.Name).ToArray());
        Assert.All(s.Clips, c => Assert.All(c.Tracks, t => Assert.True(s.JointIndex(t.Joint) >= 0)));
        _out.WriteLine(string.Join("\n", s.Clips.Select(c => $"clip {c.Name} {c.Duration} s: " +
            string.Join(", ", c.Tracks.Select(t => $"{t.Joint} ({t.Keys.Length} keys)")))));
    }

    [Fact]
    public void TheSheetReadsTheSameUnderTheItalianCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            // the solution runs with InvariantGlobalization (Directory.Build.props), where "it-IT" cannot be made:
            // the Italian number format is what matters, so a culture with its separators stands in for it
            var italian = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            italian.NumberFormat.NumberDecimalSeparator = ",";
            italian.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = italian;
            Assert.Equal(4.5, double.Parse("4,5")); // the stand-in really reads a comma as the decimal point
            Assert.Equal(",", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
            var s = KinematicSheet.Load(SheetPath, 148);
            var remote = s.Joints[s.JointIndex("torretta/remota/elevazione")];
            Assert.Equal(4473.4f, remote.PivotMm.Z);
            Assert.Equal(6f, remote.Rest);
            Assert.Equal(1.5f, s.Clip("puntamento")!.Tracks[0].Keys[1].Time);
            var m = CadManifest.Parse("""{"format": 1, "name": "x", "fallbackShape": "nitrous", "drivers": {"a": "scan:6.5:20"}}""", "m.json");
            Assert.Equal(6.5f, m.Drivers[0].Rule.Primary.A);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void ChildrenDeclaredBeforeTheirParentsAreOrderedParentsFirst()
    {
        var s = KinematicSheet.Parse(Sheet(
            "giunto\tb\ta\trotazione\t0 0 0\t0 0 1\t0\t-10\t10",
            "giunto\tc\tb\ttraslazione\t0 0 0\t1 0 0\t0\t0\t100",
            "giunto\ta\t-\trotazione\t0 0 0\t0 0 2\t0\t-10\t10"), "t.txt");
        Assert.Equal(new[] { "a", "b", "c" }, s.Joints.Select(j => j.Name).ToArray());
        Assert.Equal(new[] { -1, 0, 1 }, s.Joints.Select(j => j.ParentIndex).ToArray());
        Assert.Equal(Vector3.UnitZ, s.Joints[0].Axis); // normalised
        Assert.Equal(CadJointKind.Translation, s.Joints[2].Kind);
    }

    private const string J = "giunto\ta\t-\trotazione\t0 0 0\t0 0 1\t0\t-10\t10";
    private const string C = "clip\tk\t2.0\t1";

    public static TheoryData<string, string> Refusals => new()
    {
        { Sheet("articolo\tx"), "line 1: unknown record 'articolo'" },
        { Sheet("giunto\ta\t-\trotazione\t0 0 0\t0 0 1\t0\t-10"), "line 1: 8 tab-separated fields, 9 expected" },
        { Sheet("giunto\ta\t-\trotazione\t0 0 0\t0 0 1\t0,5\t-10\t10"), "rest '0,5' is not a number" },
        { Sheet("giunto\ta\t-\trotazione\t0 0\t0 0 1\t0\t-10\t10"), "pivot '0 0': three numbers" },
        { Sheet("giunto\ta\t-\tcerniera\t0 0 0\t0 0 1\t0\t-10\t10"), "rotazione or traslazione expected" },
        { Sheet("giunto\ta\t-\trotazione\t0 0 0\t0 0 0\t0\t-10\t10"), "zero axis" },
        { Sheet("giunto\ta\t-\trotazione\t0 0 0\t0 0 1\t0\t10\t-10"), "min 10 above max -10" },
        { Sheet("giunto\ta\t-\trotazione\t0 0 0\t0 0 1\t20\t-10\t10"), "rest 20 outside" },
        { Sheet("giunto\ta\t-\trotazione\t0 0 0\t0 0 1\tnan\t-10\t10"), "rest 'nan' is not a number" },
        { Sheet(J, J), "line 2: joint 'a' declared twice" },
        { Sheet("giunto\ta\tz\trotazione\t0 0 0\t0 0 1\t0\t-10\t10"), "line 1: joint 'a' has the unknown parent 'z'" },
        { Sheet("giunto\ta\tb\trotazione\t0 0 0\t0 0 1\t0\t-10\t10", "giunto\tb\ta\trotazione\t0 0 0\t0 0 1\t0\t-10\t10"), "in a cycle of parents" },
        { Sheet(J, "pezzo\t3\ta", "pezzo\t3\ta"), "line 3: piece 3 listed twice (first on line 2)" },
        { Sheet(J, "pezzo\t-1\ta"), "'-1' is not a piece index" },
        { Sheet(J, "pezzo\t148\ta"), "piece 148 is not in the glb (pieces 0..147)" },
        { Sheet(J, "pezzo\t5\tb", "pezzo\t2\tc"), "line 3: piece 2 names the unknown joint 'c'" },
        { Sheet(J, "clip\tk\t2.0\tsi"), "cyclic flag 'si'" },
        { Sheet(J, C, C), "line 3: clip 'k' declared twice" },
        { Sheet(J, "clip\tk\t-1\t1"), "negative duration" },
        { Sheet(J, C, "chiave\tq\ta\t0\t0\tlineare"), "line 3: a key of the unknown clip 'q'" },
        { Sheet(J, C, "chiave\tk\tb\t0\t0\tlineare"), "line 3: a key of the unknown joint 'b'" },
        { Sheet(J, C, "chiave\tk\ta\t2.5\t0\tlineare"), "line 3: key time 2.5 outside clip 'k'" },
        { Sheet(J, C, "chiave\tk\ta\t1\t0\tlineare", "chiave\tk\ta\t1\t5\tmorbida"), "line 4: clip 'k' joint 'a': two keys at 1 s" },
        { Sheet(J, C, "chiave\tk\ta\t1\t0\tveloce"), "interpolation 'veloce'" },
        { Sheet("giunto\t a\t-\trotazione\t0 0 0\t0 0 1\t0\t-10\t10"), "' a' is not a name" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void EveryBrokenLineIsRefusedWithItsNumber(string text, string message)
    {
        var e = Assert.Throws<CadFormatException>(() => KinematicSheet.Parse(text, "t.txt", 148));
        _out.WriteLine(e.Message);
        Assert.Contains(message, e.Message);
        Assert.StartsWith("t.txt: ", e.Message);
    }

    [Fact]
    public void CommentsBlankLinesAndWindowsLineEndsAreSkipped()
    {
        var s = KinematicSheet.Parse("# title\r\n\r\n# other\r\n" + J + "\r\n" + C + "\r\nchiave\tk\ta\t2\t5\tlineare\r\n", "t.txt");
        Assert.Equal("title", s.Title);
        Assert.Single(s.Joints);
        Assert.Equal(new CadKey(2f, 5f, CadInterp.Linear), s.Clips[0].Tracks[0].Keys[0]);
    }

    private static string Sheet(params string[] lines) => string.Join("\n", lines) + "\n";
}
