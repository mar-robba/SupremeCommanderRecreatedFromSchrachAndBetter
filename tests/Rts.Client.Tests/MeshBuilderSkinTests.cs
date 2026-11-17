using System.Numerics;
using Rts.Client.Rendering;

namespace Rts.Client.Tests;

/// <summary>
/// (Owner session 2026-11-17) Skinned faces of <see cref="MeshBuilder"/> (MeshBuilder.Skin.cs): a face without a skin
/// keeps the old layout, a skinned quad gets anchored world-unit UVs and exact distances to its four edges, a bigger
/// polygon is split into triangles that keep real edges only.
/// </summary>
public class MeshBuilderSkinTests
{
    [Fact]
    public void UnskinnedFacesKeepTheOldLayout()
    {
        var b = new MeshBuilder();
        b.Box(new Vector3(0, 0.5f, 0), Vector3.One, Mat.M(100, 100, 100));
        Assert.False(b.HasSkin);
        Assert.Equal(24, b.VertexCount); // 6 quads, 4 corners each
        Assert.Equal(12, b.TriangleCount);
    }

    [Fact]
    public void SkinnedQuadGetsEdgeDistancesAndAnchoredUvs()
    {
        var b = new MeshBuilder { Skin = new Skin(3, Tile: 2f) };
        // A 2 x 1 box: its top face is the quad x -1..1, z -0.5..0.5 at y 1.
        b.Box(new Vector3(0, 0.5f, 0), new Vector3(2, 1, 1), Mat.M(100, 100, 100));
        Assert.True(b.HasSkin);
        bool sawTop = false;
        for (int i = 0; i < b.VertexCount; i++)
        {
            var p = b.Positions[i];
            var (uv, skin, e) = b.SkinData(i);
            Assert.Equal(3f, skin.X);
            Assert.Equal(0.5f, skin.Y, 4);
            // Every corner lies on two edges of its face (distance 0) and is 1 or 2 units from the other two.
            float[] d = [e.X, e.Y, e.Z, e.W];
            Assert.Equal(2, d.Count(v => v < 1e-4f));
            Assert.All(d, v => Assert.True(v < 1e-4f || MathF.Abs(v - 1f) < 1e-4f || MathF.Abs(v - 2f) < 1e-4f, $"edge distance {v}"));
            Assert.True(uv.X >= -1e-4f && uv.Y >= -1e-4f, "anchored UVs start at the face's corner");
            if (MathF.Abs(p.Y - 1f) < 1e-4f && b.SkinData(i).Uv.X > 1.99f) sawTop = true;
        }
        Assert.True(sawTop, "the top face spans 2 units along x");
    }

    [Fact]
    public void BigPolygonsSplitIntoTrianglesWithRealEdgesOnly()
    {
        var b = new MeshBuilder { Skin = new Skin(1) };
        b.Cylinder(Vector3.Zero, Axis.Y, 1f, 1f, 1f, 8, Mat.M(100, 100, 100));
        // 8 side quads (4 corners each) + 2 octagon caps of 6 separate triangles (18 corners each).
        Assert.Equal(8 * 4 + 2 * 18, b.VertexCount);
        float apothem = MathF.Cos(MathF.PI / 8);
        for (int i = 8 * 4; i < b.VertexCount; i++)
        {
            var e = b.SkinData(i).Edges;
            float min = MathF.Min(MathF.Min(e.X, e.Y), MathF.Min(e.Z, e.W));
            Assert.True(min < 1e-4f, "every cap corner lies on an edge of the octagon");
            Assert.True(MathF.Max(MathF.Max(e.X, e.Y), MathF.Max(e.Z, e.W)) <= 2 * apothem + 1e-3f, "no fan diagonal counts as an edge");
        }
    }
}
