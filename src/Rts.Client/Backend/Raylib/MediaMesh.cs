using System.Numerics;
using Raylib_cs;
using Rts.Platform;
using Rts.Platform.Media;

namespace Rts.Client;

/// <summary>(VK1) Meshes from the game to raylib. The arrays inside a raylib mesh are raylib's own copies: <c>UnloadMesh</c> frees them.</summary>
public static class MediaMesh
{
    /// <summary>A mesh on the card that never changes; needs the window. The caller unloads it.</summary>
    public static Mesh Upload(MeshData data)
    {
        var mesh = InMemory(data);
        Raylib.UploadMesh(ref mesh, false);
        return mesh;
    }

    /// <summary>What <see cref="Upload"/> hands to raylib: the streams the data has, copied, and null for the others.</summary>
    public static Mesh InMemory(MeshData data)
    {
        var mesh = new Mesh { VertexCount = data.Positions.Length, TriangleCount = data.Triangles };
        mesh.AllocVertices();
        data.Positions.CopyTo(mesh.VerticesAs<Vector3>());
        if (data.Normals != null) { mesh.AllocNormals(); data.Normals.CopyTo(mesh.NormalsAs<Vector3>()); }
        if (data.Colours != null) { mesh.AllocColors(); data.Colours.CopyTo(mesh.ColorsAs<Colour>()); }
        if (data.Indices != null) { mesh.AllocIndices(); data.Indices.CopyTo(mesh.IndicesAs<ushort>()); }
        if (data.Uv != null) { mesh.AllocTexCoords(); data.Uv.CopyTo(mesh.TexCoordsAs<Vector2>()); }
        if (data.Uv2 != null) { mesh.AllocTexCoords2(); data.Uv2.CopyTo(mesh.TexCoords2As<Vector2>()); }
        if (data.Tangents != null) { mesh.AllocTangents(); data.Tangents.CopyTo(mesh.TangentsAs<Vector4>()); }
        return mesh;
    }
}
