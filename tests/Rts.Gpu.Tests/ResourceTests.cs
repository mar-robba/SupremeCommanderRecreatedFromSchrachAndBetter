using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>Handles that notice a use after the end, late deletion, memory by owner.</summary>
public class ResourceTests
{
    static BufferHandle Buffer(GpuDevice device, string name = "b") => device.CreateBuffer("test", name, 64);

    static string Refused(Action use) => Assert.Throws<GpuException>(use).Message;

    [Fact]
    public void ADeadAnEmptyAndAForeignHandleAreRefused() => CpuDevice.Run(device =>
    {
        BufferHandle dead = Buffer(device);
        device.Destroy(dead);
        BufferHandle heir = Buffer(device);
        Assert.Equal(dead.Index, heir.Index);
        Assert.Contains("after its end", Refused(() => device.AddressOf(dead)));
        Assert.Contains("after its end", Refused(() => device.Destroy(dead)));
        Assert.Contains("empty handle", Refused(() => device.AddressOf(default)));
        CpuDevice.Run(other =>
        {
            BufferHandle foreign = Buffer(other);
            Assert.Contains("another device", Refused(() => device.AddressOf(foreign)));
            other.Destroy(foreign);
        });
        device.Destroy(heir);
    });

    [Fact]
    public void AThousandResourcesLeaveNothing() => CpuDevice.Run(device =>
    {
        IReadOnlyList<GpuOwnerMemory> before = device.MemoryByOwner();
        for (int i = 0; i < 1000; i++)
        {
            // Destroyed in the frame that uses them: validation would report a deletion that comes too early.
            GpuCommands commands = device.BeginFrame();
            BufferHandle buffer = Buffer(device);
            device.Upload<int>(buffer, 0, [i]);
            if (i % 4 == 0)
            {
                TextureHandle target = device.CreateTexture("pictures", "t", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
                commands.Barrier(target, GpuUse.Undefined, GpuUse.ColorTarget);
                commands.BeginPass("clear", target, System.Numerics.Vector4.One);
                commands.EndPass();
                device.Destroy(target);
                device.Destroy(device.CreateSampler("s", linear: true, repeat: false));
            }
            device.Destroy(buffer);
            device.EndFrame();
        }
        device.WaitIdle();
        Assert.Equal(0, device.LiveResourceCount);
        Assert.Equal(before, device.MemoryByOwner());
    });

    [Fact]
    public void WhatAFrameUsesOutlivesASubmissionInsideThatFrame() => CpuDevice.Run(device =>
    {
        BufferHandle buffer = device.CreateBuffer("test", "large", 9000);
        TextureHandle target = device.CreateTexture("test", "t", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
        GpuCommands commands = device.BeginFrame();
        commands.Barrier(target, GpuUse.Undefined, GpuUse.ColorTarget);
        commands.BeginPass("clear", target, System.Numerics.Vector4.One);
        commands.EndPass();
        device.Destroy(target);
        device.Upload<byte>(buffer, 0, new byte[9000]); // fills the ring: sent and waited for, before the frame itself is sent
        device.EndFrame();
        device.BeginFrame(); // frees what is dead: the texture is not yet
        device.EndFrame();
        device.Destroy(buffer);
    }, ringBytes: 4096);

    [Fact]
    public void APipelineWithABadShaderLeavesNothing() => CpuDevice.Run(device =>
    {
        // What stays behind is named by the validation layer at the end of the device.
        using Stream stream = typeof(Rts.GpuLab.Samples.Sample).Assembly.GetManifestResourceStream("triangle.vert.spv")!;
        byte[] vertex = new byte[stream.Length];
        stream.ReadExactly(vertex);
        Assert.Contains("not SPIR-V", Refused(() => device.CreatePipeline("broken", vertex, [], GpuFormat.Rgba8)));
        Assert.Throws<GpuException>(() => device.CreatePipeline("broken", vertex, vertex, (GpuFormat)99));
    });

    [Fact]
    public void AForgottenResourceIsNamedAtTheEnd()
    {
        List<GpuMessage> faults = CpuDevice.Faults(device => Buffer(device, "forgotten"));
        Assert.Equal("never destroyed: buffer 'forgotten' of test", Assert.Single(faults).Text);
    }
}
