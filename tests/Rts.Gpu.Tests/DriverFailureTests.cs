using System.Reflection;
using Rts.Gpu;
using Vortice.Vulkan;

namespace Rts.Gpu.Tests;

/// <summary>Answers a healthy driver never gives (<see cref="StandIn"/>): nothing stays behind, nothing is freed twice.</summary>
public unsafe class DriverFailureTests
{
    static void WithChain(Action<GpuDevice, GpuSwapchain, NoWindow, Func<bool>> body)
    {
        var window = new NoWindow();
        CpuDevice.Run(device => SwapchainTests.Body(device, window, body), surface: window);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void AWindowTheCardCannotDrawToLeavesNoSurface(bool presents)
    {
        var window = new NoWindow();
        int freed = 0;
        CpuDevice.Run(device =>
        {
            StandIn.For<StandIn.Support>(device.InstanceApi, "vkGetPhysicalDeviceSurfaceSupportKHR", _ => (_, _, _, supported) => { *supported = presents ? 1u : 0u; return VkResult.Success; });
            StandIn.For<StandIn.ListOfSurface>(device.InstanceApi, "vkGetPhysicalDeviceSurfaceFormatsKHR", _ => (_, _, count, _) => { *count = 0; return VkResult.Success; });
            StandIn.For<StandIn.DestroySurface>(device.InstanceApi, "vkDestroySurfaceKHR", real => (i, surface, a) => { freed++; real(i, surface, a); });
            Assert.Throws<GpuUnavailableException>(() => device.CreateSwapchain(window));
        }, surface: window);
        Assert.Equal(1, freed);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ALostSurfaceIsFreedOnceAlsoWhenNoOtherComes(bool throws, bool comesBack)
    {
        int freed = 0;
        WithChain((device, chain, window, show) =>
        {
            bool lost = false;
            StandIn.For<StandIn.Present>(device.Api, "vkQueuePresentKHR", real => (q, i) => { VkResult r = real(q, i); return lost ? VkResult.ErrorSurfaceLostKHR : r; });
            StandIn.For<StandIn.DestroySurface>(device.InstanceApi, "vkDestroySurfaceKHR", real => (i, surface, a) => { if (surface != 0) freed++; real(i, surface, a); });
            lost = true;
            Assert.True(show());
            lost = false;
            window.Failure = throws ? () => throw new IOException("no window") : () => 0;
            device.BeginFrame();
            Assert.Throws<GpuSurfaceLostException>(() => chain.Acquire()); // the game saves itself on this one
            device.EndFrame();
            if (!comesBack) return;
            window.Failure = null;
            Assert.True(show());
        });
        Assert.Equal(comesBack ? 2 : 1, freed);
    }

    [Theory, InlineData("vkCreateSwapchainKHR"), InlineData("vkGetPhysicalDeviceSurfacePresentModesKHR")]
    public void ASurfaceLostWhileTheImagesAreMadeCostsOnlyThePicture(string function) => WithChain((device, chain, window, show) =>
    {
        VkResult? answer = null;
        if (function == "vkCreateSwapchainKHR") StandIn.For<StandIn.Create>(device.Api, function, real => (d, i, a, made) => answer ?? real(d, i, a, made));
        else StandIn.For<StandIn.ListOfSurface>(device.InstanceApi, function, real => (c, surface, count, list) => answer ?? real(c, surface, count, list));
        Assert.True(show());
        answer = VkResult.ErrorSurfaceLostKHR;
        chain.Vsync = false;
        Assert.False(show());
        answer = null;
        Assert.True(show());
        answer = VkResult.ErrorOutOfDeviceMemory; // no loss of the surface: said, and the next frame tries again
        window.PixelSize = (80, 20);
        device.BeginFrame();
        Assert.Contains(function, Assert.Throws<GpuException>(() => chain.Acquire()).Message);
        device.EndFrame();
        answer = null;
        Assert.True(show());
        Assert.Equal(80, chain.Width);
    });

    [Theory, InlineData(false), InlineData(true)]
    public void ADriverThatIsNeverContentIsHeardOnceForASize(bool atPresent) => WithChain((device, chain, window, show) =>
    {
        bool content = false;
        VkResult Say(VkResult r) => r == VkResult.Success && !content ? VkResult.SuboptimalKHR : r;
        if (atPresent) StandIn.For<StandIn.Present>(device.Api, "vkQueuePresentKHR", real => (q, i) => Say(real(q, i)));
        else StandIn.For<StandIn.Acquire>(device.Api, "vkAcquireNextImageKHR", real => (d, c, time, semaphore, fence, image) => Say(real(d, c, time, semaphore, fence, image)));
        Assert.Equal(2, AfterFiveFrames());
        window.PixelSize = (80, 20);
        Assert.Equal(4, AfterFiveFrames());
        content = true;
        Assert.Equal(4, AfterFiveFrames());
        content = false;
        Assert.Equal(5, AfterFiveFrames());

        int AfterFiveFrames()
        {
            for (int i = 0; i < 5; i++) Assert.True(show());
            return chain.Generation;
        }
    });

    [Theory]
    [InlineData("vkQueueWaitIdle", VkResult.ErrorDeviceLost)]
    [InlineData("vkQueueWaitIdle", VkResult.ErrorOutOfHostMemory)]
    [InlineData("vkDeviceWaitIdle", VkResult.ErrorDeviceLost)]
    [InlineData("vkDeviceWaitIdle", VkResult.ErrorOutOfHostMemory)]
    public void AWaitThatFailsAtTheEndIsReportedNotThrown(string function, VkResult answer)
    {
        var window = new NoWindow();
        List<GpuMessage> faults = CpuDevice.Faults(device => SwapchainTests.Body(device, window, (_, _, _, show) =>
        {
            Assert.True(show());
            StandIn.For<StandIn.Wait>(device.Api, function, real => handle => { real(handle); return answer; });
        }), surface: window);
        string text = Assert.Single(faults).Text;
        Assert.Contains(function, text);
        Assert.Equal(answer == VkResult.ErrorDeviceLost, text.Contains("GRAPHICS DEVICE LOST"));
    }

    [Fact]
    public void ALossNoticedByAResizeIsALoss()
    {
        var window = new NoWindow();
        List<GpuMessage> faults = CpuDevice.Faults(device => SwapchainTests.Body(device, window, (_, chain, _, show) =>
        {
            Assert.True(show());
            StandIn.For<StandIn.Wait>(device.Api, "vkQueueWaitIdle", real => handle => { real(handle); return VkResult.ErrorDeviceLost; });
            window.PixelSize = (80, 20);
            Assert.Throws<GpuDeviceLostException>(() => show());
        }), surface: window);
        Assert.Contains("GRAPHICS DEVICE LOST", Assert.Single(faults).Text);
    }

    [Fact]
    public void ACardWithoutAClockIsNeverAskedForATime() => CpuDevice.Run(device =>
    {
        object card = typeof(GpuDevice).GetField("_adapter", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(device)!;
        int written = 0;
        StandIn.For<StandIn.WriteTime>(device.Api, "vkCmdWriteTimestamp2", real => (list, stage, clock, query) => { written++; real(list, stage, clock, query); });
        FrameTests.DrawFrames(device, 1);
        Assert.Equal(4, written); // two passes: the stand-in is heard
        card.GetType().GetField("TimestampsValid")!.SetValue(card, false);
        FrameTests.DrawFrames(device, 4);
        Assert.Equal(4, written);
        Assert.Empty(device.PassTimes);
    });

    [Fact]
    public void WhatFailsHalfWayLeavesNothing() => CpuDevice.Run(device =>
    {
        TextureHandle picture = device.CreateTexture("test", "picture", 8, 8, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        device.UploadTexture(picture, new byte[8 * 8 * 4]);
        device.WaitIdle();
        int live = device.LiveResourceCount;
        VkResult? view = null, list = null, wait = null;
        StandIn.For<StandIn.Create>(device.Api, "vkCreateImageView", real => (d, i, a, made) => view ?? real(d, i, a, made));
        StandIn.For<StandIn.WithInfo>(device.Api, "vkAllocateCommandBuffers", real => (d, i, made) => list ?? real(d, i, made));
        StandIn.For<StandIn.WithInfo>(device.Api, "vkWaitSemaphores", real => (d, i, time) => wait ?? real(d, i, time));

        IReadOnlyList<GpuOwnerMemory> before = device.MemoryByOwner();
        view = VkResult.ErrorOutOfDeviceMemory;
        Assert.Throws<GpuException>(() => device.CreateTexture("test", "no view", 8, 8, GpuFormat.Rgba8, GpuTextureUse.Sampled));
        Assert.Equal(before, device.MemoryByOwner());
        view = null;

        wait = VkResult.ErrorOutOfHostMemory;
        Assert.Throws<GpuException>(() => device.Read(picture));
        wait = null;
        device.WaitIdle();
        Assert.Equal(live, device.LiveResourceCount);
        Assert.Equal(before, device.MemoryByOwner());

        // The first frames ask for new lists: the one that was never whole must not be given out later.
        list = VkResult.ErrorOutOfHostMemory;
        for (int i = 0; i < 4 && Record.Exception(() => device.BeginFrame()) == null; i++) device.EndFrame();
        list = null;
        for (int i = 0; i < 4; i++)
        {
            device.BeginFrame();
            device.EndFrame();
        }
        device.Destroy(picture);
    });
}
