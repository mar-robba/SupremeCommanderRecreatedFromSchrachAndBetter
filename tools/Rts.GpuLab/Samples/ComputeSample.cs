using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>A compute pass fills a buffer, a drawing pass shows it: the barrier between the two, which follows from what they declare, is the point.</summary>
public sealed class ComputeSample : Sample
{
    public const int Side = 128;

    [StructLayout(LayoutKind.Sequential)]
    record struct CellsParameters(ulong Grid, uint Side, uint Frame);

    PipelineHandle _fill, _show;
    BufferHandle _cells;

    protected override void Load(GpuFormat color)
    {
        _fill = Device.CreatePipeline(new GpuPipeline("fill cells") { Compute = Shader("compute.comp") });
        _show = Device.CreatePipeline(new GpuPipeline("show cells") { Vertex = Shader("cells.vert"), Fragment = Shader("cells.frag"), Color = color });
        _cells = Device.CreateBuffer("lab", "cells", Side * Side * 4);
    }

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        commands.Pass("fill cells").Writes(_cells).Begin();
        commands.SetPipeline(_fill);
        commands.Push(new CellsParameters(commands.AddressOf(_cells), Side, (uint)frame));
        commands.Dispatch(Side / 8, Side / 8);
        commands.EndPass();
        commands.Pass("show cells").Color(target, Vector4.Zero).Reads(_cells).Begin();
        commands.SetPipeline(_show);
        commands.Push(new CellsParameters(commands.AddressOf(_cells), Side, (uint)frame));
        commands.Draw(3);
        commands.EndPass();
    }

    public override void Dispose()
    {
        Device.Destroy(_fill);
        Device.Destroy(_show);
        Device.Destroy(_cells);
    }
}
