using System.Numerics;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>One triangle, no resources.</summary>
public sealed class TriangleSample : Sample
{
    PipelineHandle _pipeline;

    protected override void Load(GpuFormat color) => _pipeline = Device.CreatePipeline(new GpuPipeline("triangle") { Vertex = Shader("triangle.vert"), Fragment = Shader("triangle.frag"), Color = color });

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        commands.Pass("triangle").Color(target, new Vector4(0.02f, 0.02f, 0.05f, 1)).Begin();
        commands.SetPipeline(_pipeline);
        commands.Draw(3);
        commands.EndPass();
    }

    public override void Dispose() => Device.Destroy(_pipeline);
}
