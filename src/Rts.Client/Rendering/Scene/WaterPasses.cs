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
    private struct WaterParameters { public ulong View, Sun, Fog, Sky, Lights, Water, Tiles, Corners, Wakes; public uint SolidDepth, Repeating; }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _stamps, _surface;
    private readonly SamplerHandle _repeating;
    /// <summary>This frame's water: null = none in sight, and nothing of it is declared or drawn.</summary>
    private WaterMap? _shown;

    public WaterPasses(GpuDevice device)
    {
        _device = device;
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
        _shown = map?.OnScreen(view) != null ? map : null;
        _shown?.Update();
    }

    /// <summary>What <see cref="Draw"/> reads beside the map's ground, the frame and the lights.</summary>
    public void Declare(GpuPass pass) => _shown?.Declare(pass);

    /// <summary>The surface, over what is solid and under all else that is blended: one draw of all wet squares.</summary>
    public void Draw(GpuCommands commands, (ulong View, ulong Sun, ulong Fog, ulong Sky) frame, ulong lights, ulong corners, uint solidDepth)
    {
        if (_shown is not { } map) return;
        var (water, tiles, cells) = map.Addresses(commands);
        commands.SetPipeline(_surface);
        commands.Push(new WaterParameters
        {
            View = frame.View, Sun = frame.Sun, Fog = frame.Fog, Sky = frame.Sky, Lights = lights, Water = water, Tiles = tiles, Corners = corners, Wakes = cells, SolidDepth = solidDepth, Repeating = _device.NumberOf(_repeating),
        });
        commands.Draw(6, map.TileCount);
    }

    public void Dispose()
    {
        _device.Destroy(_stamps);
        _device.Destroy(_surface);
        _device.Destroy(_repeating);
    }
}
