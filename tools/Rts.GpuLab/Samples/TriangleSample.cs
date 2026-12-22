using System.Numerics;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>One triangle, no resources.</summary>
public sealed class TriangleSample : Sample
{
    PipelineHandle _pipeline;

    protected override void Load(GpuFormat color) => _pipeline = Device.CreatePipeline("triangle", Shader("triangle.vert"), Shader("triangle.frag"), color);

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        commands.Barrier(target, GpuUse.Undefined, GpuUse.ColorTarget);
        commands.BeginPass("triangle", target, new Vector4(0.02f, 0.02f, 0.05f, 1));
        commands.SetPipeline(_pipeline);
        commands.Draw(3);
        commands.EndPass();
    }

    public override void Dispose() => Device.Destroy(_pipeline);
}
