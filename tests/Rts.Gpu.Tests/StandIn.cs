using System.Reflection;
using System.Runtime.InteropServices;
using Vortice.Vulkan;

namespace Rts.Gpu.Tests;

/// <summary>
/// Stands in for single functions of the driver, to give the answers a healthy one never gives. The binding keeps the address
/// of each function in a field of the device's (or the instance's) own table, `<c>name_ptr</c>`: a test puts its own there.
/// The table ends with its device, so nothing is put back. A stand-in must not throw: the call comes back through native code.
/// </summary>
internal static unsafe class StandIn
{
    public delegate VkResult Submit(nint queue, uint count, nint infos, ulong fence);
    public delegate VkResult Wait(nint queueOrDevice);
    public delegate VkResult Present(nint queue, nint info);
    public delegate VkResult Acquire(nint device, ulong chain, ulong timeout, ulong semaphore, ulong fence, nint image);
    public delegate VkResult Create(nint device, nint info, nint allocator, nint made);
    /// <summary>vkAllocateCommandBuffers and vkWaitSemaphores (the last is its time).</summary>
    public delegate VkResult WithInfo(nint device, nint info, nint last);
    public delegate VkResult Support(nint card, uint family, ulong surface, uint* supported);
    public delegate VkResult ListOfSurface(nint card, ulong surface, uint* count, nint list);
    public delegate void DestroySurface(nint instance, ulong surface, nint allocator);
    public delegate void Barriers(nint commands, nint info);
    public delegate void WriteTime(nint commands, ulong stage, ulong clock, uint query);

    static readonly List<Delegate> Kept = []; // the driver's table holds only the address

    /// <summary><paramref name="make"/> gets the driver's function and returns what stands in for it.</summary>
    public static void For<T>(object api, string function, Func<T, T> make) where T : Delegate
    {
        FieldInfo field = api.GetType().GetField(function + "_ptr") ?? throw new MissingFieldException(api.GetType().Name, function + "_ptr");
        T stand = make(Marshal.GetDelegateForFunctionPointer<T>((nint)((PFN_vkVoidFunction)field.GetValue(api)!).Value));
        Kept.Add(stand);
        field.SetValue(api, new PFN_vkVoidFunction((delegate* unmanaged<void>)Marshal.GetFunctionPointerForDelegate(stand)));
    }
}
