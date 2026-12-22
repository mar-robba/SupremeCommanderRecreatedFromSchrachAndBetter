using System.Runtime.InteropServices;
using Rts.Gpu;
using Rts.GpuLab.Samples;
using Vortice.Vulkan;

namespace Rts.Gpu.Tests;

/// <summary>
/// The images of a window, with no window and no screen: a surface that shows nothing (VK_EXT_headless_surface, in Mesa).
/// What a real window system does (late answers, hidden windows) only the laboratory's `resize` shows.
/// </summary>
public class SwapchainTests
{
    sealed unsafe class NoWindow : IGpuSurfaceSource
    {
        public (int Width, int Height) PixelSize { get; set; } = (64, 48);
        public IReadOnlyList<string> InstanceExtensions => ["VK_KHR_surface", "VK_EXT_headless_surface"];

        [DllImport("libvulkan.so.1")]
        static extern nint vkGetInstanceProcAddr(nint instance, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        public ulong CreateSurface(nint instance)
        {
            var create = (delegate* unmanaged<nint, VkHeadlessSurfaceCreateInfoEXT*, void*, ulong*, int>)vkGetInstanceProcAddr(instance, "vkCreateHeadlessSurfaceEXT");
            var info = new VkHeadlessSurfaceCreateInfoEXT();
            ulong surface;
            Assert.Equal(0, create(instance, &info, null, &surface));
            return surface;
        }
    }

    /// <summary>One frame; false when there was no image to draw into.</summary>
    static bool Show(GpuDevice device, GpuSwapchain chain, Sample sample)
    {
        GpuCommands commands = device.BeginFrame();
        TextureHandle? image = chain.Acquire();
        if (image is { } drawn)
        {
            sample.Draw(commands, drawn, (int)device.FrameNumber);
            commands.Barrier(drawn, GpuUse.ColorTarget, GpuUse.Present);
        }
        device.EndFrame(chain);
        return image != null;
    }

    static void WithChain(Action<GpuDevice, GpuSwapchain, NoWindow, Func<bool>> body)
    {
        var window = new NoWindow();
        CpuDevice.Run(device => Body(device, window, body), surface: window);
    }

    static void Body(GpuDevice device, NoWindow window, Action<GpuDevice, GpuSwapchain, NoWindow, Func<bool>> body)
    {
        using GpuSwapchain chain = device.CreateSwapchain(window);
        using Sample sample = Sample.Create("triangle", device, chain.Format);
        body(device, chain, window, () => Show(device, chain, sample));
    }

    [Fact]
    public void TheImagesFollowTheWindow() => WithChain((_, chain, window, show) =>
    {
        for (int i = 0; i < 5; i++) Assert.True(show());
        Assert.Equal((64, 48, 1), (chain.Width, chain.Height, chain.Generation));
        window.PixelSize = (80, 20);
        for (int i = 0; i < 3; i++) Assert.True(show());
        Assert.Equal((80, 20, 2), (chain.Width, chain.Height, chain.Generation));
        window.PixelSize = (0, 0); // minimised: the frame goes on without a picture
        for (int i = 0; i < 3; i++) Assert.False(show());
        window.PixelSize = (80, 20);
        Assert.True(show());
        Assert.Equal(2, chain.Generation);
        chain.Vsync = false;
        for (int i = 0; i < 3; i++) Assert.True(show());
        Assert.Equal(3, chain.Generation);
        Assert.NotEqual("Fifo", chain.PresentMode);
    });

    [Fact]
    public void ASizeTheDriverCorrectsIsAskedOnce() => WithChain((_, chain, window, show) =>
    {
        window.PixelSize = (1 << 20, 1); // wider than any image
        for (int i = 0; i < 5; i++) Assert.True(show());
        Assert.InRange(chain.Width, 1, (1 << 20) - 1);
        Assert.Equal(1, chain.Generation);
    });

    [Fact]
    public unsafe void ALateImageCostsThePictureNotTheFrame() => WithChain((device, chain, _, show) =>
    {
        Assert.True(show());
        // As a compositor that gives no image back: all of them taken, none shown.
        var fences = new List<VkFence>();
        VkResult taken;
        do
        {
            var info = new VkFenceCreateInfo();
            device.Check(device.Api.vkCreateFence(&info, out VkFence fence), "vkCreateFence");
            fences.Add(fence);
            taken = device.Api.vkAcquireNextImageKHR(chain.Chain, 0, VkSemaphore.Null, fence, out uint _);
        }
        while (taken == VkResult.Success);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(show());
        Assert.InRange(clock.Elapsed.TotalSeconds, 0.1, 5);
        device.WaitIdle();
        foreach (VkFence fence in fences) device.Api.vkDestroyFence(fence);
    });

    [Fact]
    public void ASilentCardDoesNotFreezeAResize()
    {
        var window = new NoWindow();
        List<GpuMessage> faults = CpuDevice.Faults(device => Body(device, window, (_, chain, _, show) =>
        {
            Assert.True(show());
            device.BeginFrame();
            device.HangSeconds = 0.05;
            device.SimulateHang();
            window.PixelSize = (80, 20);
            Assert.Throws<GpuDeviceLostException>(() => chain.Acquire());
        }), surface: window);
        Assert.Contains("GRAPHICS DEVICE LOST", Assert.Single(faults).Text);
    }
}
