using System.Runtime.InteropServices;
using System.Text;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// The commands of the frame being recorded; valid from <see cref="GpuDevice.BeginFrame"/> to
/// <see cref="GpuDevice.EndFrame"/>. Everything drawn or computed is inside a named pass, which gives it a GPU time, a
/// label in RenderDoc and a line in the report of a lost device. What a pass declares (<see cref="GpuPass"/>) makes the barriers.
/// </summary>
public sealed unsafe class GpuCommands
{
    readonly GpuDevice _device;
    readonly VkDeviceApi _api;
    readonly GpuPass _pass;
    VkCommandBuffer _list;
    bool _open, _declaring, _inPass, _drawing, _piped, _pushed, _takesParameters;
    long _indices;

    internal GpuCommands(GpuDevice device) => (_device, _api, _pass) = (device, device.Api, new GpuPass(device, this));

    internal void Start(VkCommandBuffer list)
    {
        (_list, _open, _declaring, _inPass) = (list, true, false, false);
        VkDescriptorSet table = _device.Table;
        _api.vkCmdBindDescriptorSets(_list, VkPipelineBindPoint.Graphics, _device.PipelineLayout, 0, 1, &table, 0, null);
        _api.vkCmdBindDescriptorSets(_list, VkPipelineBindPoint.Compute, _device.PipelineLayout, 0, 1, &table, 0, null);
    }

    internal void Stop()
    {
        if (_inPass) throw new GpuException($"the pass '{_device.Slot.Passes[_device.Slot.PassCount - 1]}' was not ended");
        if (_declaring) throw new GpuException($"the pass '{_pass.Name}' was declared and never begun");
        _open = false;
    }

    /// <summary>
    /// Declares a pass: <c>commands.Pass("cubes").Color(picture, black).Depth(depth).Reads(rows).Begin()</c>, then its commands
    /// and <see cref="EndPass"/>.
    /// </summary>
    public GpuPass Pass(string name)
    {
        _device.OwnThread();
        if (!_open) throw new GpuException($"pass '{name}' outside a frame");
        if (_inPass) throw new GpuException($"pass '{name}' inside another pass");
        _declaring = true;
        return _pass.Restart(name);
    }

    internal bool Declaring => _declaring;

    internal void BetweenPasses(string call)
    {
        if (_inPass || _declaring) throw new GpuException($"{call} inside the pass '{_pass.Name}'");
    }

    internal void Begin(GpuPass pass)
    {
        _device.OwnThread();
        if (!_declaring) throw new GpuException($"Begin of pass '{pass.Name}' without Pass");
        (string name, bool drawing) = (pass.Name, pass.ColorTarget != null || pass.DepthTarget != null);
        if (drawing && pass.Uses.Exists(u => u.Use == GpuUse.ComputeWrite)) throw new GpuException($"pass '{name}' draws: it cannot write a buffer");
        FrameSlot slot = _device.Slot;
        if (slot.PassCount == FrameSlot.MaxPasses) throw new GpuException($"more than {FrameSlot.MaxPasses} passes in a frame");
        int index = slot.PassCount++;
        slot.Passes[index] = name;
        _device.Follow(_list, CollectionsMarshal.AsSpan(pass.Uses));
        (_declaring, _inPass, _drawing, _indices, _piped, _pushed) = (false, true, drawing, 0, false, false);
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
        _device.Mark(_list, slot, index, end: false);
        if (_device.HasPassTimes) _api.vkCmdWriteTimestamp2(_list, VkPipelineStageFlags2.TopOfPipe, slot.Clock, (uint)index * 2);
        if (drawing) BeginDrawing(pass);
    }

    void BeginDrawing(GpuPass pass)
    {
        TextureRecord? color = pass.ColorTarget, depth = pass.DepthTarget;
        TextureRecord size = color ?? depth!;
        var colorInfo = new VkRenderingAttachmentInfo
        {
            imageView = color?.View ?? default, imageLayout = VkImageLayout.ColorAttachmentOptimal, storeOp = VkAttachmentStoreOp.Store,
            loadOp = pass.ColorClear is null ? VkAttachmentLoadOp.Load : VkAttachmentLoadOp.Clear,
        };
        if (pass.ResolveTarget is { } single)
        {
            (colorInfo.resolveMode, colorInfo.resolveImageView, colorInfo.resolveImageLayout) = (VkResolveModeFlags.Average, single.View, VkImageLayout.ColorAttachmentOptimal);
            colorInfo.storeOp = VkAttachmentStoreOp.DontCare;
            color!.Ended = true;
        }
        if (pass.ColorClear is { } c) colorInfo.clearValue = new VkClearValue(c.X, c.Y, c.Z, c.W);
        var depthInfo = new VkRenderingAttachmentInfo
        {
            imageView = depth?.View ?? default, imageLayout = VkImageLayout.DepthStencilAttachmentOptimal, storeOp = VkAttachmentStoreOp.Store,
            loadOp = pass.DepthClear ? VkAttachmentLoadOp.Clear : VkAttachmentLoadOp.Load, clearValue = new VkClearValue(0f, 0u),
        };
        if (pass.DepthOnlyTested) (depthInfo.imageLayout, depthInfo.storeOp) = (VkImageLayout.DepthStencilReadOnlyOptimal, VkAttachmentStoreOp.None);
        if (pass.DepthResolveTarget is { } solid)
        {
            (depthInfo.resolveMode, depthInfo.resolveImageView, depthInfo.resolveImageLayout) = (_device.DepthResolve, solid.View, VkImageLayout.DepthStencilAttachmentOptimal);
            depthInfo.storeOp = VkAttachmentStoreOp.DontCare;
            depth!.Ended = true;
        }
        var area = new VkRect2D(0, 0, (uint)size.Width, (uint)size.Height);
        var info = new VkRenderingInfo
        {
            renderArea = area, layerCount = 1, colorAttachmentCount = color == null ? 0u : 1u, pColorAttachments = &colorInfo,
            pDepthAttachment = depth == null ? null : &depthInfo,
        };
        _api.vkCmdBeginRendering(_list, &info);
        _area = (size.Width, size.Height);
        var viewport = new VkViewport(0, 0, size.Width, size.Height, 0, 1);
        _api.vkCmdSetViewport(_list, 0, 1, &viewport);
        _api.vkCmdSetScissor(_list, 0, 1, &area);
    }

    /// <summary>The next draws reach only this part of the target, from its first corner: a scene drawn smaller than its targets.</summary>
    public void Area(int width, int height)
    {
        InPass("Area", drawing: true);
        TextureRecord target = _pass.ColorTarget ?? _pass.DepthTarget!;
        if (width < 1 || height < 1 || width > target.Width || height > target.Height)
            throw new GpuException($"Area in pass '{_pass.Name}': {width}x{height} of {target.Width}x{target.Height}");
        var viewport = new VkViewport(0, 0, width, height, 0, 1);
        var scissor = new VkRect2D(0, 0, (uint)width, (uint)height);
        _api.vkCmdSetViewport(_list, 0, 1, &viewport);
        _api.vkCmdSetScissor(_list, 0, 1, &scissor);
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

    /// <summary>The address shaders read this buffer by: only for the pass that declared to read or write it there, because no layer sees a use that hides behind an address.</summary>
    public ulong AddressOf(BufferHandle buffer) => Declared(_device.Get(buffer), "address", GpuUse.ShaderRead, GpuUse.ComputeWrite).Address;

    /// <summary>The number shaders read a target by (<see cref="GpuDevice.NumberOf(TextureHandle)"/>), in the pass that declared to read it.</summary>
    public uint NumberOf(TextureHandle texture) => Declared(_device.Get(texture), "number", GpuUse.Sampled).Number;

    /// <summary>Another use than those asked for does not count: its barrier does not order what a shader does.</summary>
    T Declared<T>(T record, string what, GpuUse asked, GpuUse? orAsked = null) where T : UsedRecord
    {
        if (!_inPass) InPass("the " + what + " of a resource"); // words only for a refusal: every pass asks several times a frame
        _device.OwnThread();
        GpuUse? declared = _pass.UseOf(record);
        if (declared == asked || (declared != null && declared == orAsked)) return record;
        throw new GpuException($"pass '{_pass.Name}' asks for the {what} of '{record.Name}', which it {(declared == null ? "does not declare" : $"declares as {declared}")}: it needs {asked}{(orAsked == null ? "" : $" or {orAsked}")}");
    }

    public void SetPipeline(PipelineHandle pipeline)
    {
        _device.OwnThread();
        PipelineRecord record = _device.Get(pipeline);
        if (!_inPass || _drawing == record.Compute) throw new GpuException($"pipeline '{record.Name}' does not fit this pass");
        if (_pass.DepthOnlyTested && record.Made is { Depth: true, DepthKept: false }) throw new GpuException($"pipeline '{record.Name}' writes depth, and the pass '{_pass.Name}' only tests it");
        _api.vkCmdBindPipeline(_list, BindPoint, record.Pipeline);
        (_piped, _takesParameters) = (true, record.TakesParameters);
    }

    /// <summary>The draws after it, in this pass, change only this part of the target. What lies outside the target is cut off.</summary>
    public void Scissor(int x, int y, int width, int height)
    {
        InPass("Scissor", drawing: true);
        int left = Math.Clamp(x, 0, _area.Width), top = Math.Clamp(y, 0, _area.Height);
        var area = new VkRect2D(left, top, (uint)(Math.Clamp(x + width, left, _area.Width) - left), (uint)(Math.Clamp(y + height, top, _area.Height) - top));
        _api.vkCmdSetScissor(_list, 0, 1, &area);
    }

    (int Width, int Height) _area;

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
        _pushed = true;
    }

    /// <summary>The card still holds the pipeline and the parameters of the pass before: drawing with them would be an accident. Within a pass the
    /// parameters stay when the pipeline changes.</summary>
    void HasPipeline(string call)
    {
        if (!_piped) throw new GpuException($"{call} in pass '{_pass.Name}' before SetPipeline");
        if (_takesParameters && !_pushed) throw new GpuException($"{call} in pass '{_pass.Name}' before Push");
    }

    /// <summary>A number below zero would reach the card as one of thousands of millions.</summary>
    void CanDraw(string call, int corners, int instances, int firstCorner = 0, int firstInstance = 0)
    {
        InPass(call, drawing: true);
        if (corners < 0 || instances < 0 || firstCorner < 0 || firstInstance < 0)
            throw new GpuException($"{call} in pass '{_pass.Name}': {corners} corners from {firstCorner}, {instances} instances from {firstInstance}: none can be below zero");
    }

    public void Draw(int vertices, int instances = 1)
    {
        CanDraw("Draw", vertices, instances);
        HasPipeline("Draw");
        _api.vkCmdDraw(_list, (uint)vertices, (uint)instances, 0, 0);
    }

    /// <summary>The corners of the next indexed draws of this pass, 32 bits each: a buffer it declared with <see cref="GpuPass.Indices"/>.</summary>
    public void BindIndices(BufferHandle buffer)
    {
        InPass("BindIndices", drawing: true);
        BufferRecord record = _device.Get(buffer);
        if (_pass.UseOf(record) != GpuUse.IndexInput) throw new GpuException($"pass '{_pass.Name}' takes its corners from '{record.Name}', which it does not declare as Indices");
        _api.vkCmdBindIndexBuffer(_list, record.Buffer, 0, VkIndexType.Uint32);
        _indices = record.Size / sizeof(uint);
    }

    /// <param name="firstInstance">Counts in gl_InstanceIndex: the row a shader reads first.</param>
    public void DrawIndexed(int indices, int instances = 1, int firstIndex = 0, int firstInstance = 0)
    {
        CanDraw("DrawIndexed", indices, instances, firstIndex, firstInstance);
        if ((long)firstIndex + indices > _indices) throw new GpuException($"DrawIndexed in pass '{_pass.Name}': corners {firstIndex} to {(long)firstIndex + indices} of {_indices}");
        HasPipeline("DrawIndexed");
        _api.vkCmdDrawIndexed(_list, (uint)indices, (uint)instances, (uint)firstIndex, 0, (uint)firstInstance);
    }

    /// <summary>
    /// One call for many indexed draws, whose numbers the card reads from rows <paramref name="first"/> onwards of a buffer declared with
    /// <see cref="GpuPass.Draws"/>. What the rows say cannot be checked here: a row past the corners bound is the caller's fault.
    /// </summary>
    public void DrawIndexedIndirect(BufferHandle draws, int first, int count)
    {
        InPass("DrawIndexedIndirect", drawing: true);
        BufferRecord record = _device.Get(draws);
        if (_pass.UseOf(record) != GpuUse.IndirectRead) throw new GpuException($"{InWords()} takes its draws from '{record.Name}', which it does not declare as Draws");
        if (_indices == 0) throw new GpuException($"{InWords()}: no corners bound (BindIndices)");
        if (first < 0 || count < 0 || ((long)first + count) * sizeof(IndexedDraw) > record.Size)
            throw new GpuException($"{InWords()}: draws {first} to {(long)first + count} of {record.Size / sizeof(IndexedDraw)}");
        if (count > _device.MaxIndirectDraws) throw new GpuException($"{InWords()}: {count} draws, the card takes {_device.MaxIndirectDraws} in one call");
        HasPipeline("DrawIndexedIndirect");
        _api.vkCmdDrawIndexedIndirect(_list, record.Buffer, (ulong)first * (ulong)sizeof(IndexedDraw), (uint)count, (uint)sizeof(IndexedDraw));

        string InWords() => $"DrawIndexedIndirect in pass '{_pass.Name}'"; // only for a refusal: every frame comes here
    }

    public void Dispatch(int x, int y = 1, int z = 1)
    {
        InPass("Dispatch", drawing: false);
        if (x < 0 || y < 0 || z < 0) throw new GpuException($"Dispatch in pass '{_pass.Name}': {x} x {y} x {z} groups: none can be below zero");
        HasPipeline("Dispatch");
        _api.vkCmdDispatch(_list, (uint)x, (uint)y, (uint)z);
    }
}
