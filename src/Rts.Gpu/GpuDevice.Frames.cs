using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>One command buffer with its pool. Free again when the timeline passes <see cref="DoneAt"/>.</summary>
internal sealed class CommandList
{
    public VkCommandPool Pool;
    public VkCommandBuffer Buffer;
    public ulong DoneAt;

    /// <summary>The uses its commands changed, with the use before: they never came to be if the list is not sent.</summary>
    readonly List<(UsedRecord Record, GpuUse Before)> _uses = [];

    public void Clear() => _uses.Clear();

    public void Use(UsedRecord record, GpuUse use)
    {
        _uses.Add((record, record.Last));
        record.Last = use;
    }

    public void Undo()
    {
        for (int i = _uses.Count - 1; i >= 0; i--) _uses[i].Record.Last = _uses[i].Before;
        _uses.Clear();
    }
}

/// <summary>What belongs to one of the frames in flight: its passes with their GPU clock.</summary>
internal sealed class FrameSlot
{
    public const int MaxPasses = 64;
    public int Index;
    public ulong DoneAt;
    public long Frame;
    public VkQueryPool Clock;
    public readonly string[] Passes = new string[MaxPasses];
    public int PassCount;

    /// <summary>Begun and not sent: <see cref="DoneAt"/> is still that of the frame before.</summary>
    public bool Open;
}

/// <summary>The time a pass took on the card, in a frame that is finished.</summary>
public readonly record struct GpuPassTime(string Pass, double Milliseconds);

/// <summary>
/// Frames. One timeline semaphore counts the submissions of the one queue; everything that must wait for the card
/// (a frame slot, a command list, a piece of the upload ring, a destroyed resource) keeps the number it waits for.
/// </summary>
public sealed unsafe partial class GpuDevice
{
    public const int FramesInFlight = 2;

    VkSemaphore _timeline;
    ulong _submitted, _completed;
    readonly List<CommandList> _lists = [];
    readonly FrameSlot[] _slots = new FrameSlot[FramesInFlight];
    readonly List<object> _dying = [];
    readonly Queue<(ulong DoneAt, object Record)> _dead = new();
    GpuCommands _commands = null!;
    CommandList? _frameList;
    readonly List<GpuPassTime> _times = [];

    /// <summary>Frames begun so far.</summary>
    public long FrameNumber { get; private set; }

    /// <summary>GPU time per pass of the last finished frame, in the order of its passes.</summary>
    public IReadOnlyList<GpuPassTime> PassTimes => _times;

    internal FrameSlot Slot => _slots[FrameNumber % FramesInFlight];
    internal bool InFrame => _frameList != null;

    /// <summary>Whether the card's queue has a clock: without one Vulkan forbids to write a time.</summary>
    internal bool HasPassTimes => _adapter.TimestampsValid;

    void StartFrames()
    {
        var type = new VkSemaphoreTypeCreateInfo { semaphoreType = VkSemaphoreType.Timeline };
        var info = new VkSemaphoreCreateInfo { pNext = &type };
        Check(Api.vkCreateSemaphore(&info, out _timeline), "vkCreateSemaphore");
        Name(VkObjectType.Semaphore, _timeline.Handle, "Rts.Gpu/timeline");
        for (int i = 0; i < FramesInFlight; i++)
        {
            var slot = _slots[i] = new FrameSlot { Index = i };
            var clock = new VkQueryPoolCreateInfo { queryType = VkQueryType.Timestamp, queryCount = FrameSlot.MaxPasses * 2 };
            Check(Api.vkCreateQueryPool(&clock, out slot.Clock), "vkCreateQueryPool");
        }
        _commands = new GpuCommands(this);
    }

    /// <summary>Starts a frame: waits for the one before the last, frees what no frame uses any more, reads its GPU times.</summary>
    public GpuCommands BeginFrame()
    {
        Enter();
        if (_frameList != null) throw new GpuException("BeginFrame twice without EndFrame");
        FrameNumber++;
        FrameSlot slot = Slot;
        WaitFor(slot.DoneAt);
        ReadTimes(slot);
        Collect();
        slot.PassCount = 0;
        slot.Frame = FrameNumber;
        slot.Open = true;
        _frameList = RentList("frame");
        Api.vkCmdResetQueryPool(_frameList.Buffer, slot.Clock, 0, FrameSlot.MaxPasses * 2);
        _commands.Start(_frameList);
        return _commands;
    }

    /// <summary>
    /// Sends the frame: first what was uploaded since the last one, then its passes. With a swapchain whose
    /// <see cref="GpuSwapchain.Acquire"/> gave an image, shows it.
    /// </summary>
    public void EndFrame(GpuSwapchain? swapchain = null)
    {
        Enter();
        CommandList frame = _frameList ?? throw new GpuException("EndFrame without BeginFrame");
        _commands.Stop();
        _frameList = null;
        bool shows = swapchain is { HasImage: true };
        if (shows) Follow(frame, [(Get(swapchain!.Image), GpuUse.Present, false)]);
        Submit(TakeUploads(), frame, shows ? swapchain!.ImageReady : default, shows ? swapchain!.DrawingDone : default);
        (Slot.DoneAt, Slot.Open) = (_submitted, false);
        if (shows) swapchain!.Present(_queue);
    }

    /// <summary>Waits until the card has nothing left to do, and frees what was destroyed.</summary>
    public void WaitIdle()
    {
        Enter();
        if (_frameList != null) throw new GpuException("WaitIdle inside a frame");
        FlushUploads();
        WaitFor(_submitted);
        MarkDead();
        Collect();
    }

    CommandList RentList(string name)
    {
        CommandList? list = _lists.Find(l => l.DoneAt <= _completed);
        if (list == null)
        {
            list = new CommandList { DoneAt = ulong.MaxValue }; // not free before it is whole
            var info = new VkCommandPoolCreateInfo { flags = VkCommandPoolCreateFlags.Transient, queueFamilyIndex = _adapter.QueueFamily };
            Check(Api.vkCreateCommandPool(&info, out list.Pool), "vkCreateCommandPool");
            _lists.Add(list);
            Check(Api.vkAllocateCommandBuffer(list.Pool, out list.Buffer), "vkAllocateCommandBuffers");
        }
        else Check(Api.vkResetCommandPool(list.Pool, 0), "vkResetCommandPool");
        list.DoneAt = ulong.MaxValue;
        list.Clear();
        Name(VkObjectType.CommandBuffer, (ulong)list.Buffer.Handle, name);
        var begin = new VkCommandBufferBeginInfo { flags = VkCommandBufferUsageFlags.OneTimeSubmit };
        Check(Api.vkBeginCommandBuffer(list.Buffer, &begin), "vkBeginCommandBuffer");
        return list;
    }

    void Submit(CommandList? first, CommandList? second, VkSemaphore wait = default, VkSemaphore signal = default)
    {
        var buffers = stackalloc VkCommandBufferSubmitInfo[2];
        uint count = 0;
        foreach (CommandList? list in (ReadOnlySpan<CommandList?>)[first, second])
        {
            if (list == null) continue;
            Check(Api.vkEndCommandBuffer(list.Buffer), "vkEndCommandBuffer");
            buffers[count++] = new VkCommandBufferSubmitInfo { commandBuffer = list.Buffer };
        }
        ulong value = _submitted + 1;
        var signals = stackalloc VkSemaphoreSubmitInfo[2];
        signals[0] = new VkSemaphoreSubmitInfo { semaphore = _timeline, value = value, stageMask = VkPipelineStageFlags2.AllCommands };
        signals[1] = new VkSemaphoreSubmitInfo { semaphore = signal, stageMask = VkPipelineStageFlags2.AllCommands };
        var waits = new VkSemaphoreSubmitInfo { semaphore = wait, stageMask = VkPipelineStageFlags2.AllCommands };
        var info = new VkSubmitInfo2
        {
            waitSemaphoreInfoCount = wait.IsNull ? 0u : 1u, pWaitSemaphoreInfos = &waits,
            commandBufferInfoCount = count, pCommandBufferInfos = buffers,
            signalSemaphoreInfoCount = signal.IsNull ? 1u : 2u, pSignalSemaphoreInfos = signals,
        };
        VkResult sent = _simulatedLoss ? VkResult.ErrorDeviceLost : Api.vkQueueSubmit2(_queue, 1, &info, VkFence.Null);
        if (sent != VkResult.Success)
        {
            second?.Undo();
            first?.Undo();
        }
        Check(sent, "vkQueueSubmit2");
        _submitted = value;
        if (first != null) first.DoneAt = value;
        if (second != null) second.DoneAt = value;
        // A frame being recorded may still name what was destroyed: then it waits for that frame's own submission.
        if (_frameList == null) MarkDead();
    }

    void MarkDead()
    {
        foreach (object record in _dying) _dead.Enqueue((_submitted, record));
        _dying.Clear();
    }

    void Collect()
    {
        while (_dead.TryPeek(out var next) && next.DoneAt <= _completed) Free(_dead.Dequeue().Record);
    }

    /// <summary>Waits for a submission. No answer within <see cref="HangSeconds"/> is a lost device, not a freeze.</summary>
    void WaitFor(ulong value)
    {
        if (value <= _completed) return;
        VkSemaphore timeline = _timeline;
        var info = new VkSemaphoreWaitInfo { semaphoreCount = 1, pSemaphores = &timeline, pValues = &value };
        VkResult result = Api.vkWaitSemaphores(&info, (ulong)(HangSeconds * 1e9));
        ulong completed;
        if (result == VkResult.Timeout)
        {
            // What did end is no suspect. Only a silent card is asked: one that is lost may signal everything.
            if (Api.vkGetSemaphoreCounterValue(_timeline, &completed) == VkResult.Success && completed <= _submitted) _completed = completed;
            Lose($"the card did not answer for {HangSeconds:0.##} seconds", hung: true);
        }
        Check(result, "vkWaitSemaphores");
        Check(Api.vkGetSemaphoreCounterValue(_timeline, &completed), "vkGetSemaphoreCounterValue");
        // A driver that lost the device may signal everything, with a number never submitted, before any call says so.
        if (completed > _submitted) Lose("the timeline passed what was submitted", hung: false);
        _completed = completed;
    }

    /// <summary>
    /// Whether the card ended what was sent, within <see cref="HangSeconds"/>. Asked before every wait of Vulkan that has no
    /// limit of its own (queue, device), or a silent card would freeze the program there. Does not throw: the failure is
    /// reported, and a wait that failed is no answer.
    /// </summary>
    bool Answers()
    {
        if (LostReport == null)
        {
            try { WaitFor(_submitted); }
            catch (GpuDeviceLostException) { }
            catch (GpuException e)
            {
                _instance.Say(GpuSeverity.Error, e.Message);
                return false;
            }
        }
        return !_hung;
    }

    void ReadTimes(FrameSlot slot)
    {
        _times.Clear();
        if (slot.PassCount == 0 || !HasPassTimes) return;
        ulong* ticks = stackalloc ulong[FrameSlot.MaxPasses * 2];
        uint queries = (uint)slot.PassCount * 2;
        VkResult result = Api.vkGetQueryPoolResults(slot.Clock, 0, queries, queries * sizeof(ulong), ticks, sizeof(ulong), VkQueryResultFlags.Bit64);
        if (result == VkResult.NotReady) return;
        Check(result, "vkGetQueryPoolResults");
        for (int i = 0; i < slot.PassCount; i++)
            _times.Add(new GpuPassTime(slot.Passes[i], (ticks[i * 2 + 1] - ticks[i * 2]) * (double)_adapter.Limits.timestampPeriod / 1e6));
    }

    void EndFrames()
    {
        foreach (object record in _dying) Free(record);
        while (_dead.TryDequeue(out var dead)) Free(dead.Record);
        foreach (CommandList list in _lists) Api.vkDestroyCommandPool(list.Pool);
        foreach (FrameSlot? slot in _slots)
        {
            if (slot == null) continue;
            Api.vkDestroyQueryPool(slot.Clock);
        }
        Api.vkDestroySemaphore(_timeline);
    }
}
