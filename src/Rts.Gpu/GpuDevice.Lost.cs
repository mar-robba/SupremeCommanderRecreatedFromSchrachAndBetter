using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// The loss of the device: an ending, not a freeze. Every result of the driver passes through <see cref="Check"/>; the
/// first loss writes the report, raises <see cref="Lost"/> once and throws <see cref="GpuDeviceLostException"/>, and every
/// later call throws it too.
/// </summary>
public sealed unsafe partial class GpuDevice
{
    const int MaxBreadcrumbs = 64;
    readonly (string? What, long Detail, long Ticks)[] _breadcrumbs = new (string?, long, long)[MaxBreadcrumbs];
    int _nextBreadcrumb;
    BufferRecord? _markers;
    bool _simulatedLoss, _hung;

    /// <summary>The report, once the device is lost.</summary>
    public GpuLostReport? LostReport { get; private set; }

    /// <summary>Raised once, on the thread that noticed, before the exception: the place to write the report and save the game.</summary>
    public event Action<GpuLostReport>? Lost;

    /// <summary>How long the card may stay silent before it counts as lost.</summary>
    public double HangSeconds { get; set; } = 20;

    internal bool HasDebugNames => _instance.HasDebugNames;

    /// <summary>Remembers an event for the report. Constant text: called often.</summary>
    public void Breadcrumb(string what, long detail = 0)
    {
        _breadcrumbs[_nextBreadcrumb] = (what, detail, Stopwatch.GetTimestamp());
        _nextBreadcrumb = (_nextBreadcrumb + 1) % MaxBreadcrumbs;
    }

    /// <summary>For tests and the laboratory: the next submission is not sent, and answers as a lost card does.</summary>
    public void SimulateLoss() => _simulatedLoss = true;

    /// <summary>For tests: counts work that was never sent, so every later wait finds a card that does not answer.</summary>
    internal void SimulateHang() => _submitted++;

    internal void ThrowIfLost()
    {
        if (LostReport != null) throw new GpuDeviceLostException(LostReport);
    }

    internal void Check(VkResult result, string call)
    {
        if (result >= VkResult.Success) return;
        if (result == VkResult.ErrorDeviceLost) Lose($"{call} answered that the device is lost", hung: false);
        throw new GpuException($"{call}: {result}");
    }

    void Lose(string reason, bool hung)
    {
        ThrowIfLost();
        _hung = hung;
        LostReport = new GpuLostReport(reason, Adapter, hung || _simulatedLoss ? null : ReadFault(), FrameNumber, UnfinishedPasses(), MemoryByOwner(), RecentBreadcrumbs());
        _instance.Say(GpuSeverity.Error, LostReport.ToText());
        Lost?.Invoke(LostReport);
        throw new GpuDeviceLostException(LostReport);
    }

    List<string> RecentBreadcrumbs()
    {
        var list = new List<string>();
        for (int i = 0; i < MaxBreadcrumbs; i++)
        {
            var (what, detail, ticks) = _breadcrumbs[(_nextBreadcrumb + i) % MaxBreadcrumbs];
            if (what != null) list.Add($"{Stopwatch.GetElapsedTime(ticks).TotalMilliseconds:0} ms before: {what} {detail}");
        }
        return list;
    }

    List<GpuLostPass> UnfinishedPasses()
    {
        var list = new List<GpuLostPass>();
        if (_markers != null) Vma.vmaInvalidateAllocation(_allocator, _markers.Allocation, 0, (ulong)_markers.Size);
        foreach (FrameSlot slot in _slots.OrderBy(s => s.Frame))
        {
            // The frame whose submission failed has no number yet: DoneAt is still that of the slot's frame before.
            bool finished = slot.DoneAt <= _completed && slot.Frame != FrameNumber;
            for (int i = 0; i < slot.PassCount && !finished; i++)
            {
                uint* mark = _markers == null ? null : (uint*)_markers.Mapped + MarkIndex(slot, i);
                list.Add(new GpuLostPass(slot.Frame, slot.Passes[i], mark == null ? GpuPassState.Unknown : GpuLostReport.StateOf((uint)slot.Frame, mark[0], mark[1])));
            }
        }
        return list;
    }

    static int MarkIndex(FrameSlot slot, int pass) => (slot.Index * FrameSlot.MaxPasses + pass) * 2;

    /// <summary>The card writes the frame's number into system memory where a pass starts and ends, when it can.</summary>
    internal void Mark(VkCommandBuffer list, FrameSlot slot, int pass, bool end)
    {
        if (!Features.PassMarkers) return;
        _markers ??= MakeBuffer("Rts.Gpu", "pass markers", FramesInFlight * FrameSlot.MaxPasses * 2 * sizeof(uint), VmaAllocationCreateFlags.HostAccessRandom);
        Api.vkCmdWriteBufferMarker2AMD(list, end ? VkPipelineStageFlags2.BottomOfPipe : VkPipelineStageFlags2.TopOfPipe, _markers.Buffer,
            (ulong)(MarkIndex(slot, pass) + (end ? 1 : 0)) * sizeof(uint), (uint)slot.Frame);
    }

    string? ReadFault()
    {
        if (!Features.FaultReport) return null;
        var counts = new VkDeviceFaultCountsEXT();
        if (Api.vkGetDeviceFaultInfoEXT(&counts, null) < VkResult.Success) return null;
        counts.addressInfoCount = counts.vendorInfoCount = 0;
        counts.vendorBinarySize = 0;
        var info = new VkDeviceFaultInfoEXT();
        return Api.vkGetDeviceFaultInfoEXT(&counts, &info) < VkResult.Success ? null : Marshal.PtrToStringUTF8((nint)info.description);
    }
}
