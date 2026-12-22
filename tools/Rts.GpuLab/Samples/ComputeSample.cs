using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>A compute pass fills a buffer, a drawing pass shows it: the barrier between the two is the point.</summary>
public sealed class ComputeSample : Sample
{
    public const int Side = 128;

    [StructLayout(LayoutKind.Sequential)]
    record struct Parameters(ulong Cells, uint Side, uint Frame);

    PipelineHandle _fill, _show;
    BufferHandle _cells;

    /// <summary>For the test that proves the validation layer watches: leaves the barrier out.</summary>
    public bool ForgetBarrier { get; set; }

    protected override void Load(GpuFormat color)
    {
        _fill = Device.CreateComputePipeline("fill cells", Shader("compute.comp"));
        _show = Device.CreatePipeline("show cells", Shader("cells.vert"), Shader("cells.frag"), color);
        _cells = Device.CreateBuffer("lab", "cells", Side * Side * 4);
    }

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        var parameters = new Parameters(Device.AddressOf(_cells), Side, (uint)frame);
        commands.Barrier(_cells, GpuUse.Undefined, GpuUse.ComputeWrite);
        commands.BeginCompute("fill cells");
        commands.SetPipeline(_fill);
        commands.Push(parameters);
        commands.Dispatch(Side / 8, Side / 8);
        commands.EndPass();
        if (!ForgetBarrier) commands.Barrier(_cells, GpuUse.ComputeWrite, GpuUse.ShaderRead);
        commands.Barrier(target, GpuUse.Undefined, GpuUse.ColorTarget);
        commands.BeginPass("show cells", target, Vector4.Zero);
        commands.SetPipeline(_show);
        commands.Push(parameters);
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
