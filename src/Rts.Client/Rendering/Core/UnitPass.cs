using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary>
/// The solid units of a frame from tables: one indirect call for the sun's shadow and one for the picture, whatever their number and models. In this order:
/// <see cref="Update"/> when the poses are built, <see cref="Choose"/> once a frame, then in each of the two passes <see cref="Declare"/> before
/// <c>Begin</c> and <see cref="Draw"/> after it. Other looks (<see cref="UnitLook"/>) are not drawn here.
/// </summary>
public sealed class UnitPass : IDisposable
{
    /// <summary>What does not change between the units of a pass (units-pass.glsl).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct UnitsParameters
    {
        public ulong View, Sun, Before, Now, OfFrame, Seen, Models, Vertices, Armies;
        public uint ShadowMap, ShadowSampler;
        public float Time;
        public uint Unused;
    }

    /// <summary>Colors of armies on the card; an army past them, or without a color, is gray.</summary>
    public const int MaxArmies = 32;

    /// <summary>A list on the card. Filled again every frame: the card keeps the order of uploads and frames.</summary>
    sealed class Listed
    {
        public readonly UnitDraws Of = new();
        public BufferHandle Entries, Draws;
        public int Room;
    }

    readonly GpuDevice _device;
    readonly MeshPool _pool;
    readonly UnitTable _table;
    readonly PipelineHandle _fromSun, _seen, _seen4;
    readonly BufferHandle _armies;
    readonly Vector4[] _colors = new Vector4[MaxArmies];
    readonly Listed _camera = new(), _sun = new();

    /// <param name="color">The format of the picture; its depth is that of the layer.</param>
    public UnitPass(GpuDevice device, MeshPool pool, Terrain? terrain, GpuFormat color)
    {
        (_device, _pool, _table, Selection) = (device, pool, new UnitTable(device), new UnitSelection(pool, terrain));
        var shadow = new GpuPipeline("unit shadows") { Vertex = VulkanFrame.Shader("units-shadow.vert"), Depth = true };
        var seen = new GpuPipeline("units 1") { Vertex = VulkanFrame.Shader("units.vert"), Fragment = VulkanFrame.Shader("units.frag"), Color = color, Depth = true };
        _fromSun = device.CreatePipeline(shadow);
        _seen = device.CreatePipeline(seen);
        _seen4 = device.CreatePipeline(seen with { Name = "units 4", Samples = 4 });
        _armies = device.CreateBuffer("units", "army colors", MaxArmies * Unsafe.SizeOf<Vector4>());
        Array.Fill(_colors, new Vector4(0.7f, 0.7f, 0.7f, 1));
        device.Upload<Vector4>(_armies, 0, _colors);
        foreach (Listed list in (Listed[])[_camera, _sun])
            list.Draws = device.CreateBuffer("units", "draws", (long)pool.Blueprints.Count * ModelRow.MaxLevels * Unsafe.SizeOf<IndexedDraw>());
    }

    public UnitSelection Selection { get; }

    /// <summary>What <see cref="Choose"/> found last.</summary>
    public UnitDraws Seen => _camera.Of;
    public UnitDraws Shading => _sun.Of;

    /// <summary>What was sent since the start: the tables of the ticks, and the lists of the frames.</summary>
    public long TickBytes => _table.BytesSent;
    public long FrameBytes { get; private set; }

    /// <summary>Sends the colors when one is another.</summary>
    public void SetArmies(ReadOnlySpan<Vector4> colors)
    {
        colors = colors[..Math.Min(colors.Length, MaxArmies)];
        if (colors.SequenceEqual(_colors.AsSpan(0, colors.Length))) return;
        colors.CopyTo(_colors);
        _device.Upload<Vector4>(_armies, 0, _colors);
    }

    /// <summary>After <see cref="PoseTable.Build"/> for this snapshot. Cheap when the tick is the same.</summary>
    public void Update(PoseTable poses, SimSnapshot cur)
    {
        _table.Update(poses);
        Selection.Update(poses, cur);
    }

    /// <summary>Who is drawn this frame, before the first of the two passes is declared.</summary>
    /// <param name="toShadow"><see cref="Sun.ToShadow"/>; null: no shadows this frame.</param>
    /// <param name="height">Of the picture, in pixels.</param>
    public void Choose(in View view, Matrix4x4? toShadow, int height)
    {
        // The second column of the matrix is as long as the projection's scale: the turn before it changes no length.
        float scale = new Vector3(view.ToScreen.M12, view.ToScreen.M22, view.ToScreen.M32).Length();
        Selection.SetLevels(view, UnitLod.PixelsAtUnitDistance(height, scale));
        Selection.Select(view, view.ToScreen, _camera.Of);
        Send(_camera);
        if (toShadow is not { } matrix) return;
        Selection.Select(view, matrix, _sun.Of);
        Send(_sun);
    }

    void Send(Listed list)
    {
        if (list.Of.Units == 0) return;
        if (list.Room < list.Of.Units)
        {
            if (list.Room > 0) _device.Destroy(list.Entries);
            list.Room = Math.Max(4096, (int)BitOperations.RoundUpToPowerOf2((uint)list.Of.Units));
            list.Entries = _device.CreateBuffer("units", "units in view", (long)list.Room * sizeof(uint));
        }
        _device.Upload(list.Entries, 0, list.Of.Entries);
        _device.Upload(list.Draws, 0, list.Of.Draws);
        FrameBytes += (long)list.Of.Units * sizeof(uint) + (long)list.Of.Groups * Unsafe.SizeOf<IndexedDraw>();
    }

    /// <summary>What <see cref="Draw"/> reads, for the pass that will call it.</summary>
    public GpuPass Declare(GpuPass pass, bool fromSun)
    {
        Listed list = fromSun ? _sun : _camera;
        if (list.Of.Units == 0) return pass;
        pass.Reads(_table.Before).Reads(_table.Now).Reads(list.Entries).Draws(list.Draws).Reads(_pool.Models).Reads(_pool.Vertices).Indices(_pool.Indices);
        return fromSun ? pass : pass.Reads(_armies);
    }

    /// <param name="view">The address of this frame's <see cref="View"/>, and of its <see cref="Sun"/>.</param>
    /// <param name="fromSun">In a pass with only depth, one sample; else in the picture.</param>
    /// <param name="shadow">Number of the shadow map and of the sampler that compares; 0 = no shadows.</param>
    /// <param name="time">Seconds, for what moves by itself.</param>
    public void Draw(GpuCommands commands, ulong view, ulong sun, bool fromSun, int samples, (uint Map, uint Sampler) shadow, float time)
    {
        Listed list = fromSun ? _sun : _camera;
        if (list.Of.Units == 0) return;
        commands.SetPipeline(fromSun ? _fromSun : samples > 1 ? _seen4 : _seen);
        commands.BindIndices(_pool.Indices);
        commands.Push(new UnitsParameters
        {
            View = view, Sun = sun, Before = commands.AddressOf(_table.Before), Now = commands.AddressOf(_table.Now), Seen = commands.AddressOf(list.Entries), Models = commands.AddressOf(_pool.Models),
            Vertices = commands.AddressOf(_pool.Vertices), Armies = fromSun ? 0 : commands.AddressOf(_armies), ShadowMap = shadow.Map, ShadowSampler = shadow.Sampler, Time = time,
        });
        commands.DrawIndexedIndirect(list.Draws, 0, list.Of.Groups);
    }

    public void Dispose()
    {
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_fromSun, _seen, _seen4]) _device.Destroy(pipeline);
        foreach (Listed list in (Listed[])[_camera, _sun])
        {
            _device.Destroy(list.Draws);
            if (list.Room > 0) _device.Destroy(list.Entries);
        }
        _device.Destroy(_armies);
        _table.Dispose();
    }
}
