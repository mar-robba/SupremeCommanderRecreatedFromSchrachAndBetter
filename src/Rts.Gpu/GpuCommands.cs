using System.Numerics;
using System.Text;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// The commands of the frame being recorded; valid from <see cref="GpuDevice.BeginFrame"/> to
/// <see cref="GpuDevice.EndFrame"/>. Everything drawn or computed is inside a named pass, which gives it a GPU time, a
/// label in RenderDoc and a line in the report of a lost device. Barriers are explicit and stand between passes.
/// </summary>
public sealed unsafe class GpuCommands
{
    readonly GpuDevice _device;
    readonly VkDeviceApi _api;
    VkCommandBuffer _list;
    bool _open, _inPass, _drawing;

    internal GpuCommands(GpuDevice device) => (_device, _api) = (device, device.Api);

    internal void Start(VkCommandBuffer list) => (_list, _open, _inPass) = (list, true, false);

    internal void Stop()
    {
        if (_inPass) throw new GpuException($"the pass '{_device.Slot.Passes[_device.Slot.PassCount - 1]}' was not ended");
        _open = false;
    }

    /// <summary>
    /// A pass that draws. A null clear keeps what the target holds. Depth is reversed: cleared to 0 (far), nearer is
    /// greater. The targets must be in use ColorTarget and DepthTarget.
    /// </summary>
    public void BeginPass(string name, TextureHandle color, Vector4? clear, TextureHandle depth = default, bool clearDepth = true)
    {
        TextureRecord target = _device.Get(color);
        TextureRecord? depthTarget = depth.IsValid ? _device.Get(depth) : null;
        Begin(name, drawing: true);
        var colorInfo = new VkRenderingAttachmentInfo
        {
            imageView = target.View, imageLayout = VkImageLayout.ColorAttachmentOptimal, storeOp = VkAttachmentStoreOp.Store,
            loadOp = clear is null ? VkAttachmentLoadOp.Load : VkAttachmentLoadOp.Clear,
        };
        if (clear is { } c) colorInfo.clearValue = new VkClearValue(c.X, c.Y, c.Z, c.W);
        var depthInfo = new VkRenderingAttachmentInfo
        {
            imageView = depthTarget?.View ?? default, imageLayout = VkImageLayout.DepthStencilAttachmentOptimal, storeOp = VkAttachmentStoreOp.Store,
            loadOp = clearDepth ? VkAttachmentLoadOp.Clear : VkAttachmentLoadOp.Load, clearValue = new VkClearValue(0f, 0u),
        };
        var area = new VkRect2D(0, 0, (uint)target.Width, (uint)target.Height);
        var info = new VkRenderingInfo
        {
            renderArea = area, layerCount = 1, colorAttachmentCount = 1, pColorAttachments = &colorInfo,
            pDepthAttachment = depthTarget == null ? null : &depthInfo,
        };
        _api.vkCmdBeginRendering(_list, &info);
        var viewport = new VkViewport(0, 0, target.Width, target.Height, 0, 1);
        _api.vkCmdSetViewport(_list, 0, 1, &viewport);
        _api.vkCmdSetScissor(_list, 0, 1, &area);
    }

    /// <summary>A pass that computes or copies.</summary>
    public void BeginCompute(string name) => Begin(name, drawing: false);

    void Begin(string name, bool drawing)
    {
        _device.OwnThread();
        if (!_open) throw new GpuException($"pass '{name}' outside a frame");
        if (_inPass) throw new GpuException($"pass '{name}' inside another pass");
        FrameSlot slot = _device.Slot;
        if (slot.PassCount == FrameSlot.MaxPasses) throw new GpuException($"more than {FrameSlot.MaxPasses} passes in a frame");
        int pass = slot.PassCount++;
        slot.Passes[pass] = name;
        (_inPass, _drawing) = (true, drawing);
        if (_device.HasDebugNames)
        {
            Span<byte> text = stackalloc byte[Encoding.UTF8.GetMaxByteCount(name.Length) + 1];
            text[Encoding.UTF8.GetBytes(name, text)] = 0;
            fixed (byte* p = text)
            {
                var label = new VkDebugUtilsLabelEXT { pLabelName = p };
                _device.InstanceApi.vkCmdBeginDebugUtilsLabelEXT(_list, &label);
            }
        }
        _device.Mark(_list, slot, pass, end: false);
        if (_device.HasPassTimes) _api.vkCmdWriteTimestamp2(_list, VkPipelineStageFlags2.TopOfPipe, slot.Clock, (uint)pass * 2);
    }

    public void EndPass()
    {
        _device.OwnThread();
        if (!_inPass) throw new GpuException("EndPass without a pass");
        if (_drawing) _api.vkCmdEndRendering(_list);
        FrameSlot slot = _device.Slot;
        int pass = slot.PassCount - 1;
        if (_device.HasPassTimes) _api.vkCmdWriteTimestamp2(_list, VkPipelineStageFlags2.BottomOfPipe, slot.Clock, (uint)pass * 2 + 1);
        _device.Mark(_list, slot, pass, end: true);
        if (_device.HasDebugNames) _device.InstanceApi.vkCmdEndDebugUtilsLabelEXT(_list);
        _inPass = false;
    }

    public void Barrier(TextureHandle texture, GpuUse from, GpuUse to)
    {
        NotDrawing();
        TextureRecord record = _device.Get(texture);
        _device.ImageBarrier(_list, record, from, to, 0, record.Mips);
    }

    public void Barrier(BufferHandle buffer, GpuUse from, GpuUse to)
    {
        NotDrawing();
        _device.Get(buffer);
        _device.Order(_list, from, to);
    }

    void NotDrawing()
    {
        _device.OwnThread();
        if (!_open || (_inPass && _drawing)) throw new GpuException("a barrier stands between passes, inside a frame");
    }

    public void SetPipeline(PipelineHandle pipeline)
    {
        _device.OwnThread();
        PipelineRecord record = _device.Get(pipeline);
        if (!_inPass || _drawing == record.Compute) throw new GpuException($"pipeline '{record.Name}' does not fit this pass");
        _api.vkCmdBindPipeline(_list, BindPoint, record.Pipeline);
    }

    VkPipelineBindPoint BindPoint => _drawing ? VkPipelineBindPoint.Graphics : VkPipelineBindPoint.Compute;

    /// <summary>What <paramref name="call"/> needs: a pass, and for a draw or a dispatch one of its own kind.</summary>
    void InPass(string call, bool? drawing = null)
    {
        _device.OwnThread();
        if (!_inPass) throw new GpuException($"{call} outside a pass");
        if (drawing is { } kind && kind != _drawing) throw new GpuException($"{call} in a pass that {(_drawing ? "draws" : "computes")}");
    }

    /// <summary>The parameters of the next draw or dispatch, at most 128 bytes: numbers and buffer addresses.</summary>
    public void Push<T>(in T parameters) where T : unmanaged
    {
        InPass("Push");
        if (sizeof(T) > GpuDevice.MaxPushBytes || sizeof(T) % 4 != 0) throw new GpuException($"{typeof(T).Name} has {sizeof(T)} bytes: at most {GpuDevice.MaxPushBytes}, multiple of 4");
        fixed (T* p = &parameters)
            _api.vkCmdPushConstants(_list, _device.PipelineLayout, GpuDevice.AllStages, 0, (uint)sizeof(T), p);
    }

    /// <summary>One texture for the current pipeline. For VK2's samples only: VK3's table of textures by number replaces it.</summary>
    public void BindTexture(TextureHandle texture, SamplerHandle sampler)
    {
        InPass("BindTexture");
        _device.BindTexture(_list, BindPoint, _device.Get(texture), _device.Get(sampler));
    }

    public void Draw(int vertices, int instances = 1)
    {
        InPass("Draw", drawing: true);
        _api.vkCmdDraw(_list, (uint)vertices, (uint)instances, 0, 0);
    }

    public void Dispatch(int x, int y = 1, int z = 1)
    {
        InPass("Dispatch", drawing: false);
        _api.vkCmdDispatch(_list, (uint)x, (uint)y, (uint)z);
    }
}
