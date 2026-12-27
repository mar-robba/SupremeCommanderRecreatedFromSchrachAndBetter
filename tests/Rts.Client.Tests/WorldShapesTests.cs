using System.Numerics;
using Rts.Platform;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>(VK5) What <see cref="VulkanDraw3D"/> collects of the shapes that the game draws in the world.</summary>
[Collection("HotkeyTable")] // FrameView.Current is shared by the whole process
public class WorldShapesTests
{
    private static readonly Colour Green = new(80, 255, 80, 200);

    [Fact]
    public void ACircleIsClosedAndLiesFlat()
    {
        var draw = new VulkanDraw3D();
        draw.Circle(new Vector3(10, 4, -3), 5, Vector3.UnitX, 90, Green); // as every caller asks for it
        var lines = draw.Shapes;
        Assert.True(lines.Length >= 12);
        for (int i = 0; i < lines.Length; i++)
        {
            Assert.Equal((WorldShape.Kinds.Line, Green), (lines[i].Kind, lines[i].Colour));
            Assert.Equal(4, lines[i].A.Y, 0.0001f);
            Assert.Equal(5, Vector3.Distance(lines[i].A, new Vector3(10, 4, -3)), 0.0001f);
            Assert.Equal(lines[i].B, lines[(i + 1) % lines.Length].A);
        }
    }

    /// <summary>However near the camera is, no piece of a circle lies more than about half a pixel from the arc, and a small far one is cheap.</summary>
    [Theory]
    [InlineData(3, 30, 62)]
    [InlineData(3, 300, 18)]
    [InlineData(3, 4000, 12)]
    [InlineData(40, 200, 90)]
    [InlineData(100, 101, 256)] // the most: a range whose line passes the camera
    public void ACircleHasAsManyPiecesAsTheCameraSees(float radius, float height, int most)
    {
        FrameView.Of(new Camera3(new Vector3(50, height, 50), new Vector3(50, 0, 50), Vector3.UnitZ, 45, Projection.Perspective), 0.5f, 4000, 1920, 1080);
        var draw = new VulkanDraw3D();
        draw.Circle(new Vector3(50, 0, 50), radius, Vector3.UnitX, 90, Green);
        int pieces = draw.Shapes.Length;
        Assert.InRange(pieces, 12, most);
        float inside = radius * (1 - MathF.Cos(MathF.PI / pieces)), pixels = inside / height * 540 * 2.4142f;
        Assert.True(pixels < 0.55f, $"{pieces} pieces: {pixels} pixels inside the arc");
    }

    /// <summary>The ghost of a building: moved, then turned; after the pop nothing is.</summary>
    [Fact]
    public void ABoxIsTurnedRoundItsOwnMiddle()
    {
        var draw = new VulkanDraw3D();
        draw.PushMatrix();
        draw.Translate(100, 2, 50);
        draw.Rotate(90, 0, 1, 0);
        draw.CubeV(Vector3.Zero, new Vector3(2, 4, 6), Green);
        draw.CubeWiresV(Vector3.Zero, new Vector3(2, 4, 6), Green);
        draw.Line(Vector3.Zero, new Vector3(0, 0, 1), Green);
        draw.PopMatrix();
        draw.Line(Vector3.Zero, Vector3.One, Green);
        var rows = draw.Shapes.ToArray();
        Assert.Equal((12, 14), (rows.Count(r => r.Kind == WorldShape.Kinds.Triangle), rows.Count(r => r.Kind == WorldShape.Kinds.Line)));
        Vector3 half = new(3, 2, 1); // x and z have changed places
        float area = 0;
        foreach (var t in rows.Where(r => r.Kind == WorldShape.Kinds.Triangle))
        {
            foreach (var corner in (Vector3[])[t.A, t.B, t.C]) Assert.True(Vector3.Distance(Vector3.Abs(corner - new Vector3(100, 2, 50)), half) < 0.001f, $"{corner}");
            area += Vector3.Cross(t.B - t.A, t.C - t.A).Length() / 2;
        }
        Assert.Equal(2 * (2 * 4 + 4 * 6 + 2 * 6), area, 0.01f); // six whole sides, none twice
        var edges = rows.Where(r => r.Kind == WorldShape.Kinds.Line).Take(12).ToArray();
        Assert.Equal(4 * (2 + 4 + 6), edges.Sum(e => Vector3.Distance(e.A, e.B)), 0.01f);
        Assert.Equal(12, edges.Select(e => Vector3.Round((e.A + e.B) * 10)).Distinct().Count());
        Assert.True(Vector3.Distance(rows[^2].B, new Vector3(101, 2, 50)) < 0.001f, $"front {rows[^2].B}"); // +z turned by a quarter looks along +x
        Assert.Equal((Vector3.Zero, Vector3.One), (rows[^1].A, rows[^1].B));
    }

    [Fact]
    public void WithoutDepthTestIsWrittenInTheRowAndANewFrameForgetsAll()
    {
        var draw = new VulkanDraw3D();
        draw.DisableDepthTest();
        draw.Sphere(Vector3.One, 0.5f, Green);
        draw.EnableDepthTest();
        draw.Triangle(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, Green);
        Assert.Equal([WorldShape.Kinds.Disc | WorldShape.Kinds.Through, WorldShape.Kinds.Triangle], draw.Shapes.ToArray().Select(r => r.Kind));
        draw.DisableDepthTest();
        draw.PushMatrix();
        draw.Translate(1, 2, 3);
        draw.Clear();
        Assert.Equal(0, draw.Shapes.Length);
        draw.Line(Vector3.Zero, Vector3.UnitX, Green);
        Assert.Equal((Vector3.Zero, WorldShape.Kinds.Line), (draw.Shapes[0].A, draw.Shapes[0].Kind));
    }
}
