using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>
/// What a pass does with a buffer or a texture. A barrier goes from one use to the next; the list of passes (VK3) will
/// derive the barriers from the same words.
/// </summary>
public enum GpuUse
{
    /// <summary>From: the content is thrown away, whatever used it is waited for.</summary>
    Undefined,
    ColorTarget,
    DepthTarget,

    /// <summary>A texture read with a sampler, in any shader.</summary>
    Sampled,

    /// <summary>A buffer read by its address, in any shader.</summary>
    ShaderRead,

    /// <summary>A buffer read and written by a compute shader.</summary>
    ComputeWrite,
    CopySource,
    CopyTarget,
    HostRead,

    /// <summary>A swapchain image, handed to the screen.</summary>
    Present,
}

public sealed unsafe partial class GpuDevice
{
    static (VkPipelineStageFlags2 Stage, VkAccessFlags2 Access, VkImageLayout Layout) Native(GpuUse use) => use switch
    {
        GpuUse.Undefined => (VkPipelineStageFlags2.AllCommands, VkAccessFlags2.MemoryRead | VkAccessFlags2.MemoryWrite, VkImageLayout.Undefined),
        GpuUse.ColorTarget => (VkPipelineStageFlags2.ColorAttachmentOutput, VkAccessFlags2.ColorAttachmentRead | VkAccessFlags2.ColorAttachmentWrite, VkImageLayout.ColorAttachmentOptimal),
        GpuUse.DepthTarget => (VkPipelineStageFlags2.EarlyFragmentTests | VkPipelineStageFlags2.LateFragmentTests,
            VkAccessFlags2.DepthStencilAttachmentRead | VkAccessFlags2.DepthStencilAttachmentWrite, VkImageLayout.DepthStencilAttachmentOptimal),
        GpuUse.Sampled => (AnyShader, VkAccessFlags2.ShaderSampledRead, VkImageLayout.ShaderReadOnlyOptimal),
        GpuUse.ShaderRead => (AnyShader, VkAccessFlags2.ShaderStorageRead, VkImageLayout.General),
        GpuUse.ComputeWrite => (VkPipelineStageFlags2.ComputeShader, VkAccessFlags2.ShaderStorageRead | VkAccessFlags2.ShaderStorageWrite, VkImageLayout.General),
        GpuUse.CopySource => (VkPipelineStageFlags2.Copy, VkAccessFlags2.TransferRead, VkImageLayout.TransferSrcOptimal),
        GpuUse.CopyTarget => (VkPipelineStageFlags2.Copy, VkAccessFlags2.TransferWrite, VkImageLayout.TransferDstOptimal),
        GpuUse.HostRead => (VkPipelineStageFlags2.Host, VkAccessFlags2.HostRead, VkImageLayout.General),
        GpuUse.Present => (VkPipelineStageFlags2.None, VkAccessFlags2.None, VkImageLayout.PresentSrcKHR),
        _ => throw new GpuException("unknown use " + use),
    };

    const VkPipelineStageFlags2 AnyShader = VkPipelineStageFlags2.VertexShader | VkPipelineStageFlags2.FragmentShader | VkPipelineStageFlags2.ComputeShader;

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
        var (a, b) = (Native(from), Native(to));
        var barrier = new VkImageMemoryBarrier2
        {
            srcStageMask = a.Stage, srcAccessMask = a.Access, oldLayout = a.Layout, dstStageMask = b.Stage, dstAccessMask = b.Access, newLayout = b.Layout,
            srcQueueFamilyIndex = Vulkan.VK_QUEUE_FAMILY_IGNORED, dstQueueFamilyIndex = Vulkan.VK_QUEUE_FAMILY_IGNORED,
            image = texture.Image, subresourceRange = new VkImageSubresourceRange(Aspect(texture.Format), (uint)mip, (uint)mips, 0, 1),
        };
        var info = new VkDependencyInfo { imageMemoryBarrierCount = 1, pImageMemoryBarriers = &barrier };
        Api.vkCmdPipelineBarrier2(list, &info);
    }
}
