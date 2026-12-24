using System.Runtime.InteropServices;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// One card: what it is, what of the required list it lacks, which optional features it has. The required list is
/// here and only here; <see cref="GpuDevice"/> enables exactly these.
/// </summary>
internal sealed unsafe class GpuAdapter
{
    public readonly VkPhysicalDevice Handle;
    public readonly GpuAdapterInfo Info;
    public readonly GpuFeatures Features;
    public readonly uint QueueFamily;
    public readonly VkPhysicalDeviceLimits Limits;

    /// <summary>What compiled pipelines belong to: the card's maker, the card, the driver's own number.</summary>
    public readonly uint Vendor, Device;
    public readonly byte[] PipelineDriver;
    public readonly bool TimestampsValid;

    /// <summary>What one sample keeps of four depths: the farthest (reversed: the smallest), or the first, which every card can do.</summary>
    public readonly VkResolveModeFlags DepthResolve;
    public readonly HashSet<string> Extensions = [];

    public GpuAdapter(VkInstanceApi api, VkPhysicalDevice handle, int index)
    {
        Handle = handle;
        var core = new VkPhysicalDeviceVulkan12Properties();
        var driver = new VkPhysicalDeviceDriverProperties { pNext = &core };
        var props = new VkPhysicalDeviceProperties2 { pNext = &driver };
        api.vkGetPhysicalDeviceProperties2(handle, &props);
        Limits = props.properties.limits;
        DepthResolve = (core.supportedDepthResolveModes & VkResolveModeFlags.Min) != 0 ? VkResolveModeFlags.Min : VkResolveModeFlags.SampleZero;
        (Vendor, Device) = (props.properties.vendorID, props.properties.deviceID);
        PipelineDriver = new ReadOnlySpan<byte>(props.properties.pipelineCacheUUID, 16).ToArray();
        VkVersion version = props.properties.apiVersion;

        uint count = 0;
        api.vkEnumerateDeviceExtensionProperties(handle, null, &count, null);
        var found = new VkExtensionProperties[count];
        fixed (VkExtensionProperties* p = found)
        {
            api.vkEnumerateDeviceExtensionProperties(handle, null, &count, p);
            for (int i = 0; i < count; i++) Extensions.Add(Marshal.PtrToStringUTF8((nint)p[i].extensionName)!);
        }

        var missing = new List<string>();
        bool indirectCount = false, fault = false;
        if (version.Major == 1 && version.Minor < 3) missing.Add("Vulkan 1.3");
        else
        {
            var faults = new VkPhysicalDeviceFaultFeaturesEXT();
            var f13 = new VkPhysicalDeviceVulkan13Features();
            var f12 = new VkPhysicalDeviceVulkan12Features { pNext = &f13 };
            if (Extensions.Contains("VK_EXT_device_fault")) f13.pNext = &faults;
            var f = new VkPhysicalDeviceFeatures2 { pNext = &f12 };
            api.vkGetPhysicalDeviceFeatures2(handle, &f);
            missing.AddRange(Lacking(f.features, f12, f13));
            indirectCount = f12.drawIndirectCount;
            fault = faults.deviceFault;
        }

        QueueFamily = uint.MaxValue;
        uint families = 0;
        api.vkGetPhysicalDeviceQueueFamilyProperties(handle, &families, null);
        var queues = new VkQueueFamilyProperties[families];
        fixed (VkQueueFamilyProperties* p = queues) api.vkGetPhysicalDeviceQueueFamilyProperties(handle, &families, p);
        for (uint i = 0; i < families && QueueFamily == uint.MaxValue; i++)
            if ((queues[i].queueFlags & (VkQueueFlags.Graphics | VkQueueFlags.Compute)) == (VkQueueFlags.Graphics | VkQueueFlags.Compute))
            {
                QueueFamily = i;
                TimestampsValid = queues[i].timestampValidBits > 0;
            }
        if (QueueFamily == uint.MaxValue) missing.Add("a graphics queue");

        Features = new GpuFeatures(indirectCount, Extensions.Contains("VK_EXT_memory_budget"), fault, Extensions.Contains("VK_AMD_buffer_marker"));
        var kind = props.properties.deviceType switch
        {
            VkPhysicalDeviceType.DiscreteGpu => GpuKind.Discrete,
            VkPhysicalDeviceType.IntegratedGpu => GpuKind.Integrated,
            VkPhysicalDeviceType.VirtualGpu => GpuKind.Virtual,
            VkPhysicalDeviceType.Cpu => GpuKind.Cpu,
            _ => GpuKind.Other,
        };
        string driverText = $"{Marshal.PtrToStringUTF8((nint)driver.driverName)} {Marshal.PtrToStringUTF8((nint)driver.driverInfo)}".Trim();
        Info = new GpuAdapterInfo(index, Marshal.PtrToStringUTF8((nint)props.properties.deviceName) ?? "?", kind,
            $"{version.Major}.{version.Minor}.{version.Patch}", driverText, missing);
    }

    /// <summary>The features enabled on every card. <see cref="Lacking"/> asks for each of them (AdapterTests compares the two).</summary>
    internal static void Required(out VkPhysicalDeviceFeatures core, out VkPhysicalDeviceVulkan12Features f12, out VkPhysicalDeviceVulkan13Features f13)
    {
        core = new VkPhysicalDeviceFeatures { multiDrawIndirect = true, drawIndirectFirstInstance = true };
        f13 = new VkPhysicalDeviceVulkan13Features { dynamicRendering = true, synchronization2 = true };
        f12 = new VkPhysicalDeviceVulkan12Features
        {
            timelineSemaphore = true, bufferDeviceAddress = true, descriptorIndexing = true, runtimeDescriptorArray = true,
            descriptorBindingPartiallyBound = true, descriptorBindingSampledImageUpdateAfterBind = true, shaderSampledImageArrayNonUniformIndexing = true,
            descriptorBindingUpdateUnusedWhilePending = true,
        };
    }

    /// <summary>What of <see cref="Required"/> a card lacks, in words.</summary>
    internal static List<string> Lacking(in VkPhysicalDeviceFeatures core, in VkPhysicalDeviceVulkan12Features f12, in VkPhysicalDeviceVulkan13Features f13)
    {
        var missing = new List<string>();
        Need(core.multiDrawIndirect, "many draws in one indirect call");
        Need(core.drawIndirectFirstInstance, "a first instance in an indirect draw");
        Need(f13.dynamicRendering, "dynamic rendering");
        Need(f13.synchronization2, "synchronization2");
        Need(f12.timelineSemaphore, "timeline semaphores");
        Need(f12.bufferDeviceAddress, "buffer device address");
        Need(f12.descriptorIndexing && f12.runtimeDescriptorArray && f12.descriptorBindingPartiallyBound
            && f12.descriptorBindingSampledImageUpdateAfterBind && f12.descriptorBindingUpdateUnusedWhilePending && f12.shaderSampledImageArrayNonUniformIndexing, "descriptor indexing");
        return missing;

        void Need(bool has, string name) { if (!has) missing.Add(name); }
    }

    /// <summary>The card to use, or an error that names every card and what it lacks. Pure: tested without a card.</summary>
    public static int Choose(IReadOnlyList<GpuAdapterInfo> cards, int? wanted, GpuKind? kind)
    {
        string list = string.Concat(cards.Select(c => "\n  " + c));
        if (cards.Count == 0) throw new GpuUnavailableException(GpuInstance.DriverMissing);
        if (wanted is int index)
        {
            if (index < 0 || index >= cards.Count) throw new GpuUnavailableException($"There is no graphics card number {index}. The cards are:{list}");
            if (cards[index].Missing.Count > 0) throw new GpuUnavailableException(Lacks(cards[index]));
            return index;
        }
        GpuAdapterInfo? best = cards.Where(c => c.Missing.Count == 0 && (kind is null || c.Kind == kind)).MaxBy(c => Rank(c.Kind));
        if (best != null) return best.Index;
        if (kind == GpuKind.Cpu && cards.All(c => c.Kind != GpuKind.Cpu))
            throw new GpuUnavailableException($"The Vulkan driver that draws on the processor (llvmpipe) is missing: install mesa-vulkan-drivers. The cards are:{list}");
        var candidates = cards.Where(c => kind is null || c.Kind == kind).ToList();
        if (candidates.Count == 0) throw new GpuUnavailableException($"There is no graphics card of kind {kind}. The cards are:{list}");
        throw new GpuUnavailableException(candidates.Count == 1 ? Lacks(candidates[0]) : $"No graphics card has what the game needs:{list}");
    }

    static string Lacks(GpuAdapterInfo card) =>
        $"The graphics card {card.Name} (Vulkan {card.ApiVersion}, driver {card.Driver}) lacks: {string.Join(", ", card.Missing)}. Update its driver, or use a newer card.";

    static int Rank(GpuKind kind) => kind switch { GpuKind.Discrete => 4, GpuKind.Integrated => 3, GpuKind.Virtual => 2, GpuKind.Other => 1, _ => 0 };
}
