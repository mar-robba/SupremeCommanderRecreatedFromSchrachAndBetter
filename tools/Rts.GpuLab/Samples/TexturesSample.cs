using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.GpuLab.Samples;

/// <summary>A board of cells in one draw, red and green by turns: each instance reads the texture whose number it carries.</summary>
public sealed class TexturesSample : Sample
{
    public const int Side = 16;

    [StructLayout(LayoutKind.Sequential)]
    record struct BoardParameters(uint Red, uint Green, uint Smoothing, uint Side);

    PipelineHandle _pipeline;
    TextureHandle _red, _green;
    SamplerHandle _sampler;

    protected override void Load(GpuFormat color)
    {
        _pipeline = Device.CreatePipeline(new GpuPipeline("textures") { Vertex = Shader("textures.vert"), Fragment = Shader("textures.frag"), Color = color });
        _red = OnePixel("red", [255, 0, 0, 255]);
        _green = OnePixel("green", [0, 255, 0, 255]);
        _sampler = Device.CreateSampler("nearest", linear: false, repeat: false);
    }

    TextureHandle OnePixel(string name, byte[] pixel)
    {
        TextureHandle texture = Device.CreateTexture("lab", name, 1, 1, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        Device.UploadTexture(texture, pixel);
        return texture;
    }

    public override void Draw(GpuCommands commands, TextureHandle target, int frame)
    {
        commands.Pass("textures").Color(target, Vector4.Zero).Begin();
        commands.SetPipeline(_pipeline);
        commands.Push(new BoardParameters(Device.NumberOf(_red), Device.NumberOf(_green), Device.NumberOf(_sampler), Side));
        commands.Draw(6, Side * Side);
        commands.EndPass();
    }

    public override void Dispose()
    {
        Device.Destroy(_pipeline);
        Device.Destroy(_red);
        Device.Destroy(_green);
        Device.Destroy(_sampler);
    }
}
