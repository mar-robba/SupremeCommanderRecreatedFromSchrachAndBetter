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
    const VkPipelineStageFlags2 Shaders = VertexShader | FragmentShader | ComputeShader;
    const VkAccessFlags2 Written = ShaderStorageRead | ShaderStorageWrite, Drawn = ColorAttachmentRead | ColorAttachmentWrite;

    [Fact]
    public unsafe void EachUseWaitsForTheOneBefore() => CpuDevice.Run(device =>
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
        BufferHandle rows = device.CreateBuffer("test", "rows", 64);
        TextureHandle picture = device.CreateTexture("test", "picture", 8, 8, GpuFormat.Rgba16F, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        GpuCommands commands = device.BeginFrame();
        void Pass(string what, Func<GpuPass, GpuPass> declare, params string[] barriers)
        {
            seen.Clear();
            declare(commands.Pass(what)).Begin();
            commands.EndPass();
            Assert.True(barriers.SequenceEqual(seen), $"{what}: {string.Join(" and ", seen)}");
        }
        const VkImageLayout nothing = VkImageLayout.Undefined, target = VkImageLayout.ColorAttachmentOptimal, sampled = VkImageLayout.ShaderReadOnlyOptimal;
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
        device.EndFrame();
        commands = device.BeginFrame();
        Pass("both, after the frame before", p => p.Reads(rows).Reads(picture), Text(ComputeShader, Written, Shaders, ShaderStorageRead), toSampled);
        Pass("sampled -> target, cleared", p => p.Color(picture, System.Numerics.Vector4.Zero), Text(Shaders, ShaderSampledRead, ColorAttachmentOutput, Drawn, nothing, target));
        device.EndFrame();
        device.Destroy(rows);
        device.Destroy(picture);
    });

    static string Text(VkPipelineStageFlags2 from, VkAccessFlags2 made, VkPipelineStageFlags2 to, VkAccessFlags2 seen, VkImageLayout old = default, VkImageLayout now = default) =>
        $"{from} ({made}) -> {to} ({seen}), {old} -> {now}";
}
