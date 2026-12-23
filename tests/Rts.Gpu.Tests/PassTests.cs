using System.Numerics;
using Rts.GpuLab.Samples;
using Vortice.Vulkan;

namespace Rts.Gpu.Tests;

/// <summary>The list of passes: what a pass hides is refused with words, and the barriers follow from what it declares.</summary>
public class PassTests
{
    static string Refused(Action call) => Assert.Throws<GpuException>(call).Message;

    static TextureHandle Target(GpuDevice device, string name = "target", GpuTextureUse use = GpuTextureUse.ColorTarget | GpuTextureUse.Sampled) =>
        device.CreateTexture("test", name, 8, 8, GpuFormat.Rgba8, use);

    [Fact]
    public void AHiddenUseIsRefused() => CpuDevice.Run(device =>
    {
        BufferHandle rows = device.CreateBuffer("test", "rows", 64), empty = device.CreateBuffer("test", "empty", 64);
        device.Upload<int>(rows, 0, [1]);
        TextureHandle target = Target(device), other = Target(device, "other"), blank = device.CreateTexture("test", "blank", 1, 1, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("hides").Color(target, Vector4.One).Begin();
        Assert.Equal("pass 'hides' asks for the address of 'rows', which it does not declare", Refused(() => commands.AddressOf(rows)));
        Assert.Equal("pass 'hides' asks for the number of 'other', which it does not declare", Refused(() => commands.NumberOf(other)));
        Assert.Contains("is a target", Refused(() => device.NumberOf(other)));
        commands.EndPass();
        commands.Pass("reads").Reads(rows).Reads(target).Begin(); // filled by upload counts as written
        Assert.NotEqual(0ul, commands.AddressOf(rows));
        Assert.NotEqual(0u, commands.NumberOf(target));
        commands.EndPass();

        Assert.Contains("nothing was written", Refused(() => commands.Pass("p").Reads(empty)));
        Assert.Contains("nothing was written", Refused(() => commands.Pass("p").Color(other, clear: null)));
        Assert.Contains("nothing was written", Refused(() => device.NumberOf(blank)));
        Assert.Contains("twice", Refused(() => commands.Pass("p").Reads(rows).Writes(rows)));
        Assert.Contains("twice", Refused(() => commands.Pass("p").Color(target, null).Reads(target)));
        Assert.Contains("it cannot write a buffer", Refused(() => commands.Pass("p").Color(target, null).Writes(rows).Begin()));
        Assert.Contains("was not made as DepthTarget", Refused(() => commands.Pass("p").Depth(target)));
        Assert.Contains("never begun", Refused(() => device.EndFrame()));
        commands.Pass("p").Begin();
        commands.EndPass();
        device.EndFrame();
        foreach (BufferHandle b in (BufferHandle[])[rows, empty]) device.Destroy(b);
        foreach (TextureHandle t in (TextureHandle[])[target, other, blank]) device.Destroy(t);
    });

    [Fact]
    public void EachInstanceReadsItsOwnTexture() => CpuDevice.Run(device =>
    {
        byte[] pixels = Sample.Render(device, "textures", 64, 64);
        for (int i = 0; i < 64 * 64; i++)
            Assert.Equal((i % 64 / 4 + i / 64 / 4) % 2 == 0 ? [255, 0, 0, 255] : new byte[] { 0, 255, 0, 255 }, pixels.AsSpan(i * 4, 4).ToArray());
    });

    /// <summary>A frame the driver refuses leaves no use behind: the next barrier would start from a state the card never saw.</summary>
    [Fact]
    public void AFrameThatWasNotSentLeavesNoUse() => CpuDevice.Run(device =>
    {
        TextureHandle target = Target(device), kept = Target(device, "kept");
        BufferHandle rows = device.CreateBuffer("test", "rows", 64);
        void Draw(TextureHandle texture)
        {
            GpuCommands commands = device.BeginFrame();
            commands.Pass("clear").Color(texture, Vector4.One).Begin();
            device.Upload<int>(rows, 0, [1]);
            commands.EndPass();
            commands.Pass("reads").Reads(texture).Begin();
            commands.EndPass();
            device.EndFrame();
        }
        Draw(kept);
        bool refuse = true;
        StandIn.For<StandIn.Submit>(device.Api, "vkQueueSubmit2", driver => (queue, count, infos, fence) => refuse ? VkResult.ErrorOutOfDeviceMemory : driver(queue, count, infos, fence));
        Assert.Contains("vkQueueSubmit2", Refused(() => Draw(target)));
        refuse = false;
        Assert.Equal(GpuUse.Undefined, device.Get(target).Last);
        Assert.Contains("nothing was written", Refused(() => device.Read(target)));
        Draw(target);
        Assert.Equal(255, device.Read(target)[0]);
        Draw(kept);
        device.Destroy(target);
        device.Destroy(kept);
        device.Destroy(rows);
    });
}
