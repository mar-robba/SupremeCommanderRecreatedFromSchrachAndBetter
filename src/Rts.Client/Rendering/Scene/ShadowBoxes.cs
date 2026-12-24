using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rts.Gpu;
using Rts.Sim.Map;

namespace Rts.Client.Rendering;

/// <summary>
/// (VK5) <c>--shadow-boxes on|off</c>: gray boxes on the ground around the middle of the map, only on Vulkan: the first thing that casts the sun's
/// shadow, until the units do (R4), and the example of how a caster is drawn twice. Without the flag nothing of it is made.
/// </summary>
public sealed class ShadowBoxes : IDisposable
{
    /// <summary>The flag of the command line; "off" draws the boxes and lets them cast nothing, to compare.</summary>
    public static bool On, Cast = true;

    [StructLayout(LayoutKind.Sequential)]
    private record struct Box(Vector3 Middle, float Turned, Vector3 Half, float Unused);

    [StructLayout(LayoutKind.Sequential)]
    private record struct BoxParameters(ulong View, ulong Sun, ulong Fog, ulong Boxes, uint ShadowMap, uint ShadowSampler, uint FromSun);

    /// <summary>From the middle of the map, height above the ground, half sizes, turned: blocks, a slab in the air, thin posts.</summary>
    private static readonly (float X, float Z, float Above, Vector3 Half, float Turned)[] Places =
    [
        (0, 0, 0, new(2, 1.5f, 2), 0), (9, -4, 0, new(1, 5, 1), 0.6f), (-9, 3, 0, new(3, 0.5f, 1.5f), 0.3f), (2, 10, 3, new(3, 0.15f, 3), 0.8f),
        (-6, -8, 0, new(0.1f, 2, 0.1f), 0), (-5, -8, 0, new(0.1f, 2, 0.1f), 0), (-4, -8, 0, new(0.1f, 2, 0.1f), 0), (12, 7, 0, new(0.5f, 0.5f, 0.5f), 0.4f),
        (40, 0, 0, new(6, 8, 6), 0.2f), (-45, 30, 0, new(8, 3, 4), 1), (0, -60, 0, new(4, 12, 4), 0.5f), (70, 60, 0, new(10, 6, 10), 0),
    ];

    private readonly GpuDevice _device;
    private readonly PipelineHandle _fromSun, _seen, _seen4;
    private readonly BufferHandle _boxes;

    public ShadowBoxes(GpuDevice device)
    {
        _device = device;
        var made = new GpuPipeline("shadow boxes") { Vertex = VulkanFrame.Shader("shadow-boxes.vert"), Depth = true };
        _fromSun = device.CreatePipeline(made);
        _seen = device.CreatePipeline(made with { Name = "boxes 1", Fragment = VulkanFrame.Shader("shadow-boxes.frag"), Color = ScenePasses.WorldFormat });
        _seen4 = device.CreatePipeline(made with { Name = "boxes 4", Fragment = VulkanFrame.Shader("shadow-boxes.frag"), Color = ScenePasses.WorldFormat, Samples = 4 });
        _boxes = device.CreateBuffer("scene", "shadow boxes", Places.Length * Unsafe.SizeOf<Box>());
    }

    /// <summary>Puts the boxes on the ground of another map.</summary>
    public void Place(Terrain terrain)
    {
        var rows = new Box[Places.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var (x, z, above, half, turned) = Places[i];
            (x, z) = (x + terrain.Width / 2f, z + terrain.Height / 2f);
            rows[i] = new(new Vector3(x, terrain.GetHeight(x, z) + above + half.Y, z), turned, half, 0);
        }
        _device.Upload<Box>(_boxes, 0, rows);
    }

    public GpuPass Declare(GpuPass pass) => pass.Reads(_boxes);

    /// <summary>In the pass "sun shadow", which has only depth, or in "world" (<paramref name="map"/> = number and sampler of the shadow map).</summary>
    public void Draw(GpuCommands commands, ulong view, ulong sun, ulong fog, bool fromSun, int samples, (uint Map, uint Sampler) map)
    {
        commands.SetPipeline(fromSun ? _fromSun : samples > 1 ? _seen4 : _seen);
        commands.Push(new BoxParameters(view, sun, fog, commands.AddressOf(_boxes), map.Map, map.Sampler, fromSun ? 1u : 0));
        commands.Draw(36, Places.Length);
    }

    public void Dispose()
    {
        foreach (PipelineHandle pipeline in (PipelineHandle[])[_fromSun, _seen, _seen4]) _device.Destroy(pipeline);
        _device.Destroy(_boxes);
    }
}
