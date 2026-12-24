using System.Numerics;
using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;

namespace Rts.Client.Rendering;

/// <summary>(VK6) The passes of the water, as long as the device: <see cref="ScenePasses"/> calls them in its order. What belongs to a map is a <see cref="WaterMap"/>.</summary>
public sealed class WaterPasses : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WakeParameters { public ulong Cells, Stamps; public WakeGrid Grid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaterParameters { public ulong View, Sun, Fog, Sky, Lights, Water, Tiles, Corners, Wakes; public Vector2 Pixels; public Vector4 Copied; public uint SolidDepth, Repeating, Behind, SkyPicture, Standing; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BehindParameters { public uint Picture, Smoothing; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MirrorParameters { public ulong View; public Vector2 Pixels; public float Level, Highest; public uint Picture, SolidDepth, Smoothing; }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _stamps, _surface, _copy, _mirror;
    private readonly SamplerHandle _repeating;
    /// <summary>What is solid as the pass "world" left it, only where water can show (<see cref="Copy"/>).</summary>
    private readonly TextureHandle _behind;
    /// <summary>What stands above the water as it shows in it, half the size of the picture (<see cref="Mirror"/>).</summary>
    private readonly TextureHandle _standing;
    /// <summary>This frame's water: null = none in sight, and nothing of it is declared or drawn.</summary>
    private WaterMap? _shown;
    /// <summary>The rectangle of the screen that can show it, from 0,0 to 1,1, and in pixels: the middle of the first and of the last.</summary>
    private (Vector2 From, Vector2 To) _part;
    private Vector4 _copied;

    /// <summary>Is water in sight that mirrors what lies round it: not lava, not the plain water of Low.</summary>
    public bool Mirrors => _shown is { Mirrors: true };

    public WaterPasses(GpuDevice device)
    {
        _device = device;
        _behind = device.CreateTarget("scene", "behind the water", ScenePasses.WorldFormat, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        _copy = device.CreatePipeline(new GpuPipeline("behind the water") { Vertex = VulkanFrame.Shader("present.vert"), Fragment = VulkanFrame.Shader("water-behind.frag"), Color = ScenePasses.WorldFormat });
        _standing = device.CreateTarget("scene", "water mirror", GpuFormat.Rgba16F, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled, divisor: 2);
        _mirror = device.CreatePipeline(new GpuPipeline("water mirror") { Vertex = VulkanFrame.Shader("present.vert"), Fragment = VulkanFrame.Shader("water-mirror.frag"), Color = GpuFormat.Rgba16F });
        _repeating = device.CreateSampler("water waves", linear: true, repeat: true);
        _stamps = device.CreatePipeline(new GpuPipeline("wake stamps") { Compute = VulkanFrame.Shader("wake-stamps.comp") });
        _surface = device.CreatePipeline(new GpuPipeline("water")
        {
            Vertex = VulkanFrame.Shader("water.vert"), Fragment = VulkanFrame.Shader("water.frag"), Color = ScenePasses.WorldFormat,
            Depth = true, DepthKept = true, Blend = GpuBlend.Premultiplied,
        });
    }

    /// <summary>The foam that the effects queued since the last frame (<see cref="WaterSky.Stamp"/>), into the map's cells; no pass without any.</summary>
    public void Wakes(GpuCommands commands, WaterMap map)
    {
        int count = map.TakeStamps();
        if (count == 0) return;
        map.DeclareStamps(commands.Pass("wakes")).Begin();
        var (cells, stamps) = map.StampAddresses(commands);
        commands.SetPipeline(_stamps);
        commands.Push(new WakeParameters { Cells = cells, Stamps = stamps, Grid = map.Wakes });
        commands.Dispatch(count);
        commands.EndPass();
    }

    /// <summary>Before the passes that show the water: is any in sight.</summary>
    public void Look(WaterMap? map, FrameView view)
    {
        _shown = null;
        if (map?.OnScreen(view) is not { } part) return;
        (_shown, _part) = (map, part);
        map.Update();
    }

    /// <summary>After the solid world, before what is blended over it: what the water will show again, bent and tinted. No pass without water in sight.</summary>
    public void Copy(GpuCommands commands, TextureHandle picture, SamplerHandle any, int width, int height)
    {
        if (_shown == null) return;
        int left = (int)(_part.From.X * width), top = (int)(_part.From.Y * height);
        int right = Math.Clamp((int)MathF.Ceiling(_part.To.X * width), left + 1, width), bottom = Math.Clamp((int)MathF.Ceiling(_part.To.Y * height), top + 1, height);
        _copied = new Vector4(left + 0.5f, top + 0.5f, right - 0.5f, bottom - 0.5f);
        commands.Pass("behind the water").Color(_behind, Vector4.Zero).Reads(picture).Begin();
        commands.Area(width, height);
        commands.Scissor(left, top, right - left, bottom - top);
        commands.SetPipeline(_copy);
        commands.Push(new BehindParameters { Picture = commands.NumberOf(picture), Smoothing = _device.NumberOf(any) });
        commands.Draw(3);
        commands.EndPass();
    }

    /// <summary>After <see cref="Copy"/>: what stands above the water, found again in the picture. Only what the screen shows can be in it; elsewhere the water keeps the sky.</summary>
    public void Mirror(GpuCommands commands, TextureHandle picture, TextureHandle solidDepth, SamplerHandle any, BufferHandle frame, int width, int height)
    {
        if (!Mirrors) return;
        commands.Pass("water mirror").Color(_standing, Vector4.Zero).Reads(picture).Reads(solidDepth).Reads(frame).Begin();
        commands.Area((width + 1) / 2, (height + 1) / 2);
        int left = (int)_copied.X / 2, top = (int)_copied.Y / 2;
        commands.Scissor(left, top, (int)_copied.Z / 2 + 1 - left, (int)_copied.W / 2 + 1 - top);
        commands.SetPipeline(_mirror);
        commands.Push(new MirrorParameters
        {
            View = commands.AddressOf(frame), Pixels = new Vector2(width, height), Level = _shown!.Level, Highest = _shown.Highest,
            Picture = commands.NumberOf(picture), SolidDepth = commands.NumberOf(solidDepth), Smoothing = _device.NumberOf(any),
        });
        commands.Draw(3);
        commands.EndPass();
    }

    /// <summary>What <see cref="Draw"/> reads beside the map's ground, the frame and the lights.</summary>
    public void Declare(GpuPass pass)
    {
        _shown?.Declare(pass).Reads(_behind);
        if (Mirrors) pass.Reads(_standing);
    }

    /// <summary>The surface, over what is solid and under all else that is blended: one draw of all wet squares.</summary>
    public void Draw(GpuCommands commands, (ulong View, ulong Sun, ulong Fog, ulong Sky) frame, ulong lights, ulong corners, uint solidDepth, uint skyPicture, int width, int height)
    {
        if (_shown is not { } map) return;
        var (water, tiles, cells) = map.Addresses(commands);
        commands.SetPipeline(_surface);
        commands.Push(new WaterParameters
        {
            View = frame.View, Sun = frame.Sun, Fog = frame.Fog, Sky = frame.Sky, Lights = lights, Water = water, Tiles = tiles, Corners = corners, Wakes = cells, SolidDepth = solidDepth, Repeating = _device.NumberOf(_repeating),
            Pixels = new Vector2(width, height), Copied = _copied, Behind = commands.NumberOf(_behind), SkyPicture = skyPicture, Standing = Mirrors ? commands.NumberOf(_standing) : 0,
        });
        commands.Draw(6, map.TileCount);
    }

    public void Dispose()
    {
        _device.Destroy(_stamps);
        _device.Destroy(_surface);
        _device.Destroy(_copy);
        _device.Destroy(_mirror);
        _device.Destroy(_repeating);
        _device.Destroy(_behind);
        _device.Destroy(_standing);
    }
}
