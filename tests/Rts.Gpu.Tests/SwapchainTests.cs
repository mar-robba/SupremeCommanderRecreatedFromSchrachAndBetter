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
    /// <summary>One frame; false when there was no image to draw into.</summary>
    static bool Show(GpuDevice device, GpuSwapchain chain, Sample sample)
    {
        GpuCommands commands = device.BeginFrame();
        TextureHandle? image = chain.Acquire();
        if (image is { } drawn) sample.Draw(commands, drawn, (int)device.FrameNumber);
        device.EndFrame(chain);
        return image != null;
    }

    static void WithChain(Action<GpuDevice, GpuSwapchain, NoWindow, Func<bool>> body)
    {
        var window = new NoWindow();
        CpuDevice.Run(device => Body(device, window, body), surface: window);
    }

    internal static void Body(GpuDevice device, NoWindow window, Action<GpuDevice, GpuSwapchain, NoWindow, Func<bool>> body)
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

    /// <summary>The frame goes to the card all the same: its passes count as the last use of what they declared.</summary>
    [Fact]
    public void AFrameWithoutAnImageKeepsItsUses() => WithChain((device, chain, window, _) =>
    {
        TextureHandle scene = device.CreateTexture("test", "scene", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        bool late = false;
        StandIn.For<StandIn.Acquire>(device.Api, "vkAcquireNextImageKHR", real => (d, c, time, semaphore, fence, image) => late ? VkResult.Timeout : real(d, c, time, semaphore, fence, image));
        foreach (string frame in (string[])["seen", "out of sight", "seen", "late", "seen"])
        {
            window.PixelSize = frame == "out of sight" ? (0, 0) : (64, 48);
            late = frame == "late";
            GpuCommands commands = device.BeginFrame();
            commands.Pass("scene").Color(scene, System.Numerics.Vector4.One).Begin();
            commands.EndPass();
            TextureHandle? image = chain.Acquire();
            Assert.Equal(frame == "seen", image != null);
            if (image is { } drawn)
            {
                commands.Pass("show").Color(drawn, System.Numerics.Vector4.Zero).Reads(scene).Begin();
                commands.EndPass();
            }
            device.EndFrame(chain);
            Assert.Equal(frame == "seen" ? GpuUse.Sampled : GpuUse.ColorTarget, device.Get(scene).Last);
        }
        device.Destroy(scene);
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
