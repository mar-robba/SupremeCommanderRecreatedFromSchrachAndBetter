using Vortice.Vulkan;
using static Vortice.Vulkan.VkAccessFlags2;
using static Vortice.Vulkan.VkPipelineStageFlags2;

namespace Rts.Gpu.Tests;

/// <summary>
/// The barrier each pair of uses gets, as the driver receives it. The validation layer is on but cannot replace this: it
/// does not see a buffer that is reached by its address.
/// </summary>
public class BarrierTests
{
    const VkPipelineStageFlags2 Shaders = VertexShader | FragmentShader | ComputeShader, Tested = EarlyFragmentTests | LateFragmentTests;
    const VkAccessFlags2 Written = ShaderStorageRead | ShaderStorageWrite, Drawn = ColorAttachmentRead | ColorAttachmentWrite, Depths = DepthStencilAttachmentRead | DepthStencilAttachmentWrite;

    const VkImageLayout nothing = VkImageLayout.Undefined, target = VkImageLayout.ColorAttachmentOptimal, sampled = VkImageLayout.ShaderReadOnlyOptimal, depth = VkImageLayout.DepthStencilAttachmentOptimal, depthRead = VkImageLayout.DepthStencilReadOnlyOptimal;

    /// <summary>The barriers the device records from here on, each as <see cref="Text"/>.</summary>
    static unsafe List<string> Listen(GpuDevice device)
    {
        var seen = new List<string>();
        StandIn.For<StandIn.Barriers>(device.Api, "vkCmdPipelineBarrier2", real => (list, info) =>
        {
            var all = (VkDependencyInfo*)info;
            for (int i = 0; i < all->memoryBarrierCount; i++) seen.Add(Text(all->pMemoryBarriers[i].srcStageMask, all->pMemoryBarriers[i].srcAccessMask, all->pMemoryBarriers[i].dstStageMask, all->pMemoryBarriers[i].dstAccessMask));
            for (int i = 0; i < all->imageMemoryBarrierCount; i++)
            {
                VkImageMemoryBarrier2 b = all->pImageMemoryBarriers[i];
                seen.Add(Text(b.srcStageMask, b.srcAccessMask, b.dstStageMask, b.dstAccessMask, b.oldLayout, b.newLayout));
            }
            real(list, info);
        });
        return seen;
    }

    [Fact]
    public void EachUseWaitsForTheOneBefore() => CpuDevice.Run(device =>
    {
        List<string> seen = Listen(device);
        BufferHandle rows = device.CreateBuffer("test", "rows", 64);
        TextureHandle picture = device.CreateTexture("test", "picture", 8, 8, GpuFormat.Rgba16F, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        TextureHandle far = device.CreateTexture("test", "far", 8, 8, GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        GpuCommands commands = device.BeginFrame();
        void Pass(string what, Func<GpuPass, GpuPass> declare, params string[] barriers)
        {
            seen.Clear();
            declare(commands.Pass(what)).Begin();
            commands.EndPass();
            Assert.True(barriers.SequenceEqual(seen), $"{what}: {string.Join(" and ", seen)}");
        }
        string toSampled = Text(ColorAttachmentOutput, Drawn, Shaders, ShaderSampledRead, target, sampled);
        Pass("first write", p => p.Writes(rows), Text(AllCommands, MemoryRead | MemoryWrite, ComputeShader, Written));
        Pass("write -> write", p => p.Writes(rows), Text(ComputeShader, Written, ComputeShader, Written));
        Pass("write -> read", p => p.Reads(rows), Text(ComputeShader, Written, Shaders, ShaderStorageRead));
        Pass("read -> read", p => p.Reads(rows));
        Pass("read -> write", p => p.Writes(rows), Text(Shaders, ShaderStorageRead, ComputeShader, Written));
        Pass("write -> corners", p => p.Indices(rows), Text(ComputeShader, Written, IndexInput, IndexRead));
        Pass("corners -> corners", p => p.Indices(rows));
        Pass("corners -> write", p => p.Writes(rows), Text(IndexInput, IndexRead, ComputeShader, Written));
        Pass("write -> draws", p => p.Draws(rows), Text(ComputeShader, Written, DrawIndirect, IndirectCommandRead));
        Pass("draws -> draws", p => p.Draws(rows));
        Pass("draws -> read", p => p.Reads(rows), Text(DrawIndirect, IndirectCommandRead, Shaders, ShaderStorageRead));
        Pass("read -> draws", p => p.Draws(rows), Text(Shaders, ShaderStorageRead, DrawIndirect, IndirectCommandRead));
        Pass("draws -> write", p => p.Writes(rows), Text(DrawIndirect, IndirectCommandRead, ComputeShader, Written));
        Pass("first target", p => p.Color(picture, System.Numerics.Vector4.One), Text(AllCommands, MemoryRead | MemoryWrite, ColorAttachmentOutput, Drawn, nothing, target));
        Pass("target -> target, kept", p => p.Color(picture, null), Text(ColorAttachmentOutput, Drawn, ColorAttachmentOutput, Drawn, target, target));
        Pass("target -> sampled", p => p.Reads(picture), toSampled);
        Pass("sampled -> sampled", p => p.Reads(picture));
        Pass("sampled -> target, kept", p => p.Color(picture, null), Text(Shaders, ShaderSampledRead, ColorAttachmentOutput, Drawn, sampled, target));
        Pass("first depth", p => p.Depth(far), Text(AllCommands, MemoryRead | MemoryWrite, Tested, Depths, nothing, depth));
        Pass("depth -> depth, kept", p => p.Depth(far, clear: false), Text(Tested, Depths, Tested, Depths, depth, depth));
        Pass("depth -> sampled", p => p.Reads(far), Text(Tested, Depths, Shaders | Tested, ShaderSampledRead | DepthStencilAttachmentRead, depth, depthRead));
        Pass("sampled -> depth, kept", p => p.Depth(far, clear: false), Text(Shaders | Tested, ShaderSampledRead | DepthStencilAttachmentRead, Tested, Depths, depthRead, depth));
        device.EndFrame();
        commands = device.BeginFrame();
        Pass("both, after the frame before", p => p.Reads(rows).Reads(picture), Text(ComputeShader, Written, Shaders, ShaderStorageRead), toSampled);
        Pass("sampled -> target, cleared", p => p.Color(picture, System.Numerics.Vector4.Zero), Text(Shaders, ShaderSampledRead, ColorAttachmentOutput, Drawn, nothing, target));
        TextureHandle many = device.CreateTarget("test", "many", GpuFormat.Depth32, GpuTextureUse.DepthTarget, samples: 4), solid = device.CreateTarget("test", "solid", GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        string made = Text(AllCommands, MemoryRead | MemoryWrite, Tested | ColorAttachmentOutput, Depths | Drawn, nothing, depth);
        Pass("depth resolved", p => p.Depth(many, resolve: solid), made, made); // the card resolves where it writes colors
        Pass("resolved -> tested", p => p.Behind(solid), Text(Tested | ColorAttachmentOutput, Depths | Drawn, Shaders | Tested, ShaderSampledRead | DepthStencilAttachmentRead, depth, depthRead));
        Pass("tested -> sampled", p => p.Reads(solid)); // one barrier made it visible to both
        Pass("sampled -> tested", p => p.Behind(solid));
        Pass("sampled -> depth", p => p.Depth(solid), Text(Shaders | Tested, ShaderSampledRead | DepthStencilAttachmentRead, Tested, Depths, nothing, depth));
        device.EndFrame();
        foreach (TextureHandle t in (TextureHandle[])[many, solid]) device.Destroy(t);
        device.Destroy(rows);
        device.Destroy(picture);
        device.Destroy(far);
    });

    /// <summary>What is uploaded in a frame, before or after a pass, is copied before all its passes: the copies wait for every frame before, the passes for
    /// the copies. A second copy into one buffer waits for the first.</summary>
    [Fact]
    public void UploadsWaitForTheFrameBeforeAndPassesForUploads() => CpuDevice.Run(device =>
    {
        BufferHandle rows = device.CreateBuffer("test", "rows", 64), others = device.CreateBuffer("test", "others", 64);
        const VkAccessFlags2 all = MemoryRead | MemoryWrite;
        string before = Text(AllCommands, all, Copy, TransferWrite), again = Text(Copy, TransferWrite, Copy, TransferWrite), after = Text(Copy, TransferWrite, AllCommands, all);
        List<string> seen = Listen(device);
        for (int frame = 0; frame < 2; frame++)
        {
            GpuCommands commands = device.BeginFrame();
            seen.Clear();
            device.Upload<int>(rows, 0, [1]);
            device.Upload<int>(others, 0, [1]);
            Assert.Equal([before], seen);
            commands.Pass("write").Writes(rows).Begin();
            commands.EndPass();
            seen.Clear();
            device.Upload<int>(rows, 0, [2]);
            Assert.Equal([again], seen);
            seen.Clear();
            device.EndFrame();
            Assert.Equal([after], seen);
        }
        device.Destroy(rows);
        device.Destroy(others);
    });

    static string Text(VkPipelineStageFlags2 from, VkAccessFlags2 made, VkPipelineStageFlags2 to, VkAccessFlags2 seen, VkImageLayout old = default, VkImageLayout now = default) =>
        $"{from} ({made}) -> {to} ({seen}), {old} -> {now}";
}
