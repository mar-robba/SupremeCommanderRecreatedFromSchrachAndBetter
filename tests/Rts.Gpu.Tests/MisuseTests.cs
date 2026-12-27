using System.Numerics;
using Rts.Gpu;

namespace Rts.Gpu.Tests;

/// <summary>
/// Calls at the wrong moment or from the wrong thread: refused by the layer with words, before they reach the driver
/// (<see cref="CpuDevice.Run"/> fails a test at the first message of the validation layer).
/// </summary>
public class MisuseTests
{
    static string Refused(Action call) => Assert.Throws<GpuException>(call).Message;

    [Fact]
    public void ACallOutsideAPassOrInAPassOfTheOtherKindIsRefused() => CpuDevice.Run(device =>
    {
        TextureHandle target = device.CreateTexture("test", "target", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
        TextureHandle picture = device.CreateTexture("test", "picture", 8, 8, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        BufferHandle corners = device.CreateBuffer("test", "corners", 6 * sizeof(uint));
        device.Upload<uint>(corners, 0, [0, 1, 2, 2, 1, 3]);
        GpuCommands commands = device.BeginFrame();
        OutsideAPass();
        commands.Pass("draws").Color(target, Vector4.One).Begin();
        Assert.Equal("Dispatch in a pass that draws", Refused(() => commands.Dispatch(1)));
        Assert.Contains("'corners', which it does not declare as Indices", Refused(() => commands.BindIndices(corners)));
        commands.EndPass();
        commands.Pass("corners").Color(target, Vector4.One).Indices(corners).Begin();
        Assert.Contains("corners 0 to 3 of 0", Refused(() => commands.DrawIndexed(3)));
        commands.BindIndices(corners);
        Assert.Contains("corners 3 to 9 of 6", Refused(() => commands.DrawIndexed(6, firstIndex: 3)));
        foreach (Action below in (Action[])[() => commands.Draw(-3), () => commands.Draw(3, -1), () => commands.DrawIndexed(-3), () => commands.DrawIndexed(3, -1),
            () => commands.DrawIndexed(3, firstIndex: -1), () => commands.DrawIndexed(3, firstInstance: -1)])
            Assert.Contains("none can be below zero", Refused(below));
        commands.EndPass();
        OutsideAPass();
        commands.Pass("computes").Begin();
        Assert.Equal("Draw in a pass that computes", Refused(() => commands.Draw(3)));
        Assert.Equal("DrawIndexedIndirect in a pass that computes", Refused(() => commands.DrawIndexedIndirect(corners, 0, 1)));
        commands.EndPass();
        device.EndFrame();
        OutsideAPass();
        device.Destroy(target);
        device.Destroy(picture);
        device.Destroy(corners);

        void OutsideAPass()
        {
            Assert.Equal("Push outside a pass", Refused(() => commands.Push(1)));
            Assert.Equal("the number of a resource outside a pass", Refused(() => commands.NumberOf(picture)));
            Assert.Equal("Draw outside a pass", Refused(() => commands.Draw(3)));
            Assert.Equal("DrawIndexed outside a pass", Refused(() => commands.DrawIndexed(3)));
            Assert.Equal("DrawIndexedIndirect outside a pass", Refused(() => commands.DrawIndexedIndirect(corners, 0, 1)));
            Assert.Equal("BindIndices outside a pass", Refused(() => commands.BindIndices(corners)));
            Assert.Equal("Dispatch outside a pass", Refused(() => commands.Dispatch(1)));
        }
    });

    /// <summary>The validation layer sees none of these when it does not look into the buffer: the card would read draws that are not there.</summary>
    [Fact]
    public void AnIndirectCallPastItsDrawsIsRefused() => CpuDevice.Run(device =>
    {
        TextureHandle target = device.CreateTexture("test", "target", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
        BufferHandle corners = device.CreateBuffer("test", "corners", 6 * sizeof(uint)), draws = device.CreateBuffer("test", "draws", 3 * 20 + 19);
        device.Upload<uint>(corners, 0, [0, 1, 2, 2, 1, 3]);
        device.Upload<IndexedDraw>(draws, 0, new IndexedDraw[3]);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("hides").Color(target, Vector4.One).Indices(corners).Reads(draws).Begin();
        commands.BindIndices(corners);
        Assert.Contains("takes its draws from 'draws', which it does not declare as Draws", Refused(() => commands.DrawIndexedIndirect(draws, 0, 1)));
        commands.EndPass();
        commands.Pass("draws").Color(target, Vector4.One).Indices(corners).Draws(draws).Begin();
        Assert.Contains("no corners bound", Refused(() => commands.DrawIndexedIndirect(draws, 0, 1)));
        commands.BindIndices(corners);
        Assert.Contains("draws 0 to 4 of 3", Refused(() => commands.DrawIndexedIndirect(draws, 0, 4)));
        Assert.Contains("draws 3 to 4 of 3", Refused(() => commands.DrawIndexedIndirect(draws, 3, 1)));
        Assert.Contains("draws 2147483647 to 4294967294 of 3", Refused(() => commands.DrawIndexedIndirect(draws, int.MaxValue, int.MaxValue)));
        Assert.Contains("draws -1 to 0 of 3", Refused(() => commands.DrawIndexedIndirect(draws, -1, 1)));
        Assert.Contains("draws 1 to 0 of 3", Refused(() => commands.DrawIndexedIndirect(draws, 1, -1)));
        Assert.Equal("DrawIndexedIndirect in pass 'draws' before SetPipeline", Refused(() => commands.DrawIndexedIndirect(draws, 0, 1)));
        commands.EndPass();
        device.EndFrame();
        device.Destroy(target);
        device.Destroy(corners);
        device.Destroy(draws);
    });

    /// <summary>Each of these would let a shader reach a resource with no barrier made for it, and the validation layer cannot see that.</summary>
    [Fact]
    public void AnAddressOrANumberWithoutItsBarrierIsRefused() => CpuDevice.Run(device =>
    {
        TextureHandle target = device.CreateTexture("test", "target", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        TextureHandle depth = device.CreateTexture("test", "depth", 8, 8, GpuFormat.Depth32, GpuTextureUse.DepthTarget);
        BufferHandle corners = device.CreateBuffer("test", "corners", 6 * sizeof(uint)), rows = device.CreateBuffer("test", "rows", 64);
        device.Upload<uint>(corners, 0, [0, 1, 2, 2, 1, 3]);
        device.Upload<int>(rows, 0, [1]);
        GpuCommands commands = device.BeginFrame();
        GpuPass kept = commands.Pass("draws").Color(target, Vector4.One).Indices(corners);
        kept.Begin();
        Assert.Equal("pass 'draws' asks for the address of 'corners', which it declares as IndexInput: it needs ShaderRead or ComputeWrite", Refused(() => commands.AddressOf(corners)));
        Assert.Equal("pass 'draws' asks for the number of 'target', which it declares as ColorTarget: it needs Sampled", Refused(() => commands.NumberOf(target)));
        NothingMore();
        commands.EndPass();
        NothingMore();
        commands.Pass("computes").Begin();
        NothingMore();
        Assert.Contains("which it does not declare", Refused(() => commands.AddressOf(rows)));
        commands.EndPass();
        device.EndFrame();
        NothingMore();
        device.Destroy(target);
        device.Destroy(depth);
        device.Destroy(corners);
        device.Destroy(rows);

        void NothingMore()
        {
            foreach (Action late in (Action[])[() => kept.Reads(rows), () => kept.Writes(rows), () => kept.Indices(rows), () => kept.Reads(target), () => kept.Color(target, null), () => kept.Depth(depth)])
                Assert.Contains("is not being declared any more", Refused(late));
        }
    });

    [Fact]
    public void AnImageOutsideAFrameIsRefused()
    {
        var window = new NoWindow();
        CpuDevice.Run(device =>
        {
            using GpuSwapchain chain = device.CreateSwapchain(window);
            Assert.Equal("Acquire outside a frame", Refused(() => chain.Acquire()));
            device.BeginFrame();
            device.EndFrame();
            Assert.Equal("Acquire outside a frame", Refused(() => chain.Acquire()));
        }, surface: window);
    }

    [Fact]
    public void ASwapchainOnADeviceMadeWithoutAWindowIsRefused() => CpuDevice.Run(device =>
        Assert.Contains("GpuOptions.Surface", Refused(() => device.CreateSwapchain(new NoWindow()))));

#if DEBUG
    [Fact]
    public void AnotherThreadIsRefused() => CpuDevice.Run(device =>
    {
        BufferHandle buffer = device.CreateBuffer("test", "b", 64);
        TextureHandle target = device.CreateTexture("test", "t", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
        SamplerHandle sampler = device.CreateSampler("test", linear: false, repeat: false);
        FromAnotherThread(() => device.BeginFrame());
        FromAnotherThread(device.WaitIdle);
        FromAnotherThread(() => device.CreateBuffer("test", "late", 4));
        FromAnotherThread(() => device.CreateTexture("test", "late", 4, 4, GpuFormat.Rgba8, GpuTextureUse.Sampled));
        FromAnotherThread(() => device.CreateSampler("late", linear: false, repeat: false));
        FromAnotherThread(() => device.CreatePipeline(new GpuPipeline("late")));
        FromAnotherThread(device.EndLoading);
        FromAnotherThread(() => device.CreateSwapchain(new NoWindow()));
        FromAnotherThread(() => device.Upload<int>(buffer, 0, [1]));
        FromAnotherThread(() => device.UploadTexture(target, new byte[8 * 8 * 4]));
        FromAnotherThread(() => device.Read(target));
        FromAnotherThread(() => device.Destroy(buffer));
        FromAnotherThread(() => device.Destroy(target));
        FromAnotherThread(() => device.Destroy(sampler));
        GpuCommands commands = device.BeginFrame();
        FromAnotherThread(() => commands.Pass("late"));
        GpuPass pass = commands.Pass("clear").Color(target, Vector4.One);
        FromAnotherThread(pass.Begin);
        pass.Begin();
        FromAnotherThread(() => commands.Draw(3));
        FromAnotherThread(commands.EndPass);
        commands.EndPass();
        FromAnotherThread(() => device.EndFrame());
        device.EndFrame();
        device.Destroy(buffer);
        device.Destroy(target);
        device.Destroy(sampler);
    });

    static void FromAnotherThread(Action call)
    {
        Exception? thrown = null;
        var thread = new Thread(() => thrown = Record.Exception(call));
        thread.Start();
        thread.Join();
        Assert.Contains("another thread", Assert.IsType<GpuException>(thrown).Message);
    }
#endif
}
