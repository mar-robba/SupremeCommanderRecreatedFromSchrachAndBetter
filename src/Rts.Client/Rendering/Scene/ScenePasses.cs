using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Gpu;
using Rts.Client.ShaderData;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK5) The world on Vulkan, the half that lives as long as the device: pipelines, samplers, targets, and the order of the passes
/// (<see cref="Record"/>). What belongs to one map is a <see cref="SceneMap"/>. World colours stay display-encoded; only the last pass, the
/// composite, works in linear light.
/// </summary>
public sealed class ScenePasses : IDisposable
{
    /// <summary>The colours of the world before the composite, at every quality level.</summary>
    public const GpuFormat WorldFormat = GpuFormat.Rgba16F;
    public const GpuFormat DepthFormat = GpuFormat.Depth32;

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositeParameters
    {
        public Vector4 Lift, Gamma, Gain;
        public Vector2 Texel, Part;
        public uint Picture, Bloom, Smoothing, Mode;
        public float Exposure, BloomStrength, Sharpen, Saturation;
    }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _composite;
    private readonly SamplerHandle _smooth;
    private readonly TextureHandle _picture;
    private TextureHandle _samples, _depth;
    private int _sampleCount;

    /// <summary>In the constructor of <see cref="VulkanFrame"/>, before EndLoading: every pipeline of the scene is made here.</summary>
    public ScenePasses(GpuDevice device)
    {
        _device = device;
        _composite = device.CreatePipeline(new GpuPipeline("composite") { Vertex = VulkanFrame.Shader("present.vert"), Fragment = VulkanFrame.Shader("scene-composite.frag"), Color = VulkanFrame.TargetFormat });
        _smooth = device.CreateSampler("scene smooth", linear: true, repeat: false);
        _picture = device.CreateTarget("scene", "world", WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
    }

    /// <summary>Records every pass of the world, the last one into <see cref="VulkanFrame.Target"/>.</summary>
    public void Record(VulkanFrame frame)
    {
        var quality = PostFx.Current;
        int samples = quality is { Enabled: true, Msaa: true } ? 4 : 1;
        SampleTargets(samples);
        float scale = quality.Enabled ? quality.Scale : 1;
        var (width, height) = PostFxMath.SceneSize(frame.Width, frame.Height, scale);
        GpuCommands commands = frame.Commands;

        World(commands, width, height);
        Composite(frame, quality, width, height);
    }

    /// <summary>The targets that depend on anti-aliasing: made again only when the player changes it.</summary>
    private void SampleTargets(int samples)
    {
        if (samples == _sampleCount) return;
        FreeSampleTargets();
        if (samples > 1) _samples = _device.CreateTarget("scene", "samples", WorldFormat, GpuTextureUse.ColorTarget, samples);
        _depth = _device.CreateTarget("scene", "depth", DepthFormat, GpuTextureUse.DepthTarget, samples);
        _sampleCount = samples;
    }

    private void FreeSampleTargets()
    {
        if (_sampleCount == 0) return;
        if (_sampleCount > 1) _device.Destroy(_samples);
        _device.Destroy(_depth);
        _sampleCount = 0;
    }

    /// <summary>What is solid first, then the sky where nothing covers it, then what is blended over both (VK6): there this pass can end and
    /// begin again.</summary>
    private void World(GpuCommands commands, int width, int height)
    {
        var sky = new Vector4(Atmosphere.FogColor, 1);
        GpuPass pass = commands.Pass("world");
        pass = _sampleCount > 1 ? pass.Color(_samples, sky, resolve: _picture) : pass.Color(_picture, sky);
        pass.Depth(_depth).Begin();
        commands.Area(width, height);
        commands.EndPass();
    }

    /// <summary>To the screen: anti-aliasing by eye or a sharp enlargement, exposure, bloom, tone map, grading, a grain against bands.</summary>
    private void Composite(VulkanFrame frame, in PostFxMath.Switches quality, int width, int height)
    {
        GpuCommands commands = frame.Commands;
        bool scaled = width != frame.Width || height != frame.Height, smoothed = _sampleCount == 1 && (quality.Fxaa || !quality.Enabled);
        var grade = quality.Grading || !quality.Enabled ? PostFxMath.GradeFor(Atmosphere.Biome) : PostFxMath.GradeFor(Rts.Sim.Map.Biome.Temperate);
        commands.Pass("composite").Color(frame.Target, frame.Background()).Reads(_picture).Begin();
        commands.SetPipeline(_composite);
        commands.Push(new CompositeParameters
        {
            Lift = new Vector4(grade.Lift, 0), Gamma = new Vector4(Vector3.One / grade.Gamma, 0), Gain = new Vector4(grade.Gain, 0),
            Texel = new Vector2(1f / frame.Width, 1f / frame.Height), Part = new Vector2((float)width / frame.Width, (float)height / frame.Height),
            Picture = commands.NumberOf(_picture), Smoothing = _device.NumberOf(_smooth), Mode = scaled ? 2u : smoothed ? 1u : 0,
            Exposure = PostFxMath.GradeFor(Atmosphere.Biome).Exposure, Sharpen = quality.Sharpen, Saturation = grade.Saturation,
        });
        commands.Draw(3);
        commands.EndPass();
    }

    public void Dispose()
    {
        FreeSampleTargets();
        _device.Destroy(_picture);
        _device.Destroy(_smooth);
        _device.Destroy(_composite);
    }
}
