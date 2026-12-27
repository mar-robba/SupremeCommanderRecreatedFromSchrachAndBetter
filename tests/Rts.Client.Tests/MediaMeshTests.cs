using System.Numerics;
using Raylib_cs;
using Rts.Client.Rendering;
using Rts.Client.Rendering.Materials;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client.Tests;

/// <summary>
/// (VK1) <see cref="MeshData"/> refuses what does not fit together, and reaches raylib's mesh as <see cref="MeshBuilder"/> puts it there.
/// No window: the upload itself needs one and was compared once by hand (platform.md, "Media").
/// </summary>
public unsafe class MediaMeshTests
{
    private static MeshBuilder Plain()
    {
        var b = new MeshBuilder();
        b.Box(new Vector3(0, 0.5f, 0), new Vector3(2, 1, 1), Mat.M(100, 90, 80));
        b.Box(new Vector3(0.3f, 1.5f, -0.2f), new Vector3(0.5f, 0.7f, 0.9f), Mat.T(200));
        return b;
    }

    private static MeshBuilder Skinned()
    {
        var b = new MeshBuilder { Skin = new Skin(3, Tile: 2f, Rot: 0.4f) };
        b.Box(new Vector3(0, 0.5f, 0), new Vector3(2, 1, 1), Mat.M(100, 90, 80));
        b.Skin = new Skin(1, Tile: 0.7f, Paint: true);
        b.Box(new Vector3(-0.3f, 1.5f, 0.2f), new Vector3(0.5f, 0.7f, 0.9f), Mat.G(9, 200, 30));
        return b;
    }

    /// <summary>The raylib mesh the game filled by hand before it had <see cref="MeshData"/>, from what the builder holds.</summary>
    private static Mesh ByHand(MeshBuilder b)
    {
        var mesh = new Mesh { VertexCount = b.VertexCount, TriangleCount = b.TriangleCount };
        mesh.AllocVertices();
        mesh.AllocNormals();
        mesh.AllocColors();
        mesh.AllocIndices();
        for (int i = 0; i < b.VertexCount; i++)
            (mesh.VerticesAs<Vector3>()[i], mesh.NormalsAs<Vector3>()[i], mesh.ColorsAs<Colour>()[i]) = (b.Positions[i], b.NormalAt(i), b.ColorAt(i));
        for (int i = 0; i < b.Indices.Count; i++) mesh.IndicesAs<ushort>()[i] = b.Indices[i];
        if (!b.HasSkin) return mesh;
        mesh.AllocTexCoords();
        mesh.AllocTexCoords2();
        mesh.AllocTangents();
        for (int i = 0; i < b.VertexCount; i++)
            (mesh.TexCoordsAs<Vector2>()[i], mesh.TexCoords2As<Vector2>()[i], mesh.TangentsAs<Vector4>()[i]) = b.SkinData(i);
        return mesh;
    }

    /// <summary>Every stream of a mesh as bytes, null where raylib's pointer is null.</summary>
    private static (string Name, byte[]? Bytes)[] Streams(in Mesh m)
    {
        int n = m.VertexCount;
        return
        [
            ("positions", Of(m.Vertices, 12 * n)), ("normals", Of(m.Normals, 12 * n)), ("colours", Of(m.Colors, 4 * n)), ("indices", Of(m.Indices, 6 * m.TriangleCount)),
            ("uv", Of(m.TexCoords, 8 * n)), ("uv2", Of(m.TexCoords2, 8 * n)), ("tangents", Of(m.Tangents, 16 * n)),
            ("bone indices", Of(m.BoneIndices, 4 * n)), ("bone weights", Of(m.BoneWeights, 16 * n)), ("animated positions", Of(m.AnimVertices, 12 * n)),
        ];

        static byte[]? Of(void* p, int bytes) => p == null ? null : new ReadOnlySpan<byte>(p, bytes).ToArray();
    }

    /// <summary>Frees the arrays only: without a window UnloadMesh would call a card that is not there.</summary>
    private static void Free(in Mesh m)
    {
        foreach (var p in new[] { (nint)m.Vertices, (nint)m.Normals, (nint)m.Colors, (nint)m.Indices, (nint)m.TexCoords, (nint)m.TexCoords2, (nint)m.Tangents })
            if (p != 0) Raylib.MemFree((void*)p);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RaylibGetsWhatTheBuilderGivesIt(bool skinned)
    {
        var b = skinned ? Skinned() : Plain();
        Assert.Equal(skinned, b.HasSkin);
        Mesh expected = ByHand(b), ours = MediaMesh.InMemory(b.Build());
        Assert.Equal((expected.VertexCount, expected.TriangleCount, 0u), (ours.VertexCount, ours.TriangleCount, ours.VaoId));
        var streams = Streams(expected);
        Assert.Equal(skinned ? 7 : 4, streams.Count(s => s.Bytes != null));
        foreach (var ((name, want), (_, got)) in streams.Zip(Streams(ours)))
            Assert.True(want == null ? got == null : got != null && want.AsSpan().SequenceEqual(got), name);
        Free(expected);
        Free(ours);
    }

    /// <summary>With the unit materials on, BakeAo changes colours and skin inside Build: the skin of the first mesh is baked, its colours are not
    /// toned yet; a second mesh of the same builder has both. The other order would repaint every unit.</summary>
    [Fact]
    public void TheFirstMeshOfABuilderHasItsColoursFromBeforeTheBake()
    {
        using var _ = MeshBuilder.BeginAuto(MaterialStyle.Uef, 2f);
        var b = Plain();
        var before = Enumerable.Range(0, b.VertexCount).Select(b.ColorAt).ToArray();
        var skin = Enumerable.Range(0, b.VertexCount).Select(i => b.SkinData(i).Skin).ToArray();
        MeshData first = b.Build(), second = b.Build();
        Assert.Equal(before, first.Colours!);
        Assert.NotEqual(before, second.Colours!);
        Assert.NotEqual(skin, first.Uv2!);
        Assert.Equal(first.Uv2!, second.Uv2!);
    }

    /// <summary>The sky's one triangle: positions and nothing else.</summary>
    [Fact]
    public void AMeshCanHavePositionsOnly()
    {
        var data = new MeshData([new(-1, -1, 0), new(3, -1, 0), new(-1, 3, 0)]);
        Assert.Equal(1, data.Triangles);
        var mesh = MediaMesh.InMemory(data);
        Assert.Equal((3, 1), (mesh.VertexCount, mesh.TriangleCount));
        Assert.Equal(["positions"], Streams(mesh).Where(s => s.Bytes != null).Select(s => s.Name));
        Free(mesh);
        Assert.Equal(0, new MeshData([], [], [], []).Triangles); // MeshLod's answer when nothing is left
    }

    [Fact]
    public void WhatDoesNotFitTogetherIsRefusedByName()
    {
        var p = new Vector3[4];
        ushort[] quad = [0, 1, 2, 0, 2, 3];
        Assert.Equal(2, new MeshData(p, new Vector3[4], new Colour[4], quad, new Vector2[4], new Vector2[4], new Vector4[4]).Triangles);
        Refused("normals", () => new MeshData(p, normals: new Vector3[3], indices: quad));
        Refused("colours", () => new MeshData(p, colours: new Colour[5], indices: quad));
        Refused("uv", () => new MeshData(p, indices: quad, uv: new Vector2[3]));
        Refused("uv2", () => new MeshData(p, indices: quad, uv2: new Vector2[3]));
        Refused("tangents", () => new MeshData(p, indices: quad, tangents: []));
        Refused("indices", () => new MeshData(p, indices: [0, 1, 4]));
        Refused("indices", () => new MeshData(p, indices: [0, 1, 2, 3]));
        Refused("positions", () => new MeshData(p)); // four vertices without indices: a triangle and a corner
        Refused("positions", () => new MeshData(new Vector3[MeshData.MaxVertices + 1], indices: quad));
        Assert.Equal(MeshData.MaxVertices, new MeshData(new Vector3[MeshData.MaxVertices], indices: [0, 1, 65534]).Positions.Length);

        static void Refused(string name, Func<MeshData> make) => Assert.Equal(name, Assert.Throws<ArgumentException>(make).ParamName);
    }
}
