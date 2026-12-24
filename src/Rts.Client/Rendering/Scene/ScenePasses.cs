using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Platform;
using Rts.Gpu;
using Rts.Client.Rendering.Scene;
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
    public struct FrameBlock { public View View; public Sun Sun; public Fog Fog; public Sky Sky; }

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
    /// <summary>The depth of what is solid, one sample: what is blended is hidden by it, and may read it (soft edges, how deep the water is).</summary>
    private readonly TextureHandle _solidDepth;
    /// <summary>Four samples, only with anti-aliasing: they live inside the pass "world".</summary>
    private TextureHandle _samples, _depth;
    private int _sampleCount;

    /// <summary>Texels of the sun's shadow map on a side.</summary>
    public const int ShadowSide = 2048;
    private readonly TextureHandle _shadowMap;
    private readonly SamplerHandle _comparing;
    private readonly WorldShapes _shapes;
    private readonly UnitPipelines _unitPipelines;
    private UnitSkins? _skins; // from the first game on
    private readonly WaterPasses _water;
    private readonly SkyPicture _skyPicture;
    private readonly PropPass _props;
    private readonly WreckPass _wrecks;
    /// <summary>(VK6) Takes the effects of the frame before <see cref="Record"/>.</summary>
    public EffectsDraw EffectsDraw { get; }
    /// <summary>(VK6) Takes the domes of the frame before <see cref="Record"/>.</summary>
    public ShieldsDraw ShieldsDraw { get; }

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
        _solidDepth = device.CreateTarget("scene", "solid depth", DepthFormat, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        for (int i = 0; i < _down.Length; i++) _down[i] = Level("bloom down", i);
        for (int i = 0; i < _up.Length; i++) _up[i] = Level("bloom up", i);
        _shadowMap = device.CreateTexture("scene", "sun shadow", ShadowSide, ShadowSide, DepthFormat, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        _comparing = device.CreateSampler("scene shadow", linear: true, repeat: false, compare: true);
        _shapes = new WorldShapes(device);
        _unitPipelines = new UnitPipelines(device, WorldFormat);
        _marks = UnitMarks.Pipeline(device);
        _water = new WaterPasses(device);
        _skyPicture = new SkyPicture(device);
        _props = new PropPass(device);
        _wrecks = new WreckPass(device);
        EffectsDraw = new EffectsDraw(device);
        ShieldsDraw = new ShieldsDraw(device);
    }

    private TextureHandle Level(string name, int level) =>
        _device.CreateTarget("scene", $"{name} {level}", WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled, divisor: 2 << level);

    private PipelineHandle Solid(string shaders, int samples) => _device.CreatePipeline(new GpuPipeline(shaders + " " + samples)
        { Vertex = VulkanFrame.Shader(shaders + ".vert"), Fragment = VulkanFrame.Shader(shaders + ".frag"), Color = WorldFormat, Depth = true, Samples = samples });

    private PipelineHandle Sky(int samples) => _device.CreatePipeline(new GpuPipeline("sky " + samples)
        { Vertex = VulkanFrame.Shader("sky.vert"), Fragment = VulkanFrame.Shader("sky.frag"), Color = WorldFormat, Depth = true, DepthKept = true, Samples = samples });

    /// <summary>The half that belongs to a map; the session frees it. The menus' map shows no deposits, no trees and no rocks.</summary>
    public SceneMap Load(Rts.Sim.Map.Terrain terrain, Rts.Sim.Map.Biome biome, bool deposits = true)
    {
        Lights.Clear();
        return new SceneMap(_device, terrain, biome, _smooth, _repeating, deposits) { Props = deposits ? new SceneProps(_device, terrain, biome) : null };
    }

    private readonly PipelineHandle _marks;

    /// <summary>(R6) Icons, ticks and dots of a game; the session frees them.</summary>
    public UnitMarks LoadMarks(Rts.Sim.Data.BlueprintDb blueprints, UnitTable poses) => new(_device, _marks, _frame, poses, blueprints);

    /// <summary>The units of a game, with the models of its factions; the session frees it.</summary>
    /// <param name="extra">Of <see cref="MeshPool"/>.</param>
    public UnitPass LoadUnits(Rts.Sim.Data.BlueprintDb blueprints, Rts.Sim.Map.Terrain terrain, IReadOnlyCollection<string> factions, Rts.Sim.Data.UnitBlueprint[]? extra = null)
    {
        var units = new UnitPass(_device, _unitPipelines, blueprints, terrain, _skins ??= new UnitSkins(_device), extra);
        units.Pool.Fill(MeshPool.Of(blueprints, factions).Append(units.Pool.Drone).Concat(Enumerable.Range(units.Pool.FirstExtra, extra?.Length ?? 0)));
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
        bool shadows = ShadowMap.Enabled && units != null; // without a caster there is nothing to draw or to read
        Vector3 offset = camera.Position - camera.Target;
        var (middle, half) = SunShadowFit.LitSquare(FrameView.Current, camera.Target, offset.Length());
        var haze = new Fog { HazeColor = Atmosphere.FogColor, HazeFrom = Atmosphere.FogRange.X, HazeTo = Atmosphere.FogRange.Y, Smoothing = _device.NumberOf(_smooth) };
        FogRenderer.Fill(ref haze);
        View view = View.Of(camera.Target, offset, camera.Up, camera.FovY * MathF.PI / 180, (float)frame.Width / frame.Height, near, part);
        var sun = new Sun
        {
            ToShadow = SunShadowFit.ToShadow(camera.Target, offset, middle, half, Atmosphere.SunDir, ShadowSide),
            Direction = new Vector4(Atmosphere.SunDir, 2 * half / ShadowSide), Color = new Vector4(Atmosphere.SunColor, 1 / SunShadowFit.Range),
            Sky = map.SkyLight,
        };
        _device.Upload<FrameBlock>(_frame, 0, [new FrameBlock
        {
            View = view, Sun = sun,
            Fog = haze, Sky = SceneSky.Of(map.Biome, map.WaterLevel, _device.NumberOf(_noise), _device.NumberOf(_repeating)),
        }]);
        _shapes.Upload(frame.Solid.Shapes);
        var quality = PostFx.Current;
        int samples = quality is { Enabled: true, Msaa: true } ? 4 : 1;
        SampleTargets(samples);
        float scale = quality.Enabled ? quality.Scale : 1;
        var (width, height) = PostFxMath.SceneSize(frame.Width, frame.Height, scale);
        GpuCommands commands = frame.Commands;

        if (units != null) units.Shown = UnitRenderer.UnitMeshFade(Atmosphere.CameraDistance);
        units?.Choose(view, shadows ? sun : null, height);
        map.Wrecks?.Choose(view, shadows ? sun : null, height);
        if (shadows) SunShadow(commands, map, units);
        if (map.Water is { } wet) _water.Wakes(commands, wet);
        _water.Look(map.Water, FrameView.Current);
        World(commands, map, units, width, height, shadows);
        if (_water.Mirrors) MirroredSky(commands, new Vector2(camera.Target.X, camera.Target.Z));
        _water.Copy(commands, _picture, _smooth, width, height);
        _water.Mirror(commands, _picture, _solidDepth, _smooth, _frame, width, height);
        Blended(commands, map, units, width, height);
        bool glow = quality is { Enabled: true, Bloom: true };
        if (glow) Bloom(frame, width, height);
        Composite(frame, quality, width, height, glow);
    }

    /// <summary>The targets that depend on anti-aliasing: made again only when the player changes it.</summary>
    private void SampleTargets(int samples)
    {
        if (samples == _sampleCount) return;
        FreeSampleTargets();
        if (samples > 1)
        {
            _samples = _device.CreateTarget("scene", "samples", WorldFormat, GpuTextureUse.ColorTarget, samples);
            _depth = _device.CreateTarget("scene", "depth", DepthFormat, GpuTextureUse.DepthTarget, samples);
        }
        _sampleCount = samples;
    }

    private void FreeSampleTargets()
    {
        if (_sampleCount > 1)
        {
            _device.Destroy(_samples);
            _device.Destroy(_depth);
        }
        _sampleCount = 0;
    }

    /// <summary>What stands between the sun and the ground, as the sun sees it: depth alone, the nearer to the sun wins.</summary>
    private void SunShadow(GpuCommands commands, SceneMap map, UnitPass? units)
    {
        GpuPass pass = commands.Pass("sun shadow").Depth(_shadowMap).Reads(_frame);
        units?.Declare(pass, fromSun: true);
        map.Wrecks?.Declare(pass, fromSun: true);
        pass.Begin();
        // Who casts beside the units comes here (VK7's trees): a vertex shader alone, Depth = true, no colour, 1 sample, and never a target of this frame read.
        units?.Draw(commands, new(commands.AddressOf(_frame), 0), fromSun: true, samples: 1, default, Atmosphere.Time);
        _wrecks.Draw(commands, map.Wrecks, Blocks(commands), 0, fromSun: true, default, samples: 1);
        commands.EndPass();
    }

    /// <summary>The parts of the frame's block, in a pass that declared it.</summary>
    private (ulong View, ulong Sun, ulong Fog, ulong Sky) Blocks(GpuCommands commands)
    {
        ulong view = commands.AddressOf(_frame), sun = view + (ulong)Unsafe.SizeOf<View>(), fog = sun + (ulong)Unsafe.SizeOf<Sun>();
        return (view, sun, fog, fog + (ulong)Unsafe.SizeOf<Fog>());
    }

    /// <summary>What is solid, then the sky where nothing covers it. Color and depth leave with one sample a pixel, and the four end here.</summary>
    private void World(GpuCommands commands, SceneMap map, UnitPass? units, int width, int height, bool shadows)
    {
        GpuPass pass = commands.Pass("world");
        pass = _sampleCount > 1 ? pass.Color(_samples, Vector4.Zero, resolve: _picture).Depth(_depth, resolve: _solidDepth) : pass.Color(_picture, Vector4.Zero).Depth(_solidDepth);
        if (shadows) pass.Reads(_shadowMap);
        units?.Declare(pass, fromSun: false);
        map.Props?.Declare(pass);
        map.Wrecks?.Declare(pass, fromSun: false);
        map.Declare(pass.Reads(_frame).Reads(_lights)).Begin();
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
        units?.Draw(commands, new(view, commands.AddressOf(_lights)), fromSun: false, _sampleCount, shadow, Atmosphere.Time);
        _props.Draw(commands, map.Props, (view, sun, fog, sky), commands.AddressOf(_lights), shadow, _sampleCount);
        _wrecks.Draw(commands, map.Wrecks, (view, sun, fog, sky), commands.AddressOf(_lights), fromSun: false, shadow, _sampleCount);
        commands.SetPipeline(_sampleCount > 1 ? _sky4 : _sky);
        commands.Push(new SkyParameters { View = view, Sun = sun, Sky = sky });
        commands.Draw(3);
        commands.EndPass();
    }

    /// <summary>
    /// (VK6) Over the finished world, in this order: water, what lies under it, holograms and the cloaked (<see cref="UnitPass.DrawOver"/>), effects, shields, and last the overlays. One sample: a shader makes
    /// its own edges soft. <see cref="_solidDepth"/> hides what is behind it, nothing writes into it, and a shader finds the solid thing behind its
    /// pixel there: <c>texelFetch</c> at gl_FragCoord, then <c>AheadOf</c> of view.glsl. Pipelines: <c>Depth, DepthKept</c>,
    /// <see cref="GpuBlend.Premultiplied"/>, 1 sample; they write color and alpha as they are, never <c>ToWorld</c>. A part that needs a pass of its own
    /// ends this one and begins another of the same name.
    /// </summary>
    private void Blended(GpuCommands commands, SceneMap map, UnitPass? units, int width, int height)
    {
        GpuPass pass = commands.Pass("blended").Color(_picture, clear: null).Behind(_solidDepth).Reads(_frame).Reads(_lights);
        DeclareWater(map.Declare(pass), map);
        DeclareEffects(pass);
        units?.DeclareOver(pass);
        _shapes.Declare(pass).Begin();
        commands.Area(width, height);
        ulong view = Blocks(commands).View;
        Water(commands, map, width, height);
        units?.DrawOver(commands, new(view, commands.AddressOf(_lights)), Atmosphere.Time);
        Effects(commands, map, width, height);
        _shapes.Draw(commands, view, width, height); // what Draw3D collected: no water or smoke covers what the player must read
        commands.EndPass();
    }

    /// <summary>(VK6 a) The sky for what mirrors it: the water today.</summary>
    private void MirroredSky(GpuCommands commands, Vector2 from)
    {
        commands.Pass("sky by direction").Color(_skyPicture.Texture, Vector4.Zero).Reads(_frame).Begin();
        var (_, sun, _, sky) = Blocks(commands);
        _skyPicture.Draw(commands, sun, sky, from);
        commands.EndPass();
    }

    /// <summary>(VK6 a) What <see cref="Water"/> reads beside the map, the frame, the lights and <see cref="_solidDepth"/>.</summary>
    private void DeclareWater(GpuPass pass, SceneMap map)
    {
        _water.Declare(pass);
        if (_water.Mirrors) pass.Reads(_skyPicture.Texture);
    }

    /// <summary>(VK6 a)</summary>
    private void Water(GpuCommands commands, SceneMap map, int width, int height) =>
        _water.Draw(commands, Blocks(commands), commands.AddressOf(_lights), map.Addresses(commands).Corners, commands.NumberOf(_solidDepth), _water.Mirrors ? commands.NumberOf(_skyPicture.Texture) : 0, width, height);

    /// <summary>(VK6 b) What <see cref="Effects"/> reads beside the map, the frame, the lights and <see cref="_solidDepth"/>.</summary>
    private void DeclareEffects(GpuPass pass)
    {
        EffectsDraw.Declare(pass);
        ShieldsDraw.Declare(pass);
    }

    /// <summary>(VK6 b) Decals, what is under water, smoke, glow, projectiles, shields.</summary>
    private void Effects(GpuCommands commands, SceneMap map, int width, int height)
    {
        var (view, sun, fog, _) = Blocks(commands);
        var (ground, corners, _) = map.Addresses(commands);
        EffectsDraw.Draw(commands, view, sun, commands.AddressOf(_lights), ground, corners, commands.NumberOf(_solidDepth), _device.NumberOf(_smooth));
        ShieldsDraw.Draw(commands, view, fog, ground, commands.NumberOf(_solidDepth), _device.NumberOf(_smooth));
    }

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
        _shapes.Dispose();
        _props.Dispose();
        _wrecks.Dispose();
        _unitPipelines.Dispose();
        _device.Destroy(_marks);
        _skins?.Dispose();
        _water.Dispose();
        _skyPicture.Dispose();
        EffectsDraw.Dispose();
        ShieldsDraw.Dispose();
        _device.Destroy(_shadowMap);
        _device.Destroy(_noise);
        _device.Destroy(_picture);
        _device.Destroy(_solidDepth);
        foreach (TextureHandle level in (TextureHandle[])[.. _down, .. _up]) _device.Destroy(level);
        _device.Destroy(_frame);
        _device.Destroy(_lights);
        foreach (SamplerHandle sampler in (SamplerHandle[])[_smooth, _repeating, _comparing]) _device.Destroy(sampler);
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_composite, _bloom, _ground, _ground4, _deposits, _deposits4, _sky, _sky4]) _device.Destroy(pipeline);
    }
}
