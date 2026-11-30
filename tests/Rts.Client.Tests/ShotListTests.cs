using Rts.Client;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V13) The shot list file format, the child arguments / result lines and the contact sheet layout.</summary>
public class ShotListTests
{
    [Fact]
    public void ParsesScenesWithFocusAndDistanceOnlyViews()
    {
        var list = ShotList.Parse("""
            # comment line
            base | --demo --biome desert --exec "spawn tank 5 me" | 300 | close=40 | mid=100,120,110 | far=300  # tail
            held | --scenario nuke --at 80 | - | close=30
            """);
        Assert.Equal(2, list.Count);
        var b = list[0];
        Assert.Equal("base", b.Name);
        Assert.Equal(["--demo", "--biome", "desert", "--exec", "spawn tank 5 me"], b.Args);
        Assert.Equal(300, b.Tick);
        Assert.Equal(3, b.Views.Length);
        Assert.False(b.Views[0].HasFocus);
        Assert.Equal(40f, b.Views[0].Dist);
        Assert.Equal(new ShotView("mid", 100, 120, 110, true), b.Views[1]);
        Assert.Equal(-1, list[1].Tick);
    }

    [Fact]
    public void RejectsBadLines()
    {
        Assert.Throws<FormatException>(() => ShotList.Parse("a | --demo | 10"));
        Assert.Throws<FormatException>(() => ShotList.Parse("a | --demo | 10 | close"));
        Assert.Throws<FormatException>(() => ShotList.Parse("a | --demo | 10 | close=1,2"));
        Assert.Throws<FormatException>(() => ShotList.Parse("a | x | 1 | c=1\na | y | 2 | c=2"));
    }

    [Fact]
    public void ViewsArgAndResultLinesRoundTrip()
    {
        ShotView[] views = [new("close", 0, 0, 35.5f, false), new("far", 64, 80.25f, 400, true)];
        Assert.Equal(views, ShotList.ParseViewsArg(ShotList.ViewsArg(views)));
        var r = new ShotResult("burning_base", "mid", 6.254, "/tmp/a b/burning_base_mid.png");
        Assert.True(ShotList.TryParseResult(ShotList.ResultLine(r), out var back));
        Assert.Equal(("burning_base", "mid", 6.25, r.Path), (back.Scene, back.Zoom, back.GpuMs, back.Path));
        Assert.False(ShotList.TryParseResult("Screenshot saved: x", out _));
    }

    [Fact]
    public void SheetLayoutKeepsTheAspectAndStacksRows()
    {
        var (w, h, tw, th) = ShotList.SheetSize(scenes: 10, cols: 3, shotW: 1920, shotH: 1080, tileW: 640);
        Assert.Equal((1920, 640, 360), (w, tw, th));
        Assert.Equal(10 * (360 + ShotList.LabelHeight), h);
        Assert.Equal((1280, 2 * (360 + ShotList.LabelHeight)), ShotList.TileAt(2, 2, tw, th));
        Assert.Equal("desert  far  GPU 7.10 ms", ShotList.Label("desert", "far", 7.1));
        Assert.EndsWith("no image", ShotList.Label("desert", "far", null));
    }

    [Fact]
    public void TheShippedShotListParses()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Rts.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string path = Path.Combine(dir!.FullName, ShotList.DefaultFile);
        var list = ShotList.Parse(File.ReadAllText(path));
        Assert.Equal(10, list.Count);
        Assert.All(list, s => Assert.Equal(["close", "mid", "far"], s.Views.Select(v => v.Zoom)));
    }
}
