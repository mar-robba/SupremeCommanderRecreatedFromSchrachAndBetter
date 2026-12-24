using System.Numerics;
using Rts.Platform;

namespace Rts.Client.Rendering;

public sealed partial class MeshBuilder
{
    /// <summary>(Track C, C2) A builder for imported smooth meshes (the CAD models): <see cref="Plain"/> faces, and,
    /// even inside <see cref="BeginAuto"/>, no automatic skin and no baked AO (track C decision D5: the CAD model's own
    /// smooth normals, the AO bake of 700k vertices is a C7 matter).</summary>
    public static MeshBuilder Unskinned()
    {
        var prev = _autoScope;
        _autoScope = null;
        try { return new MeshBuilder { Plain = true }; }
        finally { _autoScope = prev; }
    }

    /// <summary>(Track C, C2) This builder bakes no AO in <see cref="Upload"/> (a builder made inside
    /// <see cref="BeginAuto"/> for a CAD proxy).</summary>
    public void SkipAo() => _aoBaked = true;

    /// <summary>(Track C, C2) Appends an indexed triangle list as it is: positions through <paramref name="xf"/> (row
    /// vectors; then <see cref="Transform"/>), normals through its rotation (normalised), one colour, the winding of
    /// <paramref name="indices"/> (counter-clockwise = front), no facing guess and no skin. Throws past 65,535 vertices
    /// (16-bit indices) like every face.</summary>
    public void AddIndexed(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals, ReadOnlySpan<int> indices, Colour col, in Matrix4x4 xf)
    {
        if (_pos.Count + positions.Length > 65535) throw new InvalidOperationException("mesh too large for 16-bit indices");
        var m = xf * Transform;
        int baseIdx = _pos.Count;
        for (int i = 0; i < positions.Length; i++)
        {
            _pos.Add(Vector3.Transform(positions[i], m));
            var n = Vector3.TransformNormal(normals[i], m);
            float len = n.Length();
            _nrm.Add(len > 1e-12f ? n / len : Vector3.UnitY);
            _col.Add(col);
            AddNoSkin();
        }
        foreach (int i in indices) _idx.Add((ushort)(baseIdx + i));
    }

    /// <summary>(Track C, C2) Appends vertices with their own normals and colours (already in this builder's space)
    /// and triangles into them; no transform, no skin (the CAD proxy's clustered mesh).</summary>
    public void AddVertices(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> normals, ReadOnlySpan<Colour> colors, ReadOnlySpan<int> indices)
    {
        if (_pos.Count + positions.Length > 65535) throw new InvalidOperationException("mesh too large for 16-bit indices");
        int baseIdx = _pos.Count;
        for (int i = 0; i < positions.Length; i++)
        {
            _pos.Add(positions[i]);
            _nrm.Add(normals[i]);
            _col.Add(colors[i]);
            AddNoSkin();
        }
        foreach (int i in indices) _idx.Add((ushort)(baseIdx + i));
    }

    /// <summary>(Track C, C2) The colour of vertex <paramref name="i"/> (tests, the proxy copy).</summary>
    public Colour ColorAt(int i) => _col[i];

    /// <summary>(Track C, C2) The normal of vertex <paramref name="i"/> (the proxy copy).</summary>
    public Vector3 NormalAt(int i) => _nrm[i];
}
