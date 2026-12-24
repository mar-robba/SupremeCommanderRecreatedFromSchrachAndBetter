using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// The images of a window. Each frame: <see cref="Acquire"/> after <see cref="GpuDevice.BeginFrame"/>, draw into the
/// texture it gives, <c>EndFrame(swapchain)</c>. A window of size zero
/// (minimised) gives no texture: the frame goes on without showing anything. Resize, a change of vsync and a lost surface
/// are followed by making the images again, at the next <see cref="Acquire"/>. End it before the device.
/// </summary>
public sealed unsafe class GpuSwapchain : IDisposable
{
    readonly GpuDevice _device;
    readonly GpuInstance _instance;
    readonly IGpuSurfaceSource _source;
    VkSurfaceKHR _surface;
    VkSwapchainKHR _chain;
    TextureHandle[] _images = [];
    VkSemaphore[] _drawn = [];
    readonly VkSemaphore[] _acquired = new VkSemaphore[GpuDevice.FramesInFlight];
    uint _image;
    bool _stale = true, _vsync, _surfaceLost, _suboptimal, _refused, _disposed;
    (int Width, int Height) _asked, _settled;

    /// <summary>
    /// How long a frame waits for an image. Short: a window that is covered may give none, and that is no hang of the card
    /// (<see cref="GpuDevice.HangSeconds"/> watches that one).
    /// </summary>
    const ulong ImageWait = 250_000_000;

    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>The format of the images: the same for the life of the window on one screen, for the pipelines.</summary>
    public GpuFormat Format { get; private set; }

    /// <summary>What the driver gave: "Fifo" is vsync; without it Immediate, else Mailbox, else Fifo.</summary>
    public string PresentMode { get; private set; } = "";

    /// <summary>How many times the images were made.</summary>
    public int Generation { get; private set; }

    public bool Vsync
    {
        get => _vsync;
        set { _stale |= value != _vsync; _vsync = value; }
    }

    internal bool HasImage { get; private set; }
    internal VkSwapchainKHR Chain => _chain;
    internal TextureHandle Image => _images[_image];
    internal VkSemaphore ImageReady => _acquired[_device.Slot.Index];
    internal VkSemaphore DrawingDone => _drawn[_image];

    internal GpuSwapchain(GpuDevice device, GpuInstance instance, IGpuSurfaceSource source, bool vsync)
    {
        (_device, _instance, _source, _vsync) = (device, instance, source, vsync);
        try
        {
            MakeSurface();
            PickFormat();
            for (int i = 0; i < _acquired.Length; i++) _acquired[i] = Semaphore();
        }
        catch
        {
            Free();
            throw;
        }
    }

    void MakeSurface()
    {
        _surface = new VkSurfaceKHR(_source.CreateSurface(_instance.Handle.Handle));
        if (_surface.IsNull) throw new GpuException("the window gave no Vulkan surface");
        VkBool32 supported;
        _device.Check(_instance.Api.vkGetPhysicalDeviceSurfaceSupportKHR(_device.PhysicalDevice, _device.QueueFamily, _surface, &supported), "vkGetPhysicalDeviceSurfaceSupportKHR");
        if (!supported) throw new GpuUnavailableException($"The graphics card {_device.Adapter.Name} cannot draw to this window. Choose another with --gpu.");
    }

    void PickFormat()
    {
        uint count = 0;
        _device.Check(_instance.Api.vkGetPhysicalDeviceSurfaceFormatsKHR(_device.PhysicalDevice, _surface, &count, null), "vkGetPhysicalDeviceSurfaceFormatsKHR");
        var formats = new VkSurfaceFormatKHR[count];
        fixed (VkSurfaceFormatKHR* p = formats)
            _device.Check(_instance.Api.vkGetPhysicalDeviceSurfaceFormatsKHR(_device.PhysicalDevice, _surface, &count, p), "vkGetPhysicalDeviceSurfaceFormatsKHR");
        foreach (GpuFormat format in (ReadOnlySpan<GpuFormat>)[GpuFormat.Bgra8Srgb, GpuFormat.Rgba8Srgb, GpuFormat.Bgra8, GpuFormat.Rgba8])
            if (formats.Any(f => f.format == GpuDevice.Native(format) && f.colorSpace == VkColorSpaceKHR.SrgbNonLinear)) { Format = format; return; }
        throw new GpuUnavailableException($"The graphics card {_device.Adapter.Name} offers no common picture format for this window.");
    }

    /// <summary>The image to draw into, without content; null when there is nothing to show this frame.</summary>
    public TextureHandle? Acquire()
    {
        _device.Enter();
        if (!_device.InFrame) throw new GpuException("Acquire outside a frame");
        if (HasImage) throw new GpuException("Acquire twice in a frame");
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var (width, height) = _source.PixelSize;
            if (width <= 0 || height <= 0) return null;
            // Against what was asked, not what was given: a size the driver corrects would be asked for ever.
            if ((_stale || _asked != (width, height)) && !Rebuild(width, height)) return null;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            VkResult result = _device.Api.vkAcquireNextImageKHR(_chain, ImageWait, ImageReady, VkFence.Null, out _image);
            _device.StoodStill(from); // with vsync the frame waits for the screen here
            if (result is VkResult.ErrorOutOfDateKHR or VkResult.ErrorSurfaceLostKHR)
            {
                _stale = true;
                _surfaceLost = result == VkResult.ErrorSurfaceLostKHR;
                continue;
            }
            // No image for a while (a hidden window on some systems): skip the picture, not the frame.
            if (result is VkResult.Timeout or VkResult.NotReady) return null;
            _device.Check(result, "vkAcquireNextImageKHR");
            _suboptimal = result == VkResult.SuboptimalKHR;
            HasImage = true;
            _device.Get(Image).Last = GpuUse.Undefined;
            return Image;
        }
        return null;
    }

    /// <summary>For tests: from the next frame the window has lost its surface and gives no other.</summary>
    public void SimulateLoss() => _stale = _surfaceLost = _refused = true;

    internal void Present(VkQueue queue)
    {
        HasImage = false;
        VkSemaphore drawn = _drawn[_image];
        VkSwapchainKHR chain = _chain;
        uint image = _image;
        var info = new VkPresentInfoKHR { waitSemaphoreCount = 1, pWaitSemaphores = &drawn, swapchainCount = 1, pSwapchains = &chain, pImageIndices = &image };
        VkResult result = _device.Api.vkQueuePresentKHR(queue, &info);
        if (result == VkResult.ErrorOutOfDateKHR) _stale = true;
        else if (result == VkResult.ErrorSurfaceLostKHR) _stale = _surfaceLost = true;
        else _device.Check(result, "vkQueuePresentKHR");

        // Suboptimal: the images are made again once for a size; a driver that then says it again is left to say it, until a
        // frame without it.
        _suboptimal |= result == VkResult.SuboptimalKHR;
        if (!_suboptimal) _settled = default;
        else if (_settled != _asked) (_settled, _stale) = (_asked, true);
    }

    bool Rebuild(int width, int height)
    {
        _device.WaitForPresents();
        // Until the end of this method: after an exception the next Acquire starts again.
        _stale = true;
        _asked = (width, height);
        if (_surfaceLost)
        {
            Clear();
            FreeSurface();
            try
            {
                if (_refused) throw new GpuException("simulated");
                MakeSurface();
            }
            catch (Exception e) when (e is not GpuDeviceLostException) { throw new GpuSurfaceLostException(e.Message); }
            _surfaceLost = false;
        }
        VkSurfaceCapabilitiesKHR can;
        if (!SurfaceThere(_instance.Api.vkGetPhysicalDeviceSurfaceCapabilitiesKHR(_device.PhysicalDevice, _surface, &can), "vkGetPhysicalDeviceSurfaceCapabilitiesKHR")) return false;
        // X11 and Windows dictate the size; Wayland (uint.MaxValue) takes the window's.
        if (can.currentExtent.width != uint.MaxValue) (width, height) = ((int)can.currentExtent.width, (int)can.currentExtent.height);
        else (width, height) = (Math.Clamp(width, (int)can.minImageExtent.width, (int)can.maxImageExtent.width), Math.Clamp(height, (int)can.minImageExtent.height, (int)can.maxImageExtent.height));
        if (width == 0 || height == 0) return false;

        uint images = Math.Max(3, can.minImageCount);
        if (can.maxImageCount > 0) images = Math.Min(images, can.maxImageCount);
        if (PickMode() is not { } mode) return false;
        VkSwapchainKHR old = _chain;
        var info = new VkSwapchainCreateInfoKHR
        {
            surface = _surface, minImageCount = images, imageFormat = GpuDevice.Native(Format), imageColorSpace = VkColorSpaceKHR.SrgbNonLinear,
            imageExtent = new VkExtent2D(width, height), imageArrayLayers = 1, imageUsage = VkImageUsageFlags.ColorAttachment | VkImageUsageFlags.TransferSrc | VkImageUsageFlags.TransferDst,
            imageSharingMode = VkSharingMode.Exclusive, preTransform = can.currentTransform, presentMode = mode, clipped = true, oldSwapchain = old,
            compositeAlpha = (can.supportedCompositeAlpha & VkCompositeAlphaFlagsKHR.Opaque) != 0 ? VkCompositeAlphaFlagsKHR.Opaque : VkCompositeAlphaFlagsKHR.Inherit,
        };
        VkResult made = _device.Api.vkCreateSwapchainKHR(&info, out VkSwapchainKHR chain);
        Clear(); // also after a failure: the old one cannot be used again
        if (!SurfaceThere(made, "vkCreateSwapchainKHR")) return false;
        _chain = chain;
        uint count = 0;
        _device.Check(_device.Api.vkGetSwapchainImagesKHR(chain, &count, null), "vkGetSwapchainImagesKHR");
        var native = new VkImage[count];
        fixed (VkImage* p = native) _device.Check(_device.Api.vkGetSwapchainImagesKHR(chain, &count, p), "vkGetSwapchainImagesKHR");
        _images = new TextureHandle[count];
        _drawn = new VkSemaphore[count];
        for (int i = 0; i < count; i++)
        {
            _images[i] = _device.AddTexture(new TextureRecord { Name = "image " + i, Owner = "swapchain", Image = native[i], Width = width, Height = height, Mips = 1, Format = Format, Use = GpuTextureUse.ColorTarget, OfSwapchain = true });
            _drawn[i] = Semaphore();
        }
        (Width, Height, PresentMode, _stale) = (width, height, mode.ToString().Replace("KHR", ""), false);
        Generation++;
        _device.Breadcrumb("swapchain made", width * 100000L + height);
        return true;
    }

    /// <summary>A surface lost while the images are made costs this frame its picture; the next frame makes another surface.</summary>
    bool SurfaceThere(VkResult result, string call)
    {
        if (result == VkResult.ErrorSurfaceLostKHR) _surfaceLost = true;
        else _device.Check(result, call);
        return !_surfaceLost;
    }

    /// <summary>Null when the surface is lost.</summary>
    VkPresentModeKHR? PickMode()
    {
        const string call = "vkGetPhysicalDeviceSurfacePresentModesKHR";
        if (_vsync) return VkPresentModeKHR.Fifo;
        uint count = 0;
        if (!SurfaceThere(_instance.Api.vkGetPhysicalDeviceSurfacePresentModesKHR(_device.PhysicalDevice, _surface, &count, null), call)) return null;
        var modes = new VkPresentModeKHR[count];
        fixed (VkPresentModeKHR* p = modes)
            if (!SurfaceThere(_instance.Api.vkGetPhysicalDeviceSurfacePresentModesKHR(_device.PhysicalDevice, _surface, &count, p), call)) return null;
        return modes.Contains(VkPresentModeKHR.Immediate) ? VkPresentModeKHR.Immediate
            : modes.Contains(VkPresentModeKHR.Mailbox) ? VkPresentModeKHR.Mailbox : VkPresentModeKHR.Fifo;
    }

    VkSemaphore Semaphore()
    {
        var info = new VkSemaphoreCreateInfo();
        _device.Check(_device.Api.vkCreateSemaphore(&info, out VkSemaphore semaphore), "vkCreateSemaphore");
        return semaphore;
    }

    void Clear()
    {
        foreach (TextureHandle image in _images)
            if (image.IsValid) _device.ReleaseSwapchainImage(image);
        foreach (VkSemaphore semaphore in _drawn) _device.Api.vkDestroySemaphore(semaphore);
        (_images, _drawn) = ([], []);
        if (_chain.IsNull) return;
        _device.Api.vkDestroySwapchainKHR(_chain);
        _chain = default;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_device.PresentsEnded()) Free();
    }

    /// <summary>Frees what there is: after a failure some of it was never made.</summary>
    void Free()
    {
        Clear();
        foreach (VkSemaphore semaphore in _acquired) _device.Api.vkDestroySemaphore(semaphore);
        FreeSurface();
    }

    void FreeSurface()
    {
        if (_surface.IsNotNull) _instance.Api.vkDestroySurfaceKHR(_surface);
        _surface = default;
    }
}

public sealed unsafe partial class GpuDevice
{
    internal VkPhysicalDevice PhysicalDevice => _adapter.Handle;
    internal uint QueueFamily => _adapter.QueueFamily;

    /// <summary>The images of a window; the device was made with the same source in <see cref="GpuOptions.Surface"/>.</summary>
    public GpuSwapchain CreateSwapchain(IGpuSurfaceSource source, bool vsync = true)
    {
        Enter();
        // Without it the window extensions are off, and their functions are not there to call.
        if (!_forWindow) throw new GpuException("CreateSwapchain on a device made without GpuOptions.Surface");
        return new GpuSwapchain(this, _instance, source, vsync);
    }

    /// <summary>Waits for the queue, presents included, which the timeline does not count.</summary>
    internal void WaitForPresents()
    {
        ThrowIfLost();
        WaitFor(_submitted);
        Check(Api.vkQueueWaitIdle(_queue), "vkQueueWaitIdle");
    }

    /// <summary>The same at an end, without an exception. False when the card is silent: nothing may be freed.</summary>
    internal bool PresentsEnded()
    {
        if (!Answers()) return false;
        CheckAtEnd(Api.vkQueueWaitIdle(_queue), "vkQueueWaitIdle");
        return true;
    }
}
