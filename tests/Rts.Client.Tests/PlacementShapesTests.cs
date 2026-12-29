using System.Numerics;
using Rts.Client.Input;
using Rts.Client.Menus;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;

namespace Rts.Client.Tests;

/// <summary>Structure drags: line, rectangle, wall fill, split among engineers (pure, Input/PlacementShapes).</summary>
public class PlacementShapesTests
{
    private static List<Vector2> Lay(Vector2 a, Vector2 c, int fx, int fz, int max = PlacementShapes.MaxCount)
    {
        var l = new List<Vector2>();
        int n = PlacementShapes.Line(a, c, fx, fz, l, max);
        Assert.Equal(n, l.Count);
        return l;
    }

    [Fact]
    public void NoDragIsASingleGhostAtTheAnchor()
    {
        var l = Lay(new Vector2(11, 11), new Vector2(11, 11), 2, 2);
        Assert.Equal([new Vector2(11, 11)], l);
    }

    [Fact]
    public void HorizontalDragStepsOneFootprintAlongX()
    {
        // 2x2 footprint, drag 7 cells right and 1 down: dominant axis X, 7/2 = 3.5 footprints -> 4 steps, 5 ghosts.
        var l = Lay(new Vector2(11, 11), new Vector2(18, 12), 2, 2);
        Assert.Equal([new(11, 11), new(13, 11), new(15, 11), new(17, 11), new(19, 11)], l);
    }

    [Fact]
    public void VerticalDragGoesBackwardsAlongZ()
    {
        // 1x1 footprint (odd: centers on .5): straight up the Z axis toward smaller z.
        var l = Lay(new Vector2(20.5f, 30.5f), new Vector2(21.5f, 26.5f), 1, 1);
        Assert.Equal([new(20.5f, 30.5f), new(20.5f, 29.5f), new(20.5f, 28.5f), new(20.5f, 27.5f), new(20.5f, 26.5f)], l);
    }

    [Fact]
    public void DiagonalDragStepsOnBothAxesWithoutOverlap()
    {
        var l = Lay(new Vector2(10, 10), new Vector2(16, 4), 2, 2);
        Assert.Equal([new(10, 10), new(12, 8), new(14, 6), new(16, 4)], l);
        // Consecutive footprints never overlap: they are a full footprint apart on at least one axis.
        for (int i = 1; i < l.Count; i++)
            Assert.True(MathF.Abs(l[i].X - l[i - 1].X) >= 2 || MathF.Abs(l[i].Y - l[i - 1].Y) >= 2);
    }

    [Fact]
    public void NonSquareFootprintUsesItsOwnSizePerAxis()
    {
        // 3 wide (x) by 1 deep (z): a 6-cell drag on z is 6 footprints, on x only 2.
        Assert.Equal(7, Lay(new Vector2(5.5f, 5.5f), new Vector2(5.5f, 11.5f), 3, 1).Count);
        var lx = Lay(new Vector2(5.5f, 5.5f), new Vector2(11.5f, 5.5f), 3, 1);
        Assert.Equal([new(5.5f, 5.5f), new(8.5f, 5.5f), new(11.5f, 5.5f)], lx);
    }

    [Fact]
    public void LongDragIsCapped()
    {
        var l = Lay(new Vector2(0.5f, 0.5f), new Vector2(500.5f, 0.5f), 1, 1, max: 10);
        Assert.Equal(10, l.Count);
        Assert.Equal(new Vector2(9.5f, 0.5f), l[^1]);
    }

    // ------------------------------------------------------------------ (I6a) rectangle

    private static (List<Vector2> P, ShapeSize S) Rect(Vector2 a, Vector2 c, int foot, int gap, int max = PlacementShapes.MaxRectangle)
    {
        var l = new List<Vector2>();
        var s = PlacementShapes.Rectangle(a, c, foot, foot, gap, l, max);
        Assert.Equal(s.Columns * s.Rows, l.Count);
        Assert.Equal(l.Count, l.Distinct().Count());
        return (l, s);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 3)]
    public void RectangleStepsAreFootprintPlusGap(int gap, int step)
    {
        var (l, s) = Rect(new(11, 11), new(11 + 3 * step, 11 + 2 * step), 2, gap);
        Assert.Equal(new ShapeSize(4, 3, false), s);
        Assert.Equal(new Vector2(11, 11), l[0]);
        Assert.Equal(new Vector2(11 + step, 11), l[1]);
        Assert.Equal(new Vector2(11 + 3 * step, 11 + 2 * step), l[^1]);
    }

    [Fact]
    public void RectangleGoesTowardTheCursorInEveryDirection()
    {
        foreach (var (sx, sz) in new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) })
        {
            var (l, s) = Rect(new(50.5f, 50.5f), new(50.5f + sx * 6, 50.5f + sz * 3), 3, 0);
            Assert.Equal((3, 2), (s.Columns, s.Rows));
            Assert.Equal(new Vector2(50.5f + sx * 6, 50.5f + sz * 3), l[^1]);
        }
    }

    [Fact]
    public void RectangleWithoutADragIsOneCopy()
    {
        var (l, s) = Rect(new(5, 5), new(5, 5), 2, 1);
        Assert.Equal([new Vector2(5, 5)], l);
        Assert.Equal(new ShapeSize(1, 1, false), s);
    }

    [Fact]
    public void RectangleStopsAtTheMaximumAndSaysSo()
    {
        var (l, s) = Rect(new(0, 0), new(4000, 3000), 2, 0);
        Assert.True(s.Capped);
        Assert.True(l.Count <= PlacementShapes.MaxRectangle && l.Count > PlacementShapes.MaxRectangle / 2);
        Assert.Contains("maximum", PlacementShapes.Hint(DragShape.Rectangle, s, l.Count, 0, 1, 1, 0, "K"));
    }

    // ------------------------------------------------------------------ (I6a) wall fill

    [Theory]
    [InlineData(7, 7)]
    [InlineData(7, -7)]
    [InlineData(-9, 4)]
    [InlineData(-3, -11)]
    [InlineData(6, 0)]
    [InlineData(0, -5)]
    [InlineData(0, 0)]
    public void WallFillsEveryCellWithoutCornerGaps(int dx, int dz)
    {
        var a = new Vector2(30.5f, 30.5f);
        var l = new List<Vector2>();
        var s = PlacementShapes.Wall(a, a + new Vector2(dx, dz), 1, 1, l);
        Assert.False(s.Capped);
        Assert.Equal(Math.Abs(dx) + Math.Abs(dz) + 1, l.Count);
        Assert.Equal(a, l[0]);
        Assert.Equal(a + new Vector2(dx, dz), l[^1]);
        for (int i = 1; i < l.Count; i++) Assert.Equal(1f, Vector2.Distance(l[i - 1], l[i])); // side by side, never corner to corner
        foreach (var p in l)
        {
            // Never further than one cell from the ideal line.
            var d = new Vector2(dx, dz);
            if (d == Vector2.Zero) continue;
            var r = p - a;
            Assert.True(Math.Abs(r.X * d.Y - r.Y * d.X) / d.Length() <= 1f, $"{p} is off the line");
        }
    }

    [Fact]
    public void WallStopsAtTheMaximum()
    {
        var l = new List<Vector2>();
        Assert.True(PlacementShapes.Wall(new(0.5f, 0.5f), new(900.5f, 900.5f), 1, 1, l).Capped);
        Assert.Equal(PlacementShapes.MaxWall, l.Count);
    }

    // ------------------------------------------------------------------ (I6a) split among the engineers

    [Fact]
    public void OneEngineerWalksFromCopyToNearestCopy()
    {
        var res = PlacementShapes.Split([new(0, 0)], [new(30, 0), new(10, 0), new(20, 0)]);
        Assert.Equal([1, 2, 0], res.Select(r => r.Copy));
        Assert.All(res, r => Assert.Equal([0], r.Engineers));
    }

    [Fact]
    public void ThreeEngineersShareTwelveCopiesEvenlyAndRepeatably()
    {
        var (copies, _) = Rect(new(20, 20), new(26, 24), 2, 0);
        Vector2[] eng = [new(10, 22), new(40, 22), new(23, 5)];
        var res = PlacementShapes.Split(eng, copies);
        Assert.Equal(Enumerable.Range(0, 12), res.Select(r => r.Copy).Order());
        for (int e = 0; e < 3; e++) Assert.Equal(4, res.Count(r => r.Engineers.Contains(e)));
        var again = PlacementShapes.Split(eng, copies);
        Assert.Equal(res.Select(r => (r.Copy, r.Engineers[0])), again.Select(r => (r.Copy, r.Engineers[0])));
    }

    [Fact]
    public void TiesGoToTheLowerEngineerThenTheLowerCopy()
    {
        var res = PlacementShapes.Split([new(0, 0), new(0, 0)], [new(5, 0), new(-5, 0)]);
        Assert.Equal([(0, 0), (1, 1)], res.Select(r => (r.Copy, r.Engineers[0])));
    }

    [Fact]
    public void SpareEngineersHelpOnTheNearestCopy()
    {
        var res = PlacementShapes.Split([new(0, 0), new(100, 0), new(99, 0), new(1, 0)], [new(0, 5), new(100, 5)]);
        Assert.Equal(2, res.Count);
        Assert.Equal([0, 3], res.Single(r => r.Copy == 0).Engineers.Order());
        Assert.Equal([1, 2], res.Single(r => r.Copy == 1).Engineers.Order());
        Assert.Empty(PlacementShapes.Split([], [new(1, 1)]));
        Assert.Empty(PlacementShapes.Split([new(1, 1)], []));
    }

    [Fact]
    public void AFullEngineerGetsNothingMore()
    {
        List<Vector2> copies = [new(1, 0), new(2, 0), new(3, 0), new(4, 0), new(5, 0)];
        var res = PlacementShapes.Split([new(0, 0), new(50, 0), new(60, 0)], copies, [1, 3, 0]);
        Assert.Equal(1, res.Count(r => r.Engineers.Contains(0)));
        Assert.Equal(3, res.Count(r => r.Engineers.Contains(1)));
        Assert.Equal(4, res.Count); // the fifth has no room anywhere
        Assert.DoesNotContain(res, r => r.Engineers.Contains(2));
    }

    /// <summary>The snapshot copies at most 32 orders of a unit: the free places come from the true length.</summary>
    [Theory]
    [InlineData(40, 24)]
    [InlineData(64, 0)]
    public void RoomCountsTheWholeQueueNotTheCopiedPart(int orders, int free)
    {
        var db = BlueprintDb.LoadDirectory(DataPaths.UnitBlueprintDir);
        var sim = GameSession.CreateSimulation(db, GameConfig.FromOptions(ClientOptions.Parse(["--demo"])), out _);
        sim.Step([]);
        var u = sim.World.Units;
        int slot = u.AliveList[0];
        u.Orders[slot].Clear();
        for (int i = 0; i < orders; i++) u.Orders[slot].Enqueue(Order.BuildAt(0, new(i, 0)));
        var snap = new SimSnapshot();
        SnapshotWriter.Write(sim.World, snap);
        Assert.True(snap.TryGetUnit(slot, snap.Units[snap.SlotToView[slot]].Gen, out var v));
        Assert.Equal([free], BuildPlacement.Room([new UnitHandle(slot, v.Gen)], snap, true));
        Assert.Equal([64], BuildPlacement.Room([new UnitHandle(slot, v.Gen)], snap, false));
    }

    [Fact]
    public void ALineSkipsBuildersWithoutRoom()
    {
        Assert.Equal([0, 2], PlacementShapes.LineBuilders([2, 0, 5], 0));
        Assert.Equal([2], PlacementShapes.LineBuilders([2, 0, 5], 2));
        Assert.Empty(PlacementShapes.LineBuilders([0, 0], 0));
    }

    [Fact]
    public void HintTellsCountCostAndGap()
    {
        string s = PlacementShapes.Hint(DragShape.Rectangle, new(4, 3, false), 10, 2, 150, 1000, 1, "K");
        Assert.Equal("4 × 3: 10 to build, 2 blocked (skipped)  ·  1,500 mass, 10,000 energy  ·  gap 1 (K)", s);
        Assert.Equal("nothing to build, 1 blocked (skipped)", PlacementShapes.Hint(DragShape.Line, default, 0, 1, 5, 5, 0, ""));
    }

    [Theory]
    [InlineData(false, false, false, true, null)]             // a plain click places one
    [InlineData(false, true, false, true, null)]              // Alt without Shift: still one
    [InlineData(true, false, false, true, DragShape.Line)]
    [InlineData(true, true, false, true, DragShape.Rectangle)]
    [InlineData(false, false, true, true, DragShape.Wall)]    // a wall drags without Shift
    [InlineData(true, false, true, true, DragShape.Wall)]
    [InlineData(true, true, true, true, DragShape.Rectangle)]
    [InlineData(true, true, false, false, null)]              // extractors are never dragged
    public void ThePressPicksTheShape(bool shift, bool alt, bool wall, bool canLine, DragShape? shape) =>
        Assert.Equal(shape, PlacementShapes.OnPress(shift, alt, wall, canLine));

    [Fact]
    public void AltDuringADragMakesARectangleThatStays()
    {
        var s = PlacementShapes.WhileDragging(DragShape.Line, shift: true, alt: false);
        Assert.Equal(DragShape.Line, s);
        s = PlacementShapes.WhileDragging(s, shift: true, alt: true);
        Assert.Equal(DragShape.Rectangle, s);
        Assert.Equal(DragShape.Rectangle, PlacementShapes.WhileDragging(s, shift: true, alt: false));
        Assert.Equal(DragShape.Wall, PlacementShapes.WhileDragging(DragShape.Wall, shift: false, alt: true));
    }
}
