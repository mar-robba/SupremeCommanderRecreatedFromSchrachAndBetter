using System.Numerics;

namespace Rts.Platform.Media;

/// <summary>
/// (VK1) A mesh in memory, as a builder makes it and before any card has it: one entry per vertex in every stream, triangles of 16-bit
/// indices. A stream that is null is one the mesh does not have; without indices each three vertices are a triangle. The arrays are the
/// caller's own, not copies. What does not fit together is refused here, by name: on the card it would be a wrong picture or a crash.
/// </summary>
public sealed class MeshData
{
    public const int MaxVertices = 65535;

    public Vector3[] Positions { get; }
    public Vector3[]? Normals { get; }
    /// <summary>On unit meshes the alpha is the material tag, not a transparency.</summary>
    public Colour[]? Colours { get; }
    public ushort[]? Indices { get; }
    /// <summary>The first texture coordinates; on unit meshes the detail texture's, in world units.</summary>
    public Vector2[]? Uv { get; }
    /// <summary>The second ones; on unit meshes the skin's layer and tile.</summary>
    public Vector2[]? Uv2 { get; }
    /// <summary>On unit meshes the distances to the edges of the face.</summary>
    public Vector4[]? Tangents { get; }

    public int Triangles => (Indices ?? (Array)Positions).Length / 3;

    public MeshData(Vector3[] positions, Vector3[]? normals = null, Colour[]? colours = null, ushort[]? indices = null,
                    Vector2[]? uv = null, Vector2[]? uv2 = null, Vector4[]? tangents = null)
    {
        int n = positions.Length;
        if (n > MaxVertices) throw new ArgumentException($"a mesh of {n} vertices: 16-bit indices reach {MaxVertices}", nameof(positions));
        SameLength(normals, nameof(normals));
        SameLength(colours, nameof(colours));
        SameLength(uv, nameof(uv));
        SameLength(uv2, nameof(uv2));
        SameLength(tangents, nameof(tangents));
        int corners = indices?.Length ?? n;
        if (corners % 3 != 0) throw new ArgumentException($"{corners} corners are not whole triangles", indices == null ? nameof(positions) : nameof(indices));
        for (int i = 0; i < indices?.Length; i++)
            if (indices[i] >= n) throw new ArgumentException($"index {i} is vertex {indices[i]}, the mesh has {n}", nameof(indices));
        (Positions, Normals, Colours, Indices, Uv, Uv2, Tangents) = (positions, normals, colours, indices, uv, uv2, tangents);

        void SameLength(Array? stream, string name)
        {
            if (stream != null && stream.Length != n) throw new ArgumentException($"{stream.Length} {name} for {n} vertices", name);
        }
    }
}
