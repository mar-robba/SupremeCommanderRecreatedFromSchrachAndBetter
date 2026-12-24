using Rts.Platform;
using System.Numerics;
using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(V7) The pure maths of the dynamic light grid (<see cref="LightGrid"/>): fade curve, the 256 cap with
/// strongest-first selection inside the view rectangle, the per-cell cap of 8, and the view rectangle.</summary>
[Collection("HotkeyTable")] // FrameView.Current is shared by the whole process
public class LightGridTests
{
    private static PointLight L(float x, float z, float r, float c) => new(new Vector3(x, 0, z), r, new Vector3(c));

    [Fact]
    public void FadeRisesFastThenFallsToZero()
    {
        Assert.Equal(0f, LightGrid.Fade(0f, 1f));
        Assert.Equal(1f, LightGrid.Fade(0.08f, 1f), 3);
        Assert.True(LightGrid.Fade(0.04f, 1f) is > 0.4f and < 0.6f);
        Assert.True(LightGrid.Fade(0.5f, 1f) > LightGrid.Fade(0.8f, 1f));
        Assert.Equal(0f, LightGrid.Fade(1f, 1f));
        Assert.Equal(0f, LightGrid.Fade(0.5f, 0f));
        Assert.Equal(0f, LightGrid.Fade(-0.1f, 1f));
    }

    [Fact]
    public void TouchesIsCircleRectangleOverlap()
    {
        Vector2 min = new(0, 0), max = new(10, 10);
        Assert.True(LightGrid.Touches(new Vector2(5, 5), 1, min, max));
        Assert.True(LightGrid.Touches(new Vector2(-2, 5), 2.5f, min, max));
        Assert.False(LightGrid.Touches(new Vector2(-2, 5), 1.5f, min, max));
        Assert.False(LightGrid.Touches(new Vector2(12, 12), 2.8f, min, max)); // corner distance 2.83
        Assert.True(LightGrid.Touches(new Vector2(12, 12), 2.9f, min, max));
    }

    [Fact]
    public void SelectKeepsTheStrongestInsideTheViewUpToTheCap()
    {
        var src = new PointLight[600];
        for (int i = 0; i < src.Length; i++) src[i] = L(50 + i % 20, 50 + i / 20, 5, 0.1f + i * 0.01f);
        src[3] = L(500, 500, 5, 100f); // brightest but far outside the view
        src[4] = L(50, 50, 0, 100f);   // zero radius
        var dst = new PointLight[LightGrid.MaxLights];
        var keys = new float[src.Length];
        var order = new int[src.Length];
        int n = LightGrid.Select(src, new Vector2(0, 0), new Vector2(200, 200), dst, keys, order);
        Assert.Equal(LightGrid.MaxLights, n);
        for (int k = 1; k < n; k++) Assert.True(dst[k - 1].Strength >= dst[k].Strength);
        Assert.Equal(src[599].Color, dst[0].Color);
        Assert.DoesNotContain(dst, l => l.Pos.X == 500f || l.Radius == 0f);
        // the weakest kept is the 256th strongest of the valid ones (index 599 - 255 = 344)
        Assert.Equal(src[344].Color, dst[n - 1].Color);
    }

    [Fact]
    public void SelectKeepsInputOrderOnTies()
    {
        var src = new[] { L(1, 1, 3, 1), L(2, 2, 3, 1), L(3, 3, 3, 1) };
        var dst = new PointLight[2];
        int n = LightGrid.Select(src, Vector2.Zero, new Vector2(10, 10), dst, new float[3], new int[3]);
        Assert.Equal(2, n);
        Assert.Equal(1f, dst[0].Pos.X);
        Assert.Equal(2f, dst[1].Pos.X);
    }

    [Fact]
    public void BinCapsEachCellStrongestFirst()
    {
        int cells = LightGrid.Cells, per = LightGrid.PerCell;
        var lights = new PointLight[per + 4];
        // more lights than fit over the same point, already strongest first: the cell keeps the first ones
        for (int i = 0; i < lights.Length; i++) lights[i] = L(15, 15, 2, 10 - i * 0.5f);
        var index = new float[cells * cells * per];
        var counts = new byte[cells * cells];
        LightGrid.Bin(lights, Vector2.Zero, new Vector2(cells * 10, cells * 10), cells, per, index, counts, new float[index.Length]); // 10-unit cells
        int cell = 1 * cells + 1;
        Assert.Equal(per, counts[cell]);
        for (int k = 0; k < per; k++) Assert.Equal(k, (int)index[cell * per + k]);
        Assert.Equal(0, counts[0]);
        Assert.Equal(-1f, index[0]);
    }

    [Fact]
    public void BinPutsALightInEveryCellItsCircleTouches()
    {
        int cells = LightGrid.Cells, per = LightGrid.PerCell;
        var index = new float[cells * cells * per];
        var counts = new byte[cells * cells];
        // radius 6 at (20, 20) with 10-unit cells: touches the four cells x, z in 1..2
        LightGrid.Bin([L(20, 20, 6, 1)], Vector2.Zero, new Vector2(cells * 10, cells * 10), cells, per, index, counts, new float[index.Length]);
        int total = 0;
        for (int c = 0; c < counts.Length; c++) total += counts[c];
        Assert.Equal(4, total);
        foreach (var (x, z) in new[] { (1, 1), (2, 1), (1, 2), (2, 2) }) Assert.Equal(1, counts[z * cells + x]);
        // a light at the grid's edge is clamped into the border cells, never out of range
        LightGrid.Bin([L(-3, cells * 10 + 5, 8, 1)], Vector2.Zero, new Vector2(cells * 10, cells * 10), cells, per, index, counts, new float[index.Length]);
        Assert.Equal(1, counts[(cells - 1) * cells]);
    }

    [Fact]
    public void AFullCellKeepsTheLightsThatGiveItTheMostLight()
    {
        int cells = LightGrid.Cells, per = LightGrid.PerCell;
        // cell (1, 1) = 10..20: a cell's fill of strong lights far to the left whose edge just reaches it, then a weak one inside it
        var lights = new PointLight[per + 1];
        for (int i = 0; i < per; i++) lights[i] = L(-20, 15, 31, 5);
        lights[per] = L(15, 15, 4, 0.5f);
        var index = new float[cells * cells * per];
        var counts = new byte[cells * cells];
        int dropped = LightGrid.Bin(lights, Vector2.Zero, new Vector2(cells * 10, cells * 10), cells, per, index, counts, new float[index.Length]);
        int first = (1 * cells + 1) * per;
        Assert.Equal(per, (int)index[first]);
        // ties keep the input order, and the last of them is the one left out
        for (int k = 1; k < per; k++) Assert.Equal(k - 1, (int)index[first + k]);
        Assert.Equal(1, dropped);
    }

    /// <summary>The rule until R1: a full cell refuses every later light, in the order of global strength.</summary>
    private static void BinByGlobalStrength(PointLight[] lights, Vector2 max, int cells, int per, float[] index, byte[] counts)
    {
        Array.Fill(index, -1f);
        Array.Clear(counts);
        var cell = max / cells;
        for (int i = 0; i < lights.Length; i++)
            for (int k = 0; k < cells * cells; k++)
            {
                var cmin = new Vector2(k % cells, k / cells) * cell;
                if (counts[k] < per && LightGrid.Touches(new Vector2(lights[i].Pos.X, lights[i].Pos.Z), lights[i].Radius, cmin, cmin + cell))
                    index[k * per + counts[k]++] = i;
            }
    }

    [Fact]
    public void LitGroundDoesNotStepAtTheCellsOfACrowdedGrid()
    {
        int cells = LightGrid.Cells, per = LightGrid.PerCell;
        var max = new Vector2(110, 110);
        var rng = new Random(7);
        var src = new PointLight[LightGrid.MaxLights];
        for (int i = 0; i < src.Length; i++)
            src[i] = new PointLight(new Vector3(rng.NextSingle() * max.X, 1 + rng.NextSingle() * 3, rng.NextSingle() * max.Y),
                4 + rng.NextSingle() * 14, new Vector3(1f, 0.6f, 0.3f) * (0.3f + 1.5f * rng.NextSingle()));
        var lights = new PointLight[src.Length];
        int n = LightGrid.Select(src, Vector2.Zero, max, lights, new float[src.Length], new int[src.Length]);
        Assert.Equal(src.Length, n);
        var index = new float[cells * cells * per];
        var counts = new byte[cells * cells];
        BinByGlobalStrength(lights, max, cells, per, index, counts);
        var before = LightGrid.BorderSteps(lights, Vector2.Zero, max, cells, per, index, counts, (_, _) => 0f);
        LightGrid.Bin(lights, Vector2.Zero, max, cells, per, index, counts, new float[index.Length]);
        var after = LightGrid.BorderSteps(lights, Vector2.Zero, max, cells, per, index, counts, (_, _) => 0f);
        Assert.True(before.FullCells > cells * cells / 2, $"the set must be crowded: {before}");
        Assert.True(after.Mean < before.Mean * 0.6f && after.Largest < before.Largest * 0.5f, $"global strength {before}, light in the cell {after}");
    }

    [Fact]
    public void ViewBoundsCoversTheGroundUnderATopDownCamera()
    {
        var cam = new Vector3(100, 80, 100);
        var view = FrameView.Of(new Camera3(cam, new Vector3(100, 0, 100.01f), Vector3.UnitY, 60, Projection.Perspective), 0.5f, 2000f, 1600, 900);
        var (min, max) = LightGrid.ViewBounds(cam, view.CornerRays(new Vector3[4]), -5, 10, 1000, new Vector2(-40), new Vector2(296));
        // at y = -5 the half height of the view is 85 * tan(30°) = 49, the half width 87
        Assert.InRange(min.X, 100 - 90, 100 - 84);
        Assert.InRange(max.X, 100 + 84, 100 + 90);
        Assert.InRange(min.Y, 100 - 52, 100 - 46);
        Assert.InRange(max.Y, 100 + 46, 100 + 52);
        // clamped to the map rectangle
        var (cmin, cmax) = LightGrid.ViewBounds(cam, view.CornerRays(new Vector3[4]), -5, 10, 1000, new Vector2(60), new Vector2(140));
        Assert.Equal(new Vector2(60), cmin);
        Assert.Equal(new Vector2(140), cmax);
    }

    /// <summary>A camera near the ground, below the upper plane: the ground at the lower edge of the screen is in the rectangle too.</summary>
    [Fact]
    public void ViewBoundsHoldsTheGroundInFrontOfALowCamera()
    {
        var cam = new Vector3(100, 18, 112);
        var view = FrameView.Of(new Camera3(cam, new Vector3(100, 0, 100), Vector3.UnitY, 45, Projection.Perspective), 0.5f, 2000f, 1600, 900);
        ReadOnlySpan<Vector3> corners = view.CornerRays(new Vector3[4]);
        var (min, max) = LightGrid.ViewBounds(cam, corners, -12, 24, 216, new Vector2(-40), new Vector2(296));
        foreach (Vector3 dir in corners)
        {
            Assert.True(dir.Y < 0, "every corner of the screen shows ground");
            foreach (float y in new[] { -6f, 0f, 8f })
            {
                Vector3 p = cam + dir * ((y - cam.Y) / dir.Y);
                Assert.True(p.X >= min.X && p.X <= max.X && p.Z >= min.Y && p.Z <= max.Y, $"{p} is outside {min} to {max}");
            }
        }
    }
}
