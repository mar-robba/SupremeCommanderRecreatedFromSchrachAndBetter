using System.Runtime.InteropServices;
using Rts.Gpu;
using Vortice.Vulkan;

namespace Rts.Gpu.Tests;

/// <summary>A window for the tests that is none: a surface that shows nothing (VK_EXT_headless_surface, in Mesa).</summary>
internal sealed unsafe class NoWindow : IGpuSurfaceSource
{
    public (int Width, int Height) PixelSize { get; set; } = (64, 48);
    public IReadOnlyList<string> InstanceExtensions => ["VK_KHR_surface", "VK_EXT_headless_surface"];

    [DllImport("libvulkan.so.1")]
    static extern nint vkGetInstanceProcAddr(nint instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    /// <summary>What a window that fails answers instead of a surface.</summary>
    public Func<ulong>? Failure { get; set; }

    public ulong CreateSurface(nint instance)
    {
        if (Failure != null) return Failure();
        var create = (delegate* unmanaged<nint, VkHeadlessSurfaceCreateInfoEXT*, void*, ulong*, int>)vkGetInstanceProcAddr(instance, "vkCreateHeadlessSurfaceEXT");
        var info = new VkHeadlessSurfaceCreateInfoEXT();
        ulong surface;
        Assert.Equal(0, create(instance, &info, null, &surface));
        return surface;
    }
}
