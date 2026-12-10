using Rts.Client.Rendering;
using Rts.Sim.Snapshot;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(E4) The stale strips of a fog texture (Rendering/FogDirtyRows.cs).</summary>
public class FogDirtyRowsTests
{
    [Fact]
    public void FirstTakeIsTheWholeGridThenOnlyTheMarkedBands()
    {
        var d = new FogDirtyRows();
        d.Resize(100, 40);
        var rects = new List<(int X, int Y, int W, int H)>();
        d.Take(rects);
        Assert.Equal([(0, 0, 100, 40)], rects);
        Assert.False(d.Any);
        d.Mark(new FogRect { X = 16, Y = 16, W = 16, H = 16 });
        d.Mark(new FogRect { X = 64, Y = 16, W = 32, H = 16 });
        d.Mark(new FogRect { X = 0, Y = 32, W = 16, H = 8 });
        d.Take(rects);
        Assert.Equal([(16, 16, 80, 16), (0, 32, 16, 8)], rects);
        d.Take(rects);
        Assert.Empty(rects);
        d.MarkAll();
        d.Mark(new FogRect { X = 0, Y = 0, W = 16, H = 16 });
        d.Take(rects);
        Assert.Equal([(0, 0, 100, 40)], rects);
    }
}
