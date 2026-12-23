using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Platform;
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
    /// <summary>The colours of the world before the composite, at every quality level. Rgba16F cost 0.5 ms more at 1080p with 4 samples; what
    /// this one lacks in steps, world.glsl hides in a grain.</summary>
    public const GpuFormat WorldFormat = GpuFormat.R11G11B10F;
    public const GpuFormat DepthFormat = GpuFormat.Depth32;

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositeParameters
    {
        public Vector4 Lift, Gamma, Gain;
        public Vector2 Texel, Part;
        public uint Picture, Bloom, Smoothing, Mode;
        public float Exposure, BloomStrength, Sharpen, Saturation;
    }

    /// <summary>What changes at each frame, in one buffer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameBlock { public View View; public Sun Sun; public Fog Fog; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GroundParameters { public ulong View, Sun, Fog, Ground, Corners, Pieces; public uint ShadowMap, ShadowSampler; }

    private readonly GpuDevice _device;
    private readonly BufferHandle _frame;
    private readonly PipelineHandle _ground, _ground4;
    private readonly SamplerHandle _repeating;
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
        (_ground, _ground4) = (Ground(1), Ground(4));
        _frame = device.CreateBuffer("scene", "frame", Unsafe.SizeOf<FrameBlock>());
        _repeating = device.CreateSampler("scene layers", linear: true, repeat: true, anisotropy: 8);
        _smooth = device.CreateSampler("scene smooth", linear: true, repeat: false);
        _picture = device.CreateTarget("scene", "world", WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
    }

    private PipelineHandle Ground(int samples) => _device.CreatePipeline(new GpuPipeline("ground " + samples)
        { Vertex = VulkanFrame.Shader("ground.vert"), Fragment = VulkanFrame.Shader("ground.frag"), Color = WorldFormat, Depth = true, Samples = samples });

    /// <summary>The half that belongs to a map; the session frees it.</summary>
    public SceneMap Load(Rts.Sim.Map.Terrain terrain, Rts.Sim.Map.Biome biome) => new(_device, terrain, biome, _smooth, _repeating);

    /// <summary>Records every pass of the world, the last one into <see cref="VulkanFrame.Target"/>.</summary>
    public void Record(VulkanFrame frame, SceneMap map, in Camera3 camera, float near, float part)
    {
        TerrainRenderer.ApplyBiome(map.Biome);
        map.Update(FrameView.Current);
        _device.Upload<FrameBlock>(_frame, 0, [new FrameBlock
        {
            View = View.Of(camera.Target, camera.Position - camera.Target, camera.Up, camera.FovY * MathF.PI / 180, (float)frame.Width / frame.Height, near, part),
            Sun = new Sun { Direction = new Vector4(Atmosphere.SunDir, 0), Color = new Vector4(Atmosphere.SunColor, 0), Sky = SkyBands.Hemisphere(Atmosphere.SkyAmbient, Atmosphere.GroundAmbient) },
            Fog = new Fog { HazeColor = Atmosphere.FogColor, HazeFrom = Atmosphere.FogRange.X, HazeTo = Atmosphere.FogRange.Y },
        }]);
        var quality = PostFx.Current;
        int samples = quality is { Enabled: true, Msaa: true } ? 4 : 1;
        SampleTargets(samples);
        float scale = quality.Enabled ? quality.Scale : 1;
        var (width, height) = PostFxMath.SceneSize(frame.Width, frame.Height, scale);
        GpuCommands commands = frame.Commands;

        World(commands, map, width, height);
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
    private void World(GpuCommands commands, SceneMap map, int width, int height)
    {
        var sky = new Vector4(Atmosphere.FogColor, 1);
        GpuPass pass = commands.Pass("world");
        pass = _sampleCount > 1 ? pass.Color(_samples, sky, resolve: _picture) : pass.Color(_picture, sky);
        map.Declare(pass.Depth(_depth).Reads(_frame)).Begin();
        commands.Area(width, height);
        ulong block = commands.AddressOf(_frame);
        var (ground, corners, pieces) = map.Addresses(commands);
        commands.SetPipeline(_sampleCount > 1 ? _ground4 : _ground);
        commands.Push(new GroundParameters
        {
            View = block, Sun = block + (ulong)Unsafe.SizeOf<View>(), Fog = block + (ulong)(Unsafe.SizeOf<View>() + Unsafe.SizeOf<Sun>()),
            Ground = ground, Corners = corners, Pieces = pieces,
        });
        map.DrawGround(commands);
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
        _device.Destroy(_frame);
        foreach (SamplerHandle sampler in (SamplerHandle[])[_smooth, _repeating]) _device.Destroy(sampler);
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_composite, _ground, _ground4]) _device.Destroy(pipeline);
    }
}
