using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(R1) The picture comparison (<see cref="AbCompare"/>) finds the faults it is for, and the reference list
/// (<see cref="ShotList.ParseReference"/>) says what must be there.</summary>
public class AbCompareTests
{
    private static AbImage Picture(int w = 40, int h = 30)
    {
        var px = new byte[w * h * 4];
        for (int i = 0; i < px.Length; i++) px[i] = (byte)(i % 4 == 3 ? 255 : 40 + i * 7 % 150);
        return new AbImage(w, h, px);
    }

    private static AbImage With(AbImage a, int x, int y, int channel, int add)
    {
        var px = (byte[])a.Rgba.Clone();
        px[(y * a.Width + x) * 4 + channel] = (byte)(px[(y * a.Width + x) * 4 + channel] + add);
        return a with { Rgba = px };
    }

    [Fact]
    public void APictureEqualsItself()
    {
        var r = AbCompare.Compare(Picture(), Picture());
        Assert.False(r.Failed);
        Assert.Equal((0, 0), (r.Largest, r.Different));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)] // alpha counts too
    public void OnePixelOffByOneFails(int channel)
    {
        var a = Picture();
        var r = AbCompare.Compare(a, With(a, 17, 9, channel, channel == 3 ? -1 : 1));
        Assert.True(r.Failed);
        Assert.Equal((1, 1), (r.Largest, r.Different));
        Assert.Equal((17, 9, 17, 9), r.Box);
    }

    [Fact]
    public void ToleranceAndShareAllowWhatTheySayAndNoMore()
    {
        var a = Picture();
        var b = With(With(a, 3, 4, 0, 2), 30, 20, 1, 5);
        var r = AbCompare.Compare(a, b);
        Assert.Equal((5, 2), (r.Largest, r.Different));
        Assert.Equal((3, 4, 30, 20), r.Box);
        r = AbCompare.Compare(a, b, new AbTolerance(2));
        Assert.True(r.Failed); // one pixel is over 2
        Assert.Equal((5, 1), (r.Largest, r.Different));
        Assert.False(AbCompare.Compare(a, b, new AbTolerance(5)).Failed);
        Assert.False(AbCompare.Compare(a, b, new AbTolerance(0, 2.0 / 1200)).Failed);
        Assert.True(AbCompare.Compare(a, b, new AbTolerance(0, 1.0 / 1200)).Failed);
    }

    [Fact]
    public void AMissingOrDifferentlySizedPictureFailsWhateverTheTolerance()
    {
        var all = new AbTolerance(255, 1);
        Assert.Equal(AbVerdict.MissingA, AbCompare.Compare(null, Picture(), all).Verdict);
        Assert.Equal(AbVerdict.MissingB, AbCompare.Compare(Picture(), null, all).Verdict);
        Assert.Equal(AbVerdict.MissingA, AbCompare.Compare(null, null, all).Verdict);
        Assert.Equal(AbVerdict.SizeDiffers, AbCompare.Compare(Picture(), Picture(30, 40), all).Verdict);
        Assert.True(AbCompare.Compare(new AbImage(0, 0, []), new AbImage(0, 0, []), all).Failed);
        Assert.Equal(["a.png", "b.png", "c.png"], AbCompare.Union(["b.png", "a.png"], ["c.png", "b.png"]));
    }

    [Fact]
    public void TheDifferencePictureShowsASinglePixel()
    {
        var a = Picture();
        var rgb = AbCompare.DiffImage(a, With(a, 20, 15, 1, 1))!;
        int at(int x, int y) => (y * 40 + x) * 3;
        Assert.True(rgb[at(20, 15)] > 100 && rgb[at(18, 13)] > 100); // a block of 5 x 5 round it
        Assert.Equal(220, rgb[at(14, 9) + 1]); // the frame, 6 pixels outside
        Assert.True(rgb[at(0, 0)] < 64); // the rest is dim
        Assert.Null(AbCompare.DiffImage(a, Picture(30, 40)));
    }

    [Fact]
    public void TheReferenceListCrossesLinesWithSizesAndIncludesTheShotList()
    {
        var shots = ShotList.ParseReference("+shots.txt\n[640x360 1280x720@1.5]\nmenu | --menu | - | frame=90\n[640x360]\nhud | --demo --hud layout=right | - | frame=60\n",
            f => { Assert.Equal("shots.txt", f); return "one | --demo | 100 | close=1,2,3 | far=9"; });
        Assert.Equal(["one", "menu_640x360", "menu_1280x720@1.5", "hud"], shots.Select(s => s.Scene.Name));
        Assert.Equal(["one_close.png", "one_far.png"], shots[0].Files);
        Assert.Equal((1920, 1080), (shots[0].Width, shots[0].Height));
        Assert.Equal(["menu_1280x720@1.5.png"], shots[2].Files);
        Assert.Equal(["--menu", "--hud", "scale=1.5"], shots[2].Scene.Args);
        Assert.Throws<FormatException>(() => ShotList.ParseReference("a | --menu | - | frame=9\na | --menu | - | frame=9", _ => ""));
        Assert.Throws<FormatException>(() => ShotList.ParseReference("a | --menu | - | frame=9 | far=3", _ => ""));
    }

    [Fact]
    public void ALineKeepsItsOwnHudItemsBesideTheScale()
    {
        var shot = ShotList.ParseReference("[640x360@1.5]\nhud | --demo --hud layout=right | - | frame=60", _ => "").Single();
        Assert.Equal(["--demo", "--hud", "layout=right,scale=1.5"], shot.Scene.Args);
    }

    [Fact]
    public void TheShippedReferenceListIsReadable()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Rts.slnx"))) root = Path.GetDirectoryName(root)!;
        string file = Path.Combine(root, ShotList.ReferenceFile);
        var shots = ShotList.ParseReference(File.ReadAllText(file), f => File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!, f)));
        Assert.True(shots.Count > 100);
        Assert.Equal(shots.Sum(s => s.Files.Count()), shots.SelectMany(s => s.Files).Distinct().Count());
        // no misspelt flag; read in the source, because parsing sets static switches the other tests read
        string source = string.Concat(Directory.EnumerateFiles(Path.Combine(root, "src/Rts.Client"), "ClientOptions*.cs").Select(File.ReadAllText));
        Assert.All(shots.SelectMany(s => s.Scene.Args).Where(a => a.StartsWith("--")).Distinct(), a => Assert.Contains($"case \"{a}\"", source));
        // --select with a word nobody knows selects nothing and says nothing: "tanks" stood here, and the picture was the plain HUD
        var db = Rts.Sim.Data.BlueprintDb.LoadDirectory(Rts.Sim.Data.DataPaths.UnitBlueprintDir);
        foreach (var args in shots.Select(s => s.Scene.Args))
            for (int i = 0; i + 1 < args.Length; i++)
                foreach (string what in args[i] == "--select" ? [args[i + 1]] : args[i] == "--ui-groups" ? args[i + 1].Split(',').Select(g => g[(g.IndexOf('=') + 1)..]).ToArray() : Array.Empty<string>())
                    Assert.True(Enumerable.Range(0, db.Count).Any(b => Rts.Client.UI.UiStartup.Matches(what, db[b])), $"{args[i]} {what}: no unit answers to it");
    }

    // Review 2 of R1: ways in which a run passed without having compared what it was asked to compare.
    [Fact]
    public void AClientThatFailedIsNotSavedByItsPictures()
    {
        Assert.Null(ShotList.ClientFault(3, 3, 0, ["SHOT a close 1.0 a.png"]));
        Assert.Equal("exit 139", ShotList.ClientFault(3, 3, 139, []));
        Assert.Equal("SIM FAULT", ShotList.ClientFault(3, 3, 0, ["stderr: SIM FAULT at tick 40"]));
        Assert.Equal("SOME MISSING", ShotList.ClientFault(2, 3, 0, []));
    }

    [Theory]
    [InlineData("--reference --against", "--against")]
    [InlineData("--reference --against --out x", "--against")]
    [InlineData("--reference --a x --b", "--b")]
    [InlineData("--reference --a --b x", "--a")]
    [InlineData("--shotlist --only", "--only")]
    public void AFlagWithoutItsValueIsAnError(string args, string flag) =>
        Assert.Contains(flag, Assert.Throws<ArgumentException>(() => ShotList.Value(args.Split(' '), flag)).Message);

    [Fact]
    public void AnEmptyValueAndAClientFlagAreValues()
    {
        Assert.Equal("", ShotList.Value(["--a", "", "--b", "--nofog"], "--a"));
        Assert.Equal("--nofog", ShotList.Value(["--a", "", "--b", "--nofog"], "--b"));
        Assert.Null(ShotList.Value(["--reference"], "--against"));
    }

    [Fact]
    public void ANameThatMatchesNoLineIsNamed()
    {
        List<string> lines = ["battle", "battle_far", "menu"];
        Assert.Equal(lines, ShotList.Pick(lines, null, l => l));
        Assert.Equal(["battle", "battle_far"], ShotList.Pick(lines, "battle*", l => l));
        Assert.Equal(["menu"], ShotList.Pick(lines, " menu ", l => l));
        string message = Assert.Throws<ArgumentException>(() => ShotList.Pick(lines, "menu,typo,hud*", l => l)).Message;
        Assert.Contains("typo, hud*", message);
        Assert.Throws<ArgumentException>(() => ShotList.Pick(lines, "", l => l));
    }

    /// <summary>A scene that is not there is never drawn as another one: the variant is checked when the options are read, a longer
    /// first word by <see cref="GameSession.CreateSimulation"/>.</summary>
    [Theory]
    [InlineData("strategic")]
    [InlineData("experimental")]
    [InlineData("cybran")]
    [InlineData("units8a")]
    [InlineData("fa")]
    [InlineData("props")]
    [InlineData("deaths")]
    [InlineData("deaths:air")]
    public void AnUnknownVariantOfASceneIsAnError(string scene)
    {
        ClientOptions.Parse(["--scene", scene]);
        Assert.Contains("unknown scene", Assert.Throws<ArgumentException>(() => ClientOptions.Parse(["--scene", scene + ":typo"])).Message);
    }

    [Fact]
    public void LinesThatDrawOnePictureAreNamed() =>
        Assert.Equal(["hud = hud_engineer"], ShotList.SamePictures([("hud", [1, 2]), ("menu", [1, 3]), ("hud_engineer", [1, 2])]));

    /// <summary>(VK7) Without it <c>--shotlist --gfx vk</c> took its pictures with OpenGL, and said nothing.</summary>
    [Fact]
    public void TheEngineGivenToADriverIsItsClients()
    {
        Assert.Equal(["--gfx", "vk", "--gpu", "cpu"], ShotList.EngineOf(["--shotlist", "--gpu", "cpu", "--out", "x", "--gfx", "vk"]));
        Assert.Empty(ShotList.EngineOf(["--reference", "--a", "--gfx gl", "--b", "--gfx vk"])); // each side names its own
        Assert.Throws<ArgumentException>(() => ShotList.EngineOf(["--shotlist", "--gfx", "--compare"]));
    }
}
