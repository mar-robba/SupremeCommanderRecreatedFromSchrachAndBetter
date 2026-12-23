using System.Runtime.InteropServices;
using Rts.Client.ShaderData;
using Rts.Gpu;

namespace Rts.Client.Rendering;

/// <summary>(VK6) The passes of the water, as long as the device: <see cref="ScenePasses"/> calls them in its order. What belongs to a map is a <see cref="WaterMap"/>.</summary>
public sealed class WaterPasses : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WakeParameters { public ulong Cells, Stamps; public WakeGrid Grid; }

    private readonly GpuDevice _device;
    private readonly PipelineHandle _stamps;

    public WaterPasses(GpuDevice device)
    {
        _device = device;
        _stamps = device.CreatePipeline(new GpuPipeline("wake stamps") { Compute = VulkanFrame.Shader("wake-stamps.comp") });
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

    public void Dispose() => _device.Destroy(_stamps);
}
