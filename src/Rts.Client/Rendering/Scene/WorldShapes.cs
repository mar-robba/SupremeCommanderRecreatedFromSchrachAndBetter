using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK5) Range rings, order markers, ferry routes, ghosts of buildings: everything that <see cref="Draw3D"/> collected in this frame, in one draw and in
/// its order, blended over the world. Lines are as wide as some pixels at any distance, with soft edges that need no anti-aliasing.
/// </summary>
public sealed class WorldShapes : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WorldShapeParameters { public ulong View, Shapes; public Vector2 Size; public float LineWidth; }

    /// <summary>Of a line, in pixels of a picture 1080 high; never under one.</summary>
    private const float LineWidth = 1.5f;

    private readonly GpuDevice _device;
    private readonly PipelineHandle _pipeline;
    private BufferHandle _rows;
    private int _room, _count;

    public WorldShapes(GpuDevice device)
    {
        _device = device;
        _pipeline = device.CreatePipeline(new GpuPipeline("world shapes")
        {
            Vertex = VulkanFrame.Shader("world-shapes.vert"), Fragment = VulkanFrame.Shader("world-shapes.frag"), Color = ScenePasses.WorldFormat, Depth = true, DepthKept = true, Blend = GpuBlend.ByAlpha,
        });
        MakeRoom(4096);
    }

    private void MakeRoom(int shapes)
    {
        if (_room > 0) _device.Destroy(_rows);
        (_rows, _room) = (_device.CreateBuffer("scene", "world shapes", (long)shapes * Unsafe.SizeOf<WorldShape>()), shapes);
    }

    /// <summary>Before the first pass of the frame, once.</summary>
    public void Upload(ReadOnlySpan<WorldShape> shapes)
    {
        _count = shapes.Length;
        if (_count == 0) return;
        if (_count > _room) MakeRoom(_count + _count / 2);
        _device.Upload(_rows, 0, shapes);
    }

    public GpuPass Declare(GpuPass pass) => _count > 0 ? pass.Reads(_rows) : pass;

    /// <summary>In a pass over the world's colour and depth, after all that it must lie on; <paramref name="width"/> and height = the part drawn.</summary>
    public void Draw(GpuCommands commands, ulong view, int width, int height)
    {
        if (_count == 0) return;
        commands.SetPipeline(_pipeline);
        commands.Push(new WorldShapeParameters
        {
            View = view, Shapes = commands.AddressOf(_rows), Size = new Vector2(width, height), LineWidth = MathF.Max(1, LineWidth * height / 1080),
        });
        commands.Draw(6, _count);
    }

    public void Dispose()
    {
        _device.Destroy(_pipeline);
        _device.Destroy(_rows);
    }
}
