using System.Numerics;
using Rts.Client.Input;
using Rts.Client.Rendering;
using Rts.Client.UI;
using Rts.Sim.Orders;

namespace Rts.Client.Tests;

/// <summary>(I3) Pure parts of the in-world feedback: order overlay budget / sampling / projection, glyph per order.</summary>
public class InWorldFeedbackTests
{
    [Fact]
    public void BudgetCapsLegsAndSegments()
    {
        var b = new OrderOverlay.Budget(3, 10);
        Assert.Equal(4, b.Take(4));
        Assert.Equal(4, b.Take(4));
        Assert.Equal(2, b.Take(4)); // only 2 segments left: the leg is drawn coarser
        Assert.Equal(0, b.Take(1)); // legs and segments used up
        Assert.Equal(10, b.Segments);
        var c = new OrderOverlay.Budget(2, 1000);
        c.Take(1); c.Take(1);
        Assert.Equal(0, c.Take(1)); // leg cap
        Assert.Equal(0, new OrderOverlay.Budget(5, 5).Take(0));
    }

    [Fact]
    public void BudgetHoldsAtFiveHundredSelectedUnitsWithLongQueues()
    {
        var b = new OrderOverlay.Budget(OrderOverlay.MaxLegs, OrderOverlay.MaxSegments);
        int drawn = 0;
        for (int u = 0; u < 500; u++)
            for (int o = 0; o < 8; o++)
                drawn += b.Take(OrderOverlay.Subdivisions(80f, 600f, OrderOverlay.StepFor(90f)));
        Assert.True(drawn <= OrderOverlay.MaxSegments);
        Assert.True(b.Legs <= OrderOverlay.MaxLegs);
    }

    [Theory]
    [InlineData(0f, 0f, 2f, 1)]
    [InlineData(10f, 1000f, 2f, 6)]
    [InlineData(10f, 24f, 2f, 3)]     // short on screen: few segments
    [InlineData(1000f, 5000f, 2f, 48)] // clamp
    public void SubdivisionsFollowWorldAndScreenLength(float world, float screen, float step, int expected)
        => Assert.Equal(expected, OrderOverlay.Subdivisions(world, screen, step));

    [Fact]
    public void StepGrowsWithZoom()
    {
        Assert.Equal(2f, OrderOverlay.StepFor(20f));
        Assert.True(OrderOverlay.StepFor(300f) > OrderOverlay.StepFor(100f));
    }

    [Fact]
    public void ProjectorPutsTheTargetAtTheScreenCentre()
    {
        var pj = OrderOverlay.ScreenProjector.From(new Vector3(0, 50, 50), Vector3.Zero, Vector3.UnitY, 45f, 1280, 720);
        Assert.True(pj.Project(Vector3.Zero, out var s));
        Assert.Equal(640f, s.X, 2);
        Assert.Equal(360f, s.Y, 2);
        Assert.True(pj.Project(new Vector3(5, 0, 0), out var r));
        Assert.True(r.X > 640f); // +x is screen right for a camera looking towards -z
        Assert.True(pj.Project(new Vector3(0, 0, -20), out var far));
        Assert.True(far.Y < 360f); // farther away = higher on screen
        Assert.False(pj.Project(new Vector3(0, 60, 120), out _)); // behind the camera
        Assert.True(pj.PixelsPerUnit(Vector3.Zero, Vector3.UnitX) > 0f);
    }

    [Theory]
    [InlineData(OrderType.Move, OrderGlyph.Move)]
    [InlineData(OrderType.Attack, OrderGlyph.Attack)]
    [InlineData(OrderType.AttackMove, OrderGlyph.AttackMove)]
    [InlineData(OrderType.Patrol, OrderGlyph.Patrol)]
    [InlineData(OrderType.Reclaim, OrderGlyph.Reclaim)]
    [InlineData(OrderType.Repair, OrderGlyph.Repair)]
    [InlineData(OrderType.Capture, OrderGlyph.Capture)]
    [InlineData(OrderType.Load, OrderGlyph.Load)]
    [InlineData(OrderType.Unload, OrderGlyph.Unload)]
    [InlineData(OrderType.Teleport, OrderGlyph.Teleport)]
    [InlineData(OrderType.Build, OrderGlyph.Build)]
    [InlineData(OrderType.None, OrderGlyph.None)]
    public void EveryOrderHasItsGlyph(OrderType t, OrderGlyph g) => Assert.Equal(g, OrderGlyphs.For(t));

    [Fact]
    public void EveryOrderTypeMapsWithoutThrowing()
    {
        foreach (OrderType t in Enum.GetValues<OrderType>())
        {
            var g = OrderGlyphs.For(t);
            Assert.True(t == OrderType.None || g != OrderGlyph.None, $"{t} has no glyph");
        }
    }

    private static CursorInput In(SelectionController.CommandMode mode, ContextKind hover, bool overUi = false, bool sel = true, bool onMap = true)
        => new(true, overUi, false, sel, false, false, mode, hover, onMap);

    [Theory]
    [InlineData(ContextKind.Move, CursorKind.Move)]
    [InlineData(ContextKind.Attack, CursorKind.Attack)]
    [InlineData(ContextKind.Guard, CursorKind.Guard)]
    [InlineData(ContextKind.Assist, CursorKind.Assist)]
    [InlineData(ContextKind.Finish, CursorKind.Assist)]
    [InlineData(ContextKind.Repair, CursorKind.Repair)]
    [InlineData(ContextKind.Reclaim, CursorKind.Reclaim)]
    [InlineData(ContextKind.Capture, CursorKind.Capture)]
    [InlineData(ContextKind.Load, CursorKind.Load)]
    [InlineData(ContextKind.Dock, CursorKind.Load)]
    [InlineData(ContextKind.Unload, CursorKind.Unload)]
    [InlineData(ContextKind.None, CursorKind.Os)]
    public void NormalModeCursorFollowsTheContextOrder(ContextKind hover, CursorKind expected)
        => Assert.Equal(expected, Cursors.Choose(In(SelectionController.CommandMode.Normal, hover)));

    [Theory]
    [InlineData(SelectionController.CommandMode.AttackMove, CursorKind.AttackMove)]
    [InlineData(SelectionController.CommandMode.Patrol, CursorKind.Patrol)]
    [InlineData(SelectionController.CommandMode.Move, CursorKind.Move)]
    [InlineData(SelectionController.CommandMode.Guard, CursorKind.Guard)]
    [InlineData(SelectionController.CommandMode.Launch, CursorKind.Launch)]
    [InlineData(SelectionController.CommandMode.Teleport, CursorKind.Teleport)]
    [InlineData(SelectionController.CommandMode.Unload, CursorKind.Unload)]
    [InlineData(SelectionController.CommandMode.TransportTo, CursorKind.Load)]
    [InlineData(SelectionController.CommandMode.Ferry, CursorKind.Ferry)]
    [InlineData(SelectionController.CommandMode.Capture, CursorKind.Invalid)] // nothing capturable under the cursor
    public void CommandModeSetsTheCursor(SelectionController.CommandMode mode, CursorKind expected)
        => Assert.Equal(expected, Cursors.Choose(In(mode, ContextKind.None)));

    [Fact]
    public void OsCursorOverUiWithoutSelectionAndOffTheMapInvalid()
    {
        Assert.Equal(CursorKind.Os, Cursors.Choose(In(SelectionController.CommandMode.AttackMove, ContextKind.None, overUi: true)));
        Assert.Equal(CursorKind.Os, Cursors.Choose(In(SelectionController.CommandMode.Normal, ContextKind.Move, sel: false)));
        Assert.Equal(CursorKind.Invalid, Cursors.Choose(In(SelectionController.CommandMode.Patrol, ContextKind.None, onMap: false)));
        Assert.Equal(CursorKind.Capture, Cursors.Choose(In(SelectionController.CommandMode.Capture, ContextKind.Capture)));
        Assert.Equal(CursorKind.Os, Cursors.Choose(new CursorInput(false, false, false, true, false, false, SelectionController.CommandMode.Move, ContextKind.None, true)));
        Assert.Equal(CursorKind.Os, Cursors.Choose(new CursorInput(true, false, false, true, false, true, SelectionController.CommandMode.Normal, ContextKind.Move, true)));
    }

    [Fact]
    public void EveryCursorHasAGlyphAndParses()
    {
        foreach (var k in Enum.GetValues<CursorKind>())
        {
            if (k == CursorKind.Os) { Assert.Null(Cursors.Parse("os")); continue; }
            Assert.NotEqual(OrderGlyph.None, Cursors.GlyphOf(k));
            Assert.Equal(k, Cursors.Parse(k.ToString().ToLowerInvariant()));
        }
    }
}
