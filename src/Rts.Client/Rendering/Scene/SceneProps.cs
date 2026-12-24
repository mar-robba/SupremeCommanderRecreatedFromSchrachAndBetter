using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Platform.Media;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK7) The trees and rocks of one map on the card: the 16 meshes, the rows of <see cref="PropRows"/>, and the numbers of the rows in sight. Sent are
/// the rows that changed, and the list when the camera or a cell moved; else nothing. <see cref="PropPass"/> draws them, <see cref="SceneMap"/> frees them.
/// </summary>
public sealed class SceneProps : IDisposable
{
    /// <summary>props.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private record struct PropCorner(Vector3 Place, uint Color, Vector3 Normal, uint Unused);

    /// <summary>Puffs of flame and smoke: at most so many trees at a time, so many ticks apart, only when the camera is nearer than this.</summary>
    private const int FireBudget = 64;
    private const float FireEvery = 0.8f, FireDistance = 230;

    private readonly GpuDevice _device;
    private readonly BufferHandle _corners, _indices;
    private readonly (int First, int Count)[] _meshes = new (int, int)[2 * PropRows.Meshes], _groups = new (int, int)[2 * PropRows.Meshes];
    private readonly float[] _height = new float[PropRows.Meshes];
    private BufferHandle _rows, _list;
    private int _rowRoom, _listRoom, _count, _fireRound;
    private uint[] _chosen = [];
    private (Matrix4x4 Camera, Vector3 Place, int Version) _seen = (default, default, -1);
    private double _puffed;

    public PropRows Rows { get; }
    public NatureLook Look { get; }
    /// <summary>The time that is drawn, between the two snapshots like the units: the last whole tick and the part of the next.</summary>
    public int Tick { get; private set; }
    public float Part { get; private set; }
    /// <summary>Trees and rocks in the cells in sight.</summary>
    public int Count => _count;
    /// <summary>Bytes that the last <see cref="Update"/> sent to the card: rows, and the list.</summary>
    public (long Rows, long List) Sent { get; private set; }

    public SceneProps(GpuDevice device, Terrain terrain, Biome biome)
    {
        (_device, Rows, Look) = (device, new PropRows(terrain.Width, terrain.Height), NatureLook.For(biome));
        var corners = new List<PropCorner>();
        var indices = new List<uint>();
        for (int i = 0; i < _meshes.Length; i++)
        {
            bool far = i >= PropRows.Meshes;
            int mesh = i % PropRows.Meshes;
            var (data, height) = mesh < 4 ? PropRenderer.BuildBiomeTree(biome, mesh, far) : PropRenderer.BuildRock(mesh - 4, far, Look);
            if (!far) _height[mesh] = height;
            uint first = (uint)corners.Count;
            for (int v = 0; v < data.Positions.Length; v++)
                corners.Add(new PropCorner(data.Positions[v], Unsafe.BitCast<Rts.Platform.Colour, uint>(data.Colours![v]), data.Normals![v], 0));
            _meshes[i] = (indices.Count, data.Indices!.Length);
            foreach (ushort index in data.Indices) indices.Add(first + index);
        }
        _corners = device.CreateBuffer("scene", "prop meshes", (long)corners.Count * Unsafe.SizeOf<PropCorner>());
        _indices = device.CreateBuffer("scene", "prop indices", (long)indices.Count * sizeof(uint));
        device.Upload<PropCorner>(_corners, 0, CollectionsMarshal.AsSpan(corners));
        device.Upload<uint>(_indices, 0, CollectionsMarshal.AsSpan(indices));
    }

    /// <summary>Once a frame, before the effects are collected: takes over the changes, chooses what is in sight, and gives the burning trees their light and
    /// their puffs (<paramref name="particles"/>, null = none).</summary>
    public void Update(SnapshotMirror mirror, SimSnapshot? prev, SimSnapshot cur, float alpha, FrameView view, ParticleSystem? particles)
    {
        int from = prev != null && prev.Tick < cur.Tick ? prev.Tick : cur.Tick; // a replay can jump back
        double time = from + (double)alpha * (cur.Tick - from);
        Tick = (int)time;
        Part = (float)(time - Tick);
        Rows.Follow(mirror);
        Sent = (SendRows(), Choose(view));
        Burn(time, view, particles);
    }

    private long SendRows()
    {
        ReadOnlySpan<PropRow> rows = Rows.Rows;
        long sent = 0;
        if (_rowRoom < Rows.Room) // larger: all rows again
        {
            if (_rowRoom > 0) _device.Destroy(_rows);
            (_rows, _rowRoom) = (_device.CreateBuffer("scene", "prop rows", (long)Rows.Room * Unsafe.SizeOf<PropRow>()), Rows.Room);
            if (rows.Length > 0) _device.Upload(_rows, 0, rows);
            return (long)rows.Length * Unsafe.SizeOf<PropRow>();
        }
        for (int i = 0; i < Rows.Changed.Count; i++)
        {
            var (first, count) = Rows.Changed[i];
            _device.Upload(_rows, (long)first * Unsafe.SizeOf<PropRow>(), rows.Slice(first, count));
            sent += (long)count * Unsafe.SizeOf<PropRow>();
        }
        return sent;
    }

    private long Choose(FrameView view)
    {
        var now = (view.ViewProj, view.CamPos, Rows.Version);
        if (now == _seen) return 0;
        _seen = now;
        _count = Rows.Choose(view, ref _chosen, _groups);
        if (_count == 0) return 0;
        if (_count > _listRoom)
        {
            if (_listRoom > 0) _device.Destroy(_list);
            _listRoom = Math.Max(1024, _count + _count / 2);
            _list = _device.CreateBuffer("scene", "prop list", (long)_listRoom * sizeof(uint));
        }
        _device.Upload<uint>(_list, 0, _chosen.AsSpan(0, _count));
        return (long)_count * sizeof(uint);
    }

    /// <summary>A light lives one frame, so it is given at every frame; flames and smoke live longer.</summary>
    private void Burn(double time, FrameView view, ParticleSystem? particles)
    {
        IReadOnlyList<int> burning = Rows.Burning(Tick);
        bool puffs = particles != null && Math.Abs(time - _puffed) >= FireEvery && Atmosphere.CameraDistance < FireDistance;
        if (puffs) (_puffed, _fireRound) = (time, _fireRound + 1);
        int budget = FireBudget;
        for (int i = 0; i < burning.Count; i++)
        {
            ref readonly PropRow row = ref Rows.Rows[burning[i]];
            var (model, glow, _, _) = row.At(Tick, Part);
            if (glow <= 0.15f) continue;
            float size = row.Scale, height = _height[row.Mesh], reach = 5 + 3 * size;
            int id = Rows.IdOf(burning[i]);
            Vector3 middle = Vector3.Transform(new Vector3(0, height * 0.5f, 0), model);
            if (!view.SphereVisible(middle, reach)) continue;
            Lights.AddFrame(middle, reach, new Vector3(1.4f, 0.6f, 0.18f) * (glow * (0.8f + 0.2f * MathF.Sin(Atmosphere.Time * 13 + id))));
            if (!puffs || budget == 0 || ((id + _fireRound) & 1) != 0) continue;
            budget--;
            Vector3 crown = Vector3.Transform(new Vector3(0, height * 0.6f, 0), model);
            particles!.Fireball(crown + new Vector3((row.Random - 0.5f) * 0.5f * size, 0, (PropRenderer.Hash(id, 9) - 0.5f) * 0.5f * size), 0.42f * size * glow + 0.15f, 0.55f);
            if (((id + _fireRound) & 3) == 0)
                particles.Smoke(crown + new Vector3(0, 0.6f * size, 0), 0.5f * size, 3.2f, new Vector4(0.12f, 0.11f, 0.1f, 0.4f), new Vector3(0.3f, 1.4f, 0.1f), 3);
        }
    }

    public GpuPass Declare(GpuPass pass) => _count > 0 ? pass.Reads(_rows).Reads(_list).Reads(_corners).Indices(_indices) : pass;

    public (ulong Rows, ulong List, ulong Corners) Addresses(GpuCommands commands) => (commands.AddressOf(_rows), commands.AddressOf(_list), commands.AddressOf(_corners));

    /// <summary>One draw for each mesh and level in sight; the pipeline is set and its parameters pushed.</summary>
    public void Draw(GpuCommands commands)
    {
        commands.BindIndices(_indices);
        for (int g = 0; g < _groups.Length; g++)
            if (_groups[g].Count > 0) commands.DrawIndexed(_meshes[g].Count, _groups[g].Count, _meshes[g].First, _groups[g].First);
    }

    public void Dispose()
    {
        _device.Destroy(_corners);
        _device.Destroy(_indices);
        if (_rowRoom > 0) _device.Destroy(_rows);
        if (_listRoom > 0) _device.Destroy(_list);
    }
}
