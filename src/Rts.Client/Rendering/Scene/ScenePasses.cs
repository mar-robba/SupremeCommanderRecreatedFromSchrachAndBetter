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

    /// <summary>scene-bloom.frag.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BloomParameters { public Vector2 Part; public uint Source, Smoothing, Same, Way; public float Exposure, Threshold; }

    /// <summary>What changes at each frame, in one buffer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameBlock { public View View; public Sun Sun; public Fog Fog; public Sky Sky; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GroundParameters { public ulong View, Sun, Fog, Sky, Lights, Ground, Corners, Pieces; public uint ShadowMap, ShadowSampler; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DepositParameters { public ulong View, Fog, Ground, Corners, Deposits; public float PixelAtOne; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SkyParameters { public ulong View, Sun, Sky; }

    private const int DepositVertices = 6 * 6 * 6; // deposits.vert: 6 x 6 cells

    private readonly GpuDevice _device;
    private readonly BufferHandle _frame, _lights;
    private readonly ShaderData.Lights[] _lightBlock = new ShaderData.Lights[1];
    private readonly PipelineHandle _ground, _ground4, _deposits, _deposits4, _sky, _sky4;
    private readonly TextureHandle _noise;
    private readonly SamplerHandle _repeating;
    private readonly PipelineHandle _composite, _bloom;
    /// <summary>Halves of halves of the picture; the way up has targets of its own, so nothing is added by blending.</summary>
    private readonly TextureHandle[] _down = new TextureHandle[PostFxMath.BloomMips], _up = new TextureHandle[PostFxMath.BloomMips - 1];
    private readonly SamplerHandle _smooth;
    private readonly TextureHandle _picture;
    private TextureHandle _samples, _depth;
    private int _sampleCount;

    /// <summary>Texels of the sun's shadow map on a side.</summary>
    public const int ShadowSide = 2048;
    private readonly TextureHandle _shadowMap;
    private readonly SamplerHandle _comparing;
    private readonly ShadowBoxes? _boxes;
    private readonly WorldShapes _shapes;
    private readonly UnitPipelines _unitPipelines;

    /// <summary>In the constructor of <see cref="VulkanFrame"/>, before EndLoading: every pipeline of the scene is made here.</summary>
    public ScenePasses(GpuDevice device)
    {
        _device = device;
        _composite = device.CreatePipeline(new GpuPipeline("composite") { Vertex = VulkanFrame.Shader("present.vert"), Fragment = VulkanFrame.Shader("scene-composite.frag"), Color = VulkanFrame.TargetFormat });
        _bloom = device.CreatePipeline(new GpuPipeline("bloom") { Vertex = VulkanFrame.Shader("present.vert"), Fragment = VulkanFrame.Shader("scene-bloom.frag"), Color = WorldFormat });
        (_ground, _ground4, _deposits, _deposits4, _sky, _sky4) = (Solid("ground", 1), Solid("ground", 4), Solid("deposits", 1), Solid("deposits", 4), Sky(1), Sky(4));
        _noise = device.CreateTexture("scene", "noise", WaterSkyMath.NoiseSize, WaterSkyMath.NoiseSize, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        device.UploadTexture(_noise, WaterSkyMath.NoiseLattice());
        _frame = device.CreateBuffer("scene", "frame", Unsafe.SizeOf<FrameBlock>());
        _lights = device.CreateBuffer("scene", "lights", Unsafe.SizeOf<ShaderData.Lights>());
        _repeating = device.CreateSampler("scene layers", linear: true, repeat: true, anisotropy: 8);
        _smooth = device.CreateSampler("scene smooth", linear: true, repeat: false);
        _picture = device.CreateTarget("scene", "world", WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        for (int i = 0; i < _down.Length; i++) _down[i] = Level("bloom down", i);
        for (int i = 0; i < _up.Length; i++) _up[i] = Level("bloom up", i);
        _shadowMap = device.CreateTexture("scene", "sun shadow", ShadowSide, ShadowSide, DepthFormat, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        _comparing = device.CreateSampler("scene shadow", linear: true, repeat: false, compare: true);
        if (ShadowBoxes.On) _boxes = new ShadowBoxes(device);
        _shapes = new WorldShapes(device);
        _unitPipelines = new UnitPipelines(device, WorldFormat);
    }

    private TextureHandle Level(string name, int level) =>
        _device.CreateTarget("scene", $"{name} {level}", WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled, divisor: 2 << level);

    private PipelineHandle Solid(string shaders, int samples) => _device.CreatePipeline(new GpuPipeline(shaders + " " + samples)
        { Vertex = VulkanFrame.Shader(shaders + ".vert"), Fragment = VulkanFrame.Shader(shaders + ".frag"), Color = WorldFormat, Depth = true, Samples = samples });

    private PipelineHandle Sky(int samples) => _device.CreatePipeline(new GpuPipeline("sky " + samples)
        { Vertex = VulkanFrame.Shader("sky.vert"), Fragment = VulkanFrame.Shader("sky.frag"), Color = WorldFormat, Depth = true, DepthKept = true, Samples = samples });

    /// <summary>The half that belongs to a map; the session frees it. The menus' map shows no deposits.</summary>
    public SceneMap Load(Rts.Sim.Map.Terrain terrain, Rts.Sim.Map.Biome biome, bool deposits = true)
    {
        _boxes?.Place(terrain);
        Lights.Clear();
        return new SceneMap(_device, terrain, biome, _smooth, _repeating, deposits);
    }

    /// <summary>The units of a game, with the models of its factions; the session frees it.</summary>
    public UnitPass LoadUnits(Rts.Sim.Data.BlueprintDb blueprints, Rts.Sim.Map.Terrain terrain, IReadOnlyCollection<string> factions)
    {
        var units = new UnitPass(_device, _unitPipelines, blueprints, terrain);
        units.Pool.Fill(MeshPool.Of(blueprints, factions));
        return units;
    }

    /// <summary>Records every pass of the world, the last one into <see cref="VulkanFrame.Target"/>. What <see cref="Draw3D"/> draws comes before this call.</summary>
    /// <param name="units">Brought to this tick (<see cref="UnitPass.Update"/>); null: none are drawn.</param>
    public void Record(VulkanFrame frame, SceneMap map, in Camera3 camera, float near, float part, UnitPass? units = null)
    {
        ShadowMap.Frame++; // the number of the frame, for the clouds' clock and the lights
        TerrainRenderer.ApplyBiome(map.Biome);
        map.Update(FrameView.Current);
        (Lights.Terrain, Lights.MapSize) = (map.Terrain, new Vector2(map.Terrain.Width, map.Terrain.Height));
        if (Lights.Fill(ref _lightBlock[0])) _device.Upload<ShaderData.Lights>(_lights, 0, _lightBlock);
        else _device.Upload<Vector4>(_lights, 0, [Vector4.Zero]);
        bool shadows = ShadowMap.Enabled && (units != null || _boxes != null && ShadowBoxes.Cast); // without a caster there is nothing to draw or to read
        Vector3 offset = camera.Position - camera.Target;
        var (middle, half) = SunShadowFit.LitSquare(FrameView.Current, camera.Target, offset.Length());
        var haze = new Fog { HazeColor = Atmosphere.FogColor, HazeFrom = Atmosphere.FogRange.X, HazeTo = Atmosphere.FogRange.Y, Smoothing = _device.NumberOf(_smooth) };
        FogRenderer.Fill(ref haze);
        View view = View.Of(camera.Target, offset, camera.Up, camera.FovY * MathF.PI / 180, (float)frame.Width / frame.Height, near, part);
        Matrix4x4 toShadow = SunShadowFit.ToShadow(camera.Target, offset, middle, half, Atmosphere.SunDir, ShadowSide);
        _device.Upload<FrameBlock>(_frame, 0, [new FrameBlock
        {
            View = view,
            Sun = new Sun
            {
                ToShadow = toShadow,
                Direction = new Vector4(Atmosphere.SunDir, 2 * half / ShadowSide), Color = new Vector4(Atmosphere.SunColor, 1 / SunShadowFit.Range),
                Sky = map.SkyLight,
            },
            Fog = haze, Sky = SceneSky.Of(map.Biome, map.WaterLevel, _device.NumberOf(_noise), _device.NumberOf(_repeating)),
        }]);
        _shapes.Upload(frame.Solid.Shapes);
        var quality = PostFx.Current;
        int samples = quality is { Enabled: true, Msaa: true } ? 4 : 1;
        SampleTargets(samples);
        float scale = quality.Enabled ? quality.Scale : 1;
        var (width, height) = PostFxMath.SceneSize(frame.Width, frame.Height, scale);
        GpuCommands commands = frame.Commands;

        units?.Choose(view, shadows ? toShadow : null, height);
        if (shadows) SunShadow(commands, units);
        World(commands, map, units, width, height, shadows);
        bool glow = quality is { Enabled: true, Bloom: true };
        if (glow) Bloom(frame, width, height);
        Composite(frame, quality, width, height, glow);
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

    /// <summary>What stands between the sun and the ground, as the sun sees it: depth alone, the nearer to the sun wins.</summary>
    private void SunShadow(GpuCommands commands, UnitPass? units)
    {
        GpuPass pass = commands.Pass("sun shadow").Depth(_shadowMap).Reads(_frame);
        _boxes?.Declare(pass);
        units?.Declare(pass, fromSun: true);
        pass.Begin();
        var (view, sun, fog, _) = Blocks(commands);
        if (ShadowBoxes.Cast) _boxes?.Draw(commands, view, sun, fog, fromSun: true, samples: 1, default);
        // Who casts beside the units comes here (VK7's trees): a vertex shader alone, Depth = true, no colour, 1 sample, and never a target of this frame read.
        units?.Draw(commands, new(view, sun, fog), fromSun: true, samples: 1, default, Atmosphere.Time);
        commands.EndPass();
    }

    /// <summary>The parts of the frame's block, in a pass that declared it.</summary>
    private (ulong View, ulong Sun, ulong Fog, ulong Sky) Blocks(GpuCommands commands)
    {
        ulong view = commands.AddressOf(_frame), sun = view + (ulong)Unsafe.SizeOf<View>(), fog = sun + (ulong)Unsafe.SizeOf<Sun>();
        return (view, sun, fog, fog + (ulong)Unsafe.SizeOf<Fog>());
    }

    /// <summary>What is solid first, then the sky where nothing covers it, then what is blended over both (VK6): there this pass can end and
    /// begin again. <see cref="Overlays"/> stays the last.</summary>
    private void World(GpuCommands commands, SceneMap map, UnitPass? units, int width, int height, bool shadows)
    {
        GpuPass pass = commands.Pass("world");
        pass = _sampleCount > 1 ? pass.Color(_samples, Vector4.Zero, resolve: _picture) : pass.Color(_picture, Vector4.Zero);
        if (shadows) pass.Reads(_shadowMap);
        _boxes?.Declare(pass);
        units?.Declare(pass, fromSun: false);
        _shapes.Declare(pass);
        map.Declare(pass.Depth(_depth).Reads(_frame).Reads(_lights)).Begin();
        commands.Area(width, height);
        var (view, sun, fog, sky) = Blocks(commands);
        (uint Map, uint Sampler) shadow = shadows ? (commands.NumberOf(_shadowMap), _device.NumberOf(_comparing)) : default;
        var (ground, corners, pieces) = map.Addresses(commands);
        commands.SetPipeline(_sampleCount > 1 ? _ground4 : _ground);
        commands.Push(new GroundParameters
        {
            View = view, Sun = sun, Fog = fog, Sky = sky, Lights = commands.AddressOf(_lights), Ground = ground, Corners = corners, Pieces = pieces, ShadowMap = shadow.Map, ShadowSampler = shadow.Sampler,
        });
        map.DrawGround(commands);
        if (map.DepositCount > 0)
        {
            commands.SetPipeline(_sampleCount > 1 ? _deposits4 : _deposits);
            commands.Push(new DepositParameters
            {
                View = view, Fog = fog, Ground = ground, Corners = corners, Deposits = map.Deposits(commands), PixelAtOne = 2 / (FrameView.Current.ScreenH * FrameView.Current.Proj.M22),
            });
            commands.Draw(DepositVertices, map.DepositCount);
        }
        _boxes?.Draw(commands, view, sun, fog, fromSun: false, _sampleCount, shadow);
        units?.Draw(commands, new(view, sun, fog), fromSun: false, _sampleCount, shadow, Atmosphere.Time);
        commands.SetPipeline(_sampleCount > 1 ? _sky4 : _sky);
        commands.Push(new SkyParameters { View = view, Sun = sun, Sky = sky });
        commands.Draw(3);
        // WATER AND EFFECTS (VK6) come here.
        Overlays(commands, view, width, height);
        commands.EndPass();
    }

    /// <summary>What <see cref="Draw3D"/> collected: rings, markers, routes, ghosts. Last in the world, so that no water or smoke covers what the
    /// player must read; the pass must have declared it (<see cref="WorldShapes.Declare"/>).</summary>
    private void Overlays(GpuCommands commands, ulong view, int width, int height) => _shapes.Draw(commands, view, width, height, _sampleCount);

    /// <summary>The glow of what is brighter than 1, ready in <c>_up[0]</c> at half the size: down through the levels, and up again.</summary>
    private void Bloom(VulkanFrame frame, int width, int height)
    {
        Span<(int W, int H)> drawn = stackalloc (int, int)[_down.Length];
        PostFxMath.BloomMipSizes(width, height, drawn);
        float exposure = PostFxMath.GradeFor(Atmosphere.Biome).Exposure;
        // The part of level i (-1 = the world) that holds this frame.
        Vector2 Part(int i, Span<(int W, int H)> drawn) => i < 0 ? new((float)width / frame.Width, (float)height / frame.Height)
            : new((float)drawn[i].W / Divided(frame.Width, 2 << i), (float)drawn[i].H / Divided(frame.Height, 2 << i));

        for (int i = 0; i < _down.Length; i++) Step(_down[i], drawn[i], i == 0 ? _picture : _down[i - 1], Part(i - 1, drawn), null);
        for (int i = _up.Length - 1; i >= 0; i--) Step(_up[i], drawn[i], i == _up.Length - 1 ? _down[i + 1] : _up[i + 1], Part(i + 1, drawn), _down[i]);

        void Step(TextureHandle to, (int W, int H) size, TextureHandle from, Vector2 part, TextureHandle? same)
        {
            GpuCommands commands = frame.Commands;
            GpuPass pass = commands.Pass("bloom").Color(to, Vector4.Zero).Reads(from);
            if (same is { } level) pass.Reads(level);
            pass.Begin();
            commands.Area(size.W, size.H);
            commands.SetPipeline(_bloom);
            commands.Push(new BloomParameters
            {
                Part = part, Source = commands.NumberOf(from), Smoothing = _device.NumberOf(_smooth), Same = same is { } other ? commands.NumberOf(other) : 0,
                Way = same != null ? 2u : from.Equals(_picture) ? 0u : 1, Exposure = exposure, Threshold = PostFx.BloomThreshold,
            });
            commands.Draw(3);
            commands.EndPass();
        }
    }

    private static int Divided(int size, int divisor) => (size + divisor - 1) / divisor;

    /// <summary>To the screen: anti-aliasing by eye or a sharp enlargement, exposure, bloom, tone map, grading, a grain against bands.</summary>
    private void Composite(VulkanFrame frame, in PostFxMath.Switches quality, int width, int height, bool glow)
    {
        GpuCommands commands = frame.Commands;
        bool scaled = width != frame.Width || height != frame.Height, smoothed = _sampleCount == 1 && (quality.Fxaa || !quality.Enabled);
        var grade = quality.Grading || !quality.Enabled ? PostFxMath.GradeFor(Atmosphere.Biome) : PostFxMath.GradeFor(Rts.Sim.Map.Biome.Temperate);
        GpuPass pass = commands.Pass("composite").Color(frame.Target, frame.Background()).Reads(_picture);
        if (glow) pass.Reads(_up[0]);
        pass.Begin();
        commands.SetPipeline(_composite);
        commands.Push(new CompositeParameters
        {
            Lift = new Vector4(grade.Lift, 0), Gamma = new Vector4(Vector3.One / grade.Gamma, 0), Gain = new Vector4(grade.Gain, 0),
            Texel = new Vector2(1f / frame.Width, 1f / frame.Height), Part = new Vector2((float)width / frame.Width, (float)height / frame.Height),
            Picture = commands.NumberOf(_picture), Bloom = glow ? commands.NumberOf(_up[0]) : 0, BloomStrength = PostFx.BloomStrength, Smoothing = _device.NumberOf(_smooth), Mode = scaled ? 2u : smoothed ? 1u : 0,
            Exposure = PostFxMath.GradeFor(Atmosphere.Biome).Exposure, Sharpen = quality.Sharpen, Saturation = grade.Saturation,
        });
        commands.Draw(3);
        commands.EndPass();
    }

    public void Dispose()
    {
        FreeSampleTargets();
        _boxes?.Dispose();
        _shapes.Dispose();
        _unitPipelines.Dispose();
        _device.Destroy(_shadowMap);
        _device.Destroy(_noise);
        _device.Destroy(_picture);
        foreach (TextureHandle level in (TextureHandle[])[.. _down, .. _up]) _device.Destroy(level);
        _device.Destroy(_frame);
        _device.Destroy(_lights);
        foreach (SamplerHandle sampler in (SamplerHandle[])[_smooth, _repeating, _comparing]) _device.Destroy(sampler);
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_composite, _bloom, _ground, _ground4, _deposits, _deposits4, _sky, _sky4]) _device.Destroy(pipeline);
    }
}
