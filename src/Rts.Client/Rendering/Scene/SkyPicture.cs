using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK6) The upper half of the sky by direction, small and without the sun's disc, for what mirrors it (<c>SkyPlace</c> of sky.glsl). Drawn in the frames
/// in which something does (<see cref="ScenePasses.Record"/>), all of it as seen from one place: the ground the camera looks at.
/// </summary>
public sealed class SkyPicture : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SkyPictureParameters { public ulong Sun, Sky; public Vector2 From; public float Texel; }

    private const int Side = 128;

    private readonly GpuDevice _device;
    private readonly PipelineHandle _pipeline;
    public readonly TextureHandle Texture;

    public SkyPicture(GpuDevice device)
    {
        _device = device;
        Texture = device.CreateTexture("scene", "sky by direction", Side, Side, ScenePasses.WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        _pipeline = device.CreatePipeline(new GpuPipeline("sky by direction") { Vertex = VulkanFrame.Shader("present.vert"), Fragment = VulkanFrame.Shader("sky-picture.frag"), Color = ScenePasses.WorldFormat });
    }

    /// <summary>The whole of it, in a pass into <see cref="Texture"/> that reads the frame's sun and sky.</summary>
    public void Draw(GpuCommands commands, ulong sun, ulong sky, Vector2 from)
    {
        commands.SetPipeline(_pipeline);
        commands.Push(new SkyPictureParameters { Sun = sun, Sky = sky, From = from, Texel = 1f / Side });
        commands.Draw(3);
    }

    public void Dispose()
    {
        _device.Destroy(_pipeline);
        _device.Destroy(Texture);
    }
}
