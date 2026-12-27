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
        Assert.Contains("after its end", Refused(() => device.Get(dead)));
        Assert.Contains("after its end", Refused(() => device.Destroy(dead)));
        Assert.Contains("empty handle", Refused(() => device.Get(default(BufferHandle))));
        CpuDevice.Run(other =>
        {
            BufferHandle foreign = Buffer(other);
            Assert.Contains("another device", Refused(() => device.Get(foreign)));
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
                commands.Pass("clear").Color(target, System.Numerics.Vector4.One).Begin();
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
        commands.Pass("clear").Color(target, System.Numerics.Vector4.One).Begin();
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
        GpuShader vertex = Rts.GpuLab.Samples.Sample.Shader("triangle.vert");
        Assert.Contains("not SPIR-V", Refused(() => new GpuShader("broken", new byte[24])));
        Assert.Contains("neither draws", Refused(() => device.CreatePipeline(new GpuPipeline("half") { Vertex = vertex, Color = GpuFormat.Rgba8 })));
        GpuShader colours = Rts.GpuLab.Samples.Sample.Shader("triangle.frag");
        Assert.Contains("'triangle.frag' gives a color", Refused(() => device.CreatePipeline(new GpuPipeline("forgotten") { Vertex = vertex, Fragment = colours, Depth = true })));
        Assert.Throws<GpuException>(() => device.CreatePipeline(new GpuPipeline("broken") { Vertex = vertex, Fragment = vertex, Color = (GpuFormat)99 }));
    });

    [Fact]
    public void AForgottenResourceIsNamedAtTheEnd()
    {
        List<GpuMessage> faults = CpuDevice.Faults(device => Buffer(device, "forgotten"));
        Assert.Equal("never destroyed: buffer 'forgotten' of test", Assert.Single(faults).Text);
    }
}
