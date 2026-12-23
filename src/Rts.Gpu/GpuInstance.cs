using System.Runtime.InteropServices;
using Vortice.Vulkan;
using static Vortice.Vulkan.Vulkan;

namespace Rts.Gpu;

/// <summary>The Vulkan loader, the instance, its validation messages and the list of cards. One per device.</summary>
internal sealed unsafe class GpuInstance : IDisposable
{
    const string ValidationLayer = "VK_LAYER_KHRONOS_validation";
    // "is missing: install <package of Ubuntu>": tools/test/check.py reads the package from these words.
    public const string ValidationPackage = "vulkan-validationlayers (Ubuntu) or the Vulkan SDK";
    public const string LoaderMissing = "Vulkan's loader (libvulkan.so.1, vulkan-1.dll) is missing: install libvulkan1 (Ubuntu) or update the graphics driver.";
    public const string DriverMissing = "No graphics card answers to Vulkan: its driver is missing: install mesa-vulkan-drivers (Ubuntu) or update the graphics driver.";

    public readonly VkInstance Handle;
    public readonly VkInstanceApi Api;
    public readonly bool HasDebugNames;
    public readonly bool Validating;

    readonly Action<GpuMessage>? _onMessage;
    readonly VkDebugUtilsMessengerEXT _messenger;
    GCHandle _self;

    public GpuInstance(GpuOptions options)
    {
        _onMessage = options.OnMessage;
        if (vkInitialize() != VkResult.Success)
            throw new GpuUnavailableException(LoaderMissing);

        Validating = options.Validation != GpuValidation.Off && LayerPresent(ValidationLayer);
        if (options.Validation == GpuValidation.Required && !Validating)
            throw new GpuException($"The Vulkan validation layer is missing: install {ValidationPackage}.");
        if (options.Validation == GpuValidation.IfPresent && !Validating)
            Say(GpuSeverity.Info, $"validation is off: install {ValidationPackage}");

        HashSet<string> present = Extensions(null);
        if (Validating) present.UnionWith(Extensions(ValidationLayer));
        var wanted = new List<string>(options.Surface?.InstanceExtensions ?? []);
        foreach (string name in wanted)
            if (!present.Contains(name))
                throw new GpuUnavailableException($"The graphics driver cannot draw to this window: {name} is missing.");
        HasDebugNames = present.Contains("VK_EXT_debug_utils");
        if (HasDebugNames) wanted.Add("VK_EXT_debug_utils");
        bool settings = Validating && present.Contains("VK_EXT_layer_settings");
        if (settings) wanted.Add("VK_EXT_layer_settings");

        fixed (byte* engine = "Rts.Gpu\0"u8, layer = "VK_LAYER_KHRONOS_validation\0"u8, sync = "validate_sync\0"u8,
            loadOp = "syncval_load_op_after_store_op_validation\0"u8)
        {
            var app = new VkApplicationInfo { pEngineName = engine, apiVersion = VkVersion.Version_1_3 };
            using var extensions = new VkStringArray(wanted);
            using var layers = new VkStringArray(Validating ? [ValidationLayer] : new List<string>());
            // Synchronization validation: a missing barrier is the most common Vulkan error, and its check is off by default; so
            // is the one between two passes on one target. No setting makes it follow a buffer read by its address.
            VkBool32 on = true;
            var checks = stackalloc VkLayerSettingEXT[2];
            checks[0] = new VkLayerSettingEXT { pLayerName = layer, pSettingName = sync, type = VkLayerSettingTypeEXT.Bool32, valueCount = 1, pValues = &on };
            checks[1] = checks[0] with { pSettingName = loadOp };
            var layerSettings = new VkLayerSettingsCreateInfoEXT { settingCount = 2, pSettings = checks };
            var messenger = MessengerInfo();
            layerSettings.pNext = &messenger;
            var info = new VkInstanceCreateInfo
            {
                pNext = settings ? &layerSettings : null,
                pApplicationInfo = &app,
                enabledExtensionCount = extensions.Length, ppEnabledExtensionNames = extensions,
                enabledLayerCount = layers.Length, ppEnabledLayerNames = layers,
            };
            VkResult result = vkCreateInstance(&info, out Handle);
            if (result != VkResult.Success)
            {
                if (_self.IsAllocated) _self.Free();
                // The loader's answer when it finds no driver at all.
                throw new GpuUnavailableException(result == VkResult.ErrorIncompatibleDriver ? DriverMissing : $"Vulkan did not start ({result}). Update the graphics driver.");
            }
            Api = new VkInstanceApi(Handle);
            if (HasDebugNames) Api.vkCreateDebugUtilsMessengerEXT(&messenger, out _messenger);
        }
    }

    /// <summary>Messages of other layers and of the loader are of type General: printed, never counted as our faults.</summary>
    VkDebugUtilsMessengerCreateInfoEXT MessengerInfo()
    {
        if (!_self.IsAllocated) _self = GCHandle.Alloc(this);
        return new VkDebugUtilsMessengerCreateInfoEXT
        {
            messageSeverity = VkDebugUtilsMessageSeverityFlagsEXT.Warning | VkDebugUtilsMessageSeverityFlagsEXT.Error,
            messageType = VkDebugUtilsMessageTypeFlagsEXT.General | VkDebugUtilsMessageTypeFlagsEXT.Validation | VkDebugUtilsMessageTypeFlagsEXT.Performance,
            pfnUserCallback = &OnNativeMessage,
            pUserData = (void*)GCHandle.ToIntPtr(_self),
        };
    }

    [UnmanagedCallersOnly]
    static uint OnNativeMessage(VkDebugUtilsMessageSeverityFlagsEXT severity, VkDebugUtilsMessageTypeFlagsEXT types,
        VkDebugUtilsMessengerCallbackDataEXT* data, void* user)
    {
        // An exception must not cross into the driver.
        try
        {
            var self = (GpuInstance)GCHandle.FromIntPtr((nint)user).Target!;
            bool error = (severity & VkDebugUtilsMessageSeverityFlagsEXT.Error) != 0;
            bool ours = (types & (VkDebugUtilsMessageTypeFlagsEXT.Validation | VkDebugUtilsMessageTypeFlagsEXT.Performance)) != 0;
            // The kind of fault (SYNC-HAZARD-..., VUID-...) is not in the text of the message.
            string id = Marshal.PtrToStringUTF8((nint)data->pMessageIdName) ?? "", text = $"{id}: {Marshal.PtrToStringUTF8((nint)data->pMessage)}";
            // The layer (1.4.341) takes syncval_load_op_after_store_op_validation and says it does not know it: its list is short of
            // that name. About settings, so no fault of the program; ValidationTests proves that the check works.
            ours &= id != "VALIDATION-SETTINGS";
            self._onMessage?.Invoke(new GpuMessage(error ? GpuSeverity.Error : GpuSeverity.Warning, ours, text));
        }
        catch (Exception e) { Console.Error.WriteLine("gpu message callback: " + e.Message); }
        return 0;
    }

    /// <summary>Never throws: a log that fails (a full disk) must hide neither a loss nor an end.</summary>
    public void Say(GpuSeverity severity, string text)
    {
        try { _onMessage?.Invoke(new GpuMessage(severity, false, text)); }
        catch (Exception e) { Console.Error.WriteLine("gpu message callback: " + e.Message); }
    }

    static bool LayerPresent(string name)
    {
        uint count = 0;
        vkEnumerateInstanceLayerProperties(&count, null);
        var layers = new VkLayerProperties[count];
        fixed (VkLayerProperties* p = layers)
        {
            vkEnumerateInstanceLayerProperties(&count, p);
            for (int i = 0; i < count; i++)
                if (Marshal.PtrToStringUTF8((nint)p[i].layerName) == name) return true;
        }
        return false;
    }

    static HashSet<string> Extensions(string? layer)
    {
        var names = new HashSet<string>();
        nint native = Marshal.StringToCoTaskMemUTF8(layer);
        uint count = 0;
        vkEnumerateInstanceExtensionProperties((byte*)native, &count, null);
        var found = new VkExtensionProperties[count];
        fixed (VkExtensionProperties* p = found)
        {
            vkEnumerateInstanceExtensionProperties((byte*)native, &count, p);
            for (int i = 0; i < count; i++) names.Add(Marshal.PtrToStringUTF8((nint)p[i].extensionName)!);
        }
        Marshal.FreeCoTaskMem(native);
        return names;
    }

    public List<GpuAdapter> Adapters()
    {
        uint count = 0;
        Api.vkEnumeratePhysicalDevices(&count, null);
        var devices = new VkPhysicalDevice[count];
        fixed (VkPhysicalDevice* p = devices) Api.vkEnumeratePhysicalDevices(&count, p);
        var list = new List<GpuAdapter>();
        for (int i = 0; i < count; i++) list.Add(new GpuAdapter(Api, devices[i], i));
        return list;
    }

    public void Dispose()
    {
        if (_messenger.IsNotNull) Api.vkDestroyDebugUtilsMessengerEXT(_messenger);
        Api.vkDestroyInstance();
        if (_self.IsAllocated) _self.Free();
    }
}
