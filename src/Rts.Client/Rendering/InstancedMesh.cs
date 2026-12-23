using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;
using Rts.Platform.Media;

namespace Rts.Client.Rendering;

/// <summary>Per-instance vertex data: model matrix (row-vector System.Numerics layout) + a free vec4.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct InstanceData
{
    public Matrix4x4 Model;
    public Vector4 Data;
}

/// <summary>(V5) Per-instance data of a wide mesh (<see cref="InstancedMesh.Wide"/>): + a second vec4 (tread phase).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct InstanceDataWide
{
    public Matrix4x4 Model;
    public Vector4 Data;
    public Vector4 Data2;
}

/// <summary>
/// A static mesh plus a persistent, growable per-instance vertex buffer attached to the mesh VAO
/// (locations <see cref="LocTransform"/>..+3 = mat4, <see cref="LocData"/> = vec4, divisor 1; a <see cref="Wide"/> mesh
/// adds <see cref="LocData2"/> = a second vec4, the others leave it disabled: the shader reads (0, 0, 0, 1)).
/// Fill <see cref="Add"/> each frame, then <see cref="Draw"/> with an instancing shader bound.
/// </summary>
public sealed unsafe class InstancedMesh : IDisposable
{
    public const uint LocTransform = 10;
    public const uint LocData = 14;
    public const uint LocData2 = 15;
    private const int GlFloat = 0x1406;

    public Mesh Mesh;
    private uint _vbo;
    private int _capacity;
    private InstanceData[] _items = new InstanceData[16];
    public int Count;
    /// <summary>(V5) Instances carry <see cref="InstanceDataWide.Data2"/> (96-byte stride; tread parts only).</summary>
    public readonly bool Wide;
    private InstanceDataWide[]? _wide;
    /// <summary>The mesh has an index buffer. raylib's <c>GenMeshSphere</c> and other round shapes have none: an indexed draw of
    /// one reads its indices from address 0 and the driver crashes.</summary>
    public readonly bool Indexed;

    /// <summary>Takes the mesh to the card (needs the window); what a builder makes comes in here.</summary>
    public InstancedMesh(MeshData data, bool wide = false) : this(MediaMesh.Upload(data), wide) { }

    public InstancedMesh(Mesh mesh, bool wide = false)
    {
        Mesh = mesh;
        Wide = wide;
        Indexed = mesh.Indices != null;
        if (wide) { _wide = new InstanceDataWide[16]; _items = []; }
    }

    public void Clear() => Count = 0;

    public void Add(in Matrix4x4 model, Vector4 data)
    {
        if (_wide != null) { Add(model, data, default); return; }
        if (Count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
        ref var it = ref _items[Count++];
        it.Model = model;
        it.Data = data;
    }

    /// <summary>(V5) Adds an instance of a <see cref="Wide"/> mesh with its second vec4.</summary>
    public void Add(in Matrix4x4 model, Vector4 data, Vector4 data2)
    {
        if (Count == _wide!.Length) Array.Resize(ref _wide, _wide.Length * 2);
        ref var it = ref _wide[Count++];
        it.Model = model;
        it.Data = data;
        it.Data2 = data2;
    }

    private void EnsureBuffer(int count)
    {
        if (count <= _capacity) return;
        int cap = Math.Max(64, _capacity);
        while (cap < count) cap *= 2;
        if (_vbo != 0) Rlgl.UnloadVertexBuffer(_vbo);
        _capacity = cap;
        int stride = Wide ? sizeof(InstanceDataWide) : sizeof(InstanceData);
        Rlgl.EnableVertexArray(Mesh.VaoId);
        _vbo = Rlgl.LoadVertexBuffer(null, cap * stride, true);
        Rlgl.EnableVertexBuffer(_vbo);
        for (uint i = 0; i < 4; i++)
        {
            Rlgl.EnableVertexAttribute(LocTransform + i);
            Rlgl.SetVertexAttribute(LocTransform + i, 4, GlFloat, false, stride, (int)(i * 16));
            Rlgl.SetVertexAttributeDivisor(LocTransform + i, 1);
        }
        Rlgl.EnableVertexAttribute(LocData);
        Rlgl.SetVertexAttribute(LocData, 4, GlFloat, false, stride, 64);
        Rlgl.SetVertexAttributeDivisor(LocData, 1);
        if (Wide)
        {
            Rlgl.EnableVertexAttribute(LocData2);
            Rlgl.SetVertexAttribute(LocData2, 4, GlFloat, false, stride, 80);
            Rlgl.SetVertexAttributeDivisor(LocData2, 1);
        }
        Rlgl.DisableVertexBuffer();
        Rlgl.DisableVertexArray();
    }

    /// <summary>Uploads the instances and issues one instanced draw. The caller binds the shader + uniforms.</summary>
    public void Draw()
    {
        if (Count == 0) return;
        EnsureBuffer(Count);
        if (_wide != null)
            fixed (InstanceDataWide* p = _wide)
                Rlgl.UpdateVertexBuffer(_vbo, p, Count * sizeof(InstanceDataWide), 0);
        else
            fixed (InstanceData* p = _items)
                Rlgl.UpdateVertexBuffer(_vbo, p, Count * sizeof(InstanceData), 0);
        Rlgl.EnableVertexArray(Mesh.VaoId);
        DrawBound();
        Rlgl.DisableVertexArray();
    }

    /// <summary>Draws the instances already uploaded by the last <see cref="Draw"/> (e.g. for a second pass).</summary>
    public void DrawAgain()
    {
        if (Count == 0 || _vbo == 0) return;
        Rlgl.EnableVertexArray(Mesh.VaoId);
        DrawBound();
        Rlgl.DisableVertexArray();
    }

    private void DrawBound()
    {
        if (Indexed) Rlgl.DrawVertexArrayElementsInstanced(0, Mesh.TriangleCount * 3, null, Count);
        else Rlgl.DrawVertexArrayInstanced(0, Mesh.VertexCount, Count);
    }

    public void Dispose()
    {
        if (_vbo != 0) Rlgl.UnloadVertexBuffer(_vbo);
        _vbo = 0;
        Raylib.UnloadMesh(Mesh);
    }
}
