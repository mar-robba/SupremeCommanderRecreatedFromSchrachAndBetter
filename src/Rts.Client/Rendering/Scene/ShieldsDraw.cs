using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.Client.Rendering.Scene;

/// <summary>One dome of a frame, from <see cref="ShieldRenderer.Collect"/>, and as the card reads it (<c>shields.glsl</c>, the same fields).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ShieldRow
{
    /// <summary>Ripples that a dome shows at once.</summary>
    public const int Hits = 6;

    public Vector3 Center;
    public float Radius;
    public Vector3 Tint;
    /// <summary>Half of its height is <see cref="Radius"/> times this.</summary>
    public float HeightScale;
    /// <summary>0 to 1: how much of it is there, while it comes up or collapses.</summary>
    public float Shown;
    public float Flash;
    /// <summary>What is left of its health, 0 to 1: a weak dome flickers.</summary>
    public float Health;
    public float Unused;
    public HitList Struck;

    /// <summary>Where it was struck, and the seconds since; below 0: nothing.</summary>
    [InlineArray(Hits)]
    public struct HitList { private Vector4 _first; }
}

/// <summary>
/// (VK6) The domes of the shields on Vulkan: one draw of one square for each, as large as the dome is on the screen; the shader finds where the
/// ray of a pixel enters the dome and where it leaves it. So the outline is round at any distance, both walls come in the right order, and the dome
/// ends softly at the ground, at a hull and at the water. <see cref="Upload"/> before <see cref="ScenePasses.Record"/>; the frame that draws the rows also forgets them.
/// </summary>
public sealed class ShieldsDraw : IDisposable
{
    /// <summary>shields.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ShieldParameters
    {
        public ulong View, Fog, Ground, Shields;
        public uint SolidDepth, Smoothing;
        public float Time;
    }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _pipeline;
    private BufferHandle _rows;
    private int _room, _count;

    public ShieldsDraw(GpuDevice device)
    {
        _device = device;
        _pipeline = device.CreatePipeline(new GpuPipeline("shields")
        {
            Vertex = VulkanFrame.Shader("shields.vert"), Fragment = VulkanFrame.Shader("shields.frag"), Color = ScenePasses.WorldFormat, Depth = true, DepthKept = true, Blend = GpuBlend.Premultiplied,
        });
        MakeRoom(64);
    }

    private void MakeRoom(int rows)
    {
        if (_room > 0) _device.Destroy(_rows);
        (_rows, _room) = (_device.CreateBuffer("scene", "shields", (long)rows * Unsafe.SizeOf<ShieldRow>()), rows);
    }

    /// <summary>The domes in the order in which they are drawn: the farthest first.</summary>
    public void Upload(ReadOnlySpan<ShieldRow> rows)
    {
        if (rows.Length > _room) MakeRoom(rows.Length * 2);
        if (rows.Length > 0) _device.Upload(_rows, 0, rows);
        _count = rows.Length;
    }

    public void Declare(GpuPass pass) { if (_count > 0) pass.Reads(_rows); }

    /// <summary>In a pass over the world's color. <paramref name="solidDepth"/> = the number of the depth of what is solid.</summary>
    public void Draw(GpuCommands commands, ulong view, ulong fog, ulong ground, uint solidDepth, uint smoothing)
    {
        if (_count == 0) return;
        commands.SetPipeline(_pipeline);
        commands.Push(new ShieldParameters
        {
            View = view, Fog = fog, Ground = ground, Shields = commands.AddressOf(_rows), SolidDepth = solidDepth, Smoothing = smoothing, Time = Atmosphere.Time,
        });
        commands.Draw(6, _count);
        _count = 0;
    }

    public void Dispose()
    {
        _device.Destroy(_pipeline);
        _device.Destroy(_rows);
    }
}
