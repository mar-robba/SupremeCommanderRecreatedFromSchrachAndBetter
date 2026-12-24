using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// What the card does with a buffer or a texture. A barrier goes from one use to the next (<see cref="GpuDevice.Follow"/>).
/// </summary>
internal enum GpuUse
{
    /// <summary>Nothing was written yet. From: the content is thrown away, whatever used it is waited for.</summary>
    Undefined,
    ColorTarget,
    DepthTarget,

    /// <summary>Depth of 4 samples that its pass resolves, and what it is resolved into: the card does it where it writes colors, after the last test.</summary>
    DepthResolve,

    /// <summary>A texture read with a sampler, in any shader. A depth also by the test of a pass that writes none (<see cref="GpuPass.Behind"/>), at the same time.</summary>
    Sampled,

    /// <summary>A buffer read by its address, in any shader.</summary>
    ShaderRead,

    /// <summary>A buffer read and written by a compute shader.</summary>
    ComputeWrite,

    /// <summary>The corners of an indexed draw.</summary>
    IndexInput,

    /// <summary>The draws themselves: rows of <see cref="IndexedDraw"/> that an indirect call reads.</summary>
    IndirectRead,
    CopySource,
    CopyTarget,
    HostRead,

    /// <summary>A swapchain image, handed to the screen.</summary>
    Present,
}

public sealed unsafe partial class GpuDevice
{
    /// <summary>How a shader finds a texture: a depth in the one arrangement that the test may read at the same time.</summary>
    static VkImageLayout SampledLayout(GpuFormat format) => Aspect(format) == VkImageAspectFlags.Depth ? VkImageLayout.DepthStencilReadOnlyOptimal : VkImageLayout.ShaderReadOnlyOptimal;

    static (VkPipelineStageFlags2 Stage, VkAccessFlags2 Access, VkImageLayout Layout) Native(GpuUse use, GpuFormat format) => use == GpuUse.Sampled && Aspect(format) == VkImageAspectFlags.Depth
        ? (AnyShader | DepthTests, VkAccessFlags2.ShaderSampledRead | VkAccessFlags2.DepthStencilAttachmentRead, SampledLayout(format)) : Native(use);

    static (VkPipelineStageFlags2 Stage, VkAccessFlags2 Access, VkImageLayout Layout) Native(GpuUse use) => use switch
    {
        GpuUse.Undefined => (VkPipelineStageFlags2.AllCommands, VkAccessFlags2.MemoryRead | VkAccessFlags2.MemoryWrite, VkImageLayout.Undefined),
        GpuUse.ColorTarget => (VkPipelineStageFlags2.ColorAttachmentOutput, VkAccessFlags2.ColorAttachmentRead | VkAccessFlags2.ColorAttachmentWrite, VkImageLayout.ColorAttachmentOptimal),
        GpuUse.DepthTarget => (DepthTests, VkAccessFlags2.DepthStencilAttachmentRead | VkAccessFlags2.DepthStencilAttachmentWrite, VkImageLayout.DepthStencilAttachmentOptimal),
        GpuUse.DepthResolve => (DepthTests | VkPipelineStageFlags2.ColorAttachmentOutput,
            VkAccessFlags2.DepthStencilAttachmentRead | VkAccessFlags2.DepthStencilAttachmentWrite | VkAccessFlags2.ColorAttachmentRead | VkAccessFlags2.ColorAttachmentWrite,
            VkImageLayout.DepthStencilAttachmentOptimal),
        GpuUse.Sampled => (AnyShader, VkAccessFlags2.ShaderSampledRead, VkImageLayout.ShaderReadOnlyOptimal),
        GpuUse.ShaderRead => (AnyShader, VkAccessFlags2.ShaderStorageRead, VkImageLayout.General),
        GpuUse.ComputeWrite => (VkPipelineStageFlags2.ComputeShader, VkAccessFlags2.ShaderStorageRead | VkAccessFlags2.ShaderStorageWrite, VkImageLayout.General),
        GpuUse.IndexInput => (VkPipelineStageFlags2.IndexInput, VkAccessFlags2.IndexRead, VkImageLayout.General),
        GpuUse.IndirectRead => (VkPipelineStageFlags2.DrawIndirect, VkAccessFlags2.IndirectCommandRead, VkImageLayout.General),
        GpuUse.CopySource => (VkPipelineStageFlags2.Copy, VkAccessFlags2.TransferRead, VkImageLayout.TransferSrcOptimal),
        GpuUse.CopyTarget => (VkPipelineStageFlags2.Copy, VkAccessFlags2.TransferWrite, VkImageLayout.TransferDstOptimal),
        GpuUse.HostRead => (VkPipelineStageFlags2.Host, VkAccessFlags2.HostRead, VkImageLayout.General),
        GpuUse.Present => (VkPipelineStageFlags2.None, VkAccessFlags2.None, VkImageLayout.PresentSrcKHR),
        _ => throw new GpuException("unknown use " + use),
    };

    const VkPipelineStageFlags2 AnyShader = VkPipelineStageFlags2.VertexShader | VkPipelineStageFlags2.FragmentShader | VkPipelineStageFlags2.ComputeShader;
    const VkPipelineStageFlags2 DepthTests = VkPipelineStageFlags2.EarlyFragmentTests | VkPipelineStageFlags2.LateFragmentTests;

    /// <summary>
    /// The barriers between what used these resources last and what the next pass declares, in one call. The last use is the
    /// one of an earlier frame too: one queue. Reading again what is read already needs none.
    /// </summary>
    internal void Follow(VkCommandBuffer list, ReadOnlySpan<(UsedRecord Record, GpuUse Use, bool Discards)> uses)
    {
        var images = stackalloc VkImageMemoryBarrier2[uses.Length];
        uint count = 0;
        var memory = new VkMemoryBarrier2();
        foreach (var (record, use, discards) in uses)
        {
            GpuUse last = record.Last;
            if (last == use && use is GpuUse.Sampled or GpuUse.ShaderRead or GpuUse.IndexInput or GpuUse.IndirectRead) continue;
            if (record is TextureRecord texture)
            {
                images[count++] = Transition(texture, last, use, 0, texture.Mips, discards);
                texture.Ended = false;
            }
            else
            {
                var (a, b) = (Native(last), Native(use));
                memory.srcStageMask |= a.Stage;
                memory.srcAccessMask |= a.Access;
                memory.dstStageMask |= b.Stage;
                memory.dstAccessMask |= b.Access;
            }
            record.Last = use;
        }
        uint memories = memory.dstStageMask == 0 ? 0u : 1u;
        if (count + memories == 0) return;
        var info = new VkDependencyInfo { memoryBarrierCount = memories, pMemoryBarriers = &memory, imageMemoryBarrierCount = count, pImageMemoryBarriers = images };
        Api.vkCmdPipelineBarrier2(list, &info);
    }

    /// <summary>A barrier for buffers: a memory barrier, which costs drivers the same as one per buffer.</summary>
    internal void Order(VkCommandBuffer list, GpuUse from, GpuUse to)
    {
        var (a, b) = (Native(from), Native(to));
        var barrier = new VkMemoryBarrier2 { srcStageMask = a.Stage, srcAccessMask = a.Access, dstStageMask = b.Stage, dstAccessMask = b.Access };
        var info = new VkDependencyInfo { memoryBarrierCount = 1, pMemoryBarriers = &barrier };
        Api.vkCmdPipelineBarrier2(list, &info);
    }

    internal void ImageBarrier(VkCommandBuffer list, TextureRecord texture, GpuUse from, GpuUse to, int mip, int mips)
    {
        VkImageMemoryBarrier2 barrier = Transition(texture, from, to, mip, mips);
        var info = new VkDependencyInfo { imageMemoryBarrierCount = 1, pImageMemoryBarriers = &barrier };
        Api.vkCmdPipelineBarrier2(list, &info);
    }

    /// <param name="discards">What the texture holds is thrown away, its last use still waited for.</param>
    static VkImageMemoryBarrier2 Transition(TextureRecord texture, GpuUse from, GpuUse to, int mip, int mips, bool discards = false)
    {
        var (a, b) = (Native(from, texture.Format), Native(to, texture.Format));
        return new VkImageMemoryBarrier2
        {
            srcStageMask = a.Stage, srcAccessMask = a.Access, oldLayout = discards ? VkImageLayout.Undefined : a.Layout, dstStageMask = b.Stage, dstAccessMask = b.Access, newLayout = b.Layout,
            srcQueueFamilyIndex = Vulkan.VK_QUEUE_FAMILY_IGNORED, dstQueueFamilyIndex = Vulkan.VK_QUEUE_FAMILY_IGNORED,
            image = texture.Image, subresourceRange = new VkImageSubresourceRange(Aspect(texture.Format), (uint)mip, (uint)mips, 0, 1),
        };
    }
}
