using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// The door to the graphics card: one queue, two frames in flight, recorded by one thread (the one that made it; a Debug
/// build throws at a call from another).
/// This file: start and end. Frames and late deletion: GpuDevice.Frames.cs. Buffers, textures, samplers, memory:
/// GpuDevice.Resources.cs. Uploads and reads back: GpuDevice.Transfers.cs. Loss and its report: GpuDevice.Lost.cs.
/// </summary>
public sealed unsafe partial class GpuDevice : IDisposable
{
    readonly GpuInstance _instance;
    readonly GpuAdapter _adapter;
    readonly VkDevice _device;
    readonly VkQueue _queue;
    internal readonly VkDeviceApi Api;
    internal VkInstanceApi InstanceApi => _instance.Api;
    readonly VmaAllocator _allocator;
    readonly int _thread = Environment.CurrentManagedThreadId;
    readonly bool _forWindow;
    bool _disposed;

    bool _anisotropic, _smoothDepth;
    public GpuAdapterInfo Adapter => _adapter.Info;
    public GpuFeatures Features => _adapter.Features;
    internal uint MaxIndirectDraws => _adapter.Limits.maxDrawIndirectCount;
    internal VkResolveModeFlags DepthResolve => _adapter.DepthResolve;
    public bool Validating => _instance.Validating;

    /// <summary>The cards of this machine, those that cannot be used included.</summary>
    public static IReadOnlyList<GpuAdapterInfo> ListAdapters()
    {
        using var instance = new GpuInstance(new GpuOptions { Validation = GpuValidation.Off });
        return instance.Adapters().Select(a => a.Info).ToList();
    }

    public GpuDevice(GpuOptions options)
    {
        _instance = new GpuInstance(options);
        try
        {
            List<GpuAdapter> adapters = _instance.Adapters();
            _adapter = adapters[GpuAdapter.Choose(adapters.Select(a => a.Info).ToList(), options.Adapter, options.Kind)];
            _forWindow = options.Surface != null;
            _device = CreateDevice(_forWindow);
            Api = new VkDeviceApi(_instance.Api, _device);
            Api.vkGetDeviceQueue(_adapter.QueueFamily, 0, out _queue);
            var info = new VmaAllocatorCreateInfo
            {
                flags = VmaAllocatorCreateFlags.BufferDeviceAddress | (Features.MemoryBudget ? VmaAllocatorCreateFlags.EXTMemoryBudget : 0),
                physicalDevice = _adapter.Handle, device = _device, instance = _instance.Handle, vulkanApiVersion = VkVersion.Version_1_3,
            };
            Check(Vma.vmaCreateAllocator(in info, out _allocator), "vmaCreateAllocator");
            StartTable();
            StartFrames();
            StartTransfers(options.UploadRingBytes);
            StartPipelines(options.PipelineFolder);
            _instance.Say(GpuSeverity.Info, $"graphics card {Adapter}");
            _instance.Say(GpuSeverity.Info, $"optional features: {Features}; validation: {(Validating ? "on" : "off")}");
        }
        catch
        {
            if (Api != null) End();
            _instance.Dispose();
            throw;
        }
    }

    VkDevice CreateDevice(bool window)
    {
        var names = new List<string>();
        if (window)
        {
            if (!_adapter.Extensions.Contains("VK_KHR_swapchain")) throw new GpuUnavailableException($"The graphics card {Adapter.Name} cannot draw to a window.");
            names.Add("VK_KHR_swapchain");
        }
        if (Features.MemoryBudget) names.Add("VK_EXT_memory_budget");
        if (Features.FaultReport) names.Add("VK_EXT_device_fault");
        if (Features.PassMarkers) names.Add("VK_AMD_buffer_marker");

        var faults = new VkPhysicalDeviceFaultFeaturesEXT { deviceFault = true };
        GpuAdapter.Required(out VkPhysicalDeviceFeatures core, out VkPhysicalDeviceVulkan12Features f12, out VkPhysicalDeviceVulkan13Features f13);
        f13.pNext = Features.FaultReport ? &faults : null;
        f12.pNext = &f13;
        f12.drawIndirectCount = Features.DrawIndirectCount;
        var can = new VkPhysicalDeviceFeatures2();
        _instance.Api.vkGetPhysicalDeviceFeatures2(_adapter.Handle, &can);
        _anisotropic = can.features.samplerAnisotropy;
        VkFormatProperties depth;
        _instance.Api.vkGetPhysicalDeviceFormatProperties(_adapter.Handle, VkFormat.D32Sfloat, &depth);
        _smoothDepth = (depth.optimalTilingFeatures & VkFormatFeatureFlags.SampledImageFilterLinear) != 0;
        core.samplerAnisotropy = _anisotropic;
        float priority = 1;
        var queue = new VkDeviceQueueCreateInfo { queueFamilyIndex = _adapter.QueueFamily, queueCount = 1, pQueuePriorities = &priority };
        using var extensions = new VkStringArray(names);
        var info = new VkDeviceCreateInfo
        {
            pNext = &f12, pEnabledFeatures = &core, queueCreateInfoCount = 1, pQueueCreateInfos = &queue,
            enabledExtensionCount = extensions.Length, ppEnabledExtensionNames = extensions,
        };
        VkResult result = _instance.Api.vkCreateDevice(_adapter.Handle, &info, out VkDevice device);
        if (result != VkResult.Success) throw new GpuUnavailableException($"The graphics card {Adapter.Name} did not start ({result}).");
        return device;
    }

    /// <summary>Gives an object the name RenderDoc and the validation messages show.</summary>
    void Name(VkObjectType type, ulong handle, string name)
    {
        if (!_instance.HasDebugNames) return;
        int length = Encoding.UTF8.GetByteCount(name);
        Span<byte> text = length < 256 ? stackalloc byte[length + 1] : new byte[length + 1];
        Encoding.UTF8.GetBytes(name, text);
        text[length] = 0;
        fixed (byte* p = text)
        {
            var info = new VkDebugUtilsObjectNameInfoEXT { objectType = type, objectHandle = handle, pObjectName = p };
            _instance.Api.vkSetDebugUtilsObjectNameEXT(_device, &info);
        }
    }

    /// <summary>Every call that makes, records, uploads or sends starts here.</summary>
    internal void Enter()
    {
        OwnThread();
        ThrowIfLost();
    }

    [Conditional("DEBUG")]
    internal void OwnThread()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new GpuException("the graphics device was called from another thread than the one that made it");
    }

    /// <summary>
    /// Waits for the card, reports every resource still alive as an error (its maker forgot it) and frees everything.
    /// After a hang without an answer nothing is freed: the driver would wait for ever, and the program is ending. No
    /// failure of the card leaves as an exception.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!Answers()) return;
        CheckAtEnd(Api.vkDeviceWaitIdle(), "vkDeviceWaitIdle");
        foreach (string leak in LiveResources()) _instance.Say(GpuSeverity.Error, "never destroyed: " + leak);
        End();
        _instance.Dispose();
    }

    void End()
    {
        EndPipelines();
        EndTransfers();
        EndFrames();
        EndResources();
        EndTable();
        if (_allocator.IsNotNull) Vma.vmaDestroyAllocator(_allocator);
        Api.vkDestroyDevice();
    }
}
