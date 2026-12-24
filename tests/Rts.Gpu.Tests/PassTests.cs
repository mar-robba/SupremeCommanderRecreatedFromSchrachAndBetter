using System.Numerics;
using Rts.GpuLab.Samples;

namespace Rts.Gpu.Tests;

/// <summary>The list of passes: what a pass hides is refused with words, and the barriers follow from what it declares.</summary>
public class PassTests
{
    static string Refused(Action call) => Assert.Throws<GpuException>(call).Message;

    static TextureHandle Target(GpuDevice device, string name = "target", GpuTextureUse use = GpuTextureUse.ColorTarget | GpuTextureUse.Sampled) =>
        device.CreateTexture("test", name, 8, 8, GpuFormat.Rgba8, use);

    /// <summary>(VK5) A target of several levels, a pass without its own pipeline, sizes that are none; and a target smaller than the picture.</summary>
    [Fact]
    public void WhatWouldGoWrongInSilenceIsRefused() => CpuDevice.Run(device =>
    {
        Assert.Contains("has 3 levels", Refused(() => device.CreateTexture("test", "levels", 8, 8, GpuFormat.Rgba8, GpuTextureUse.ColorTarget, mips: 3)));
        TextureHandle half = device.CreateTarget("test", "half", GpuFormat.R11G11B10F, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled, divisor: 2);
        device.ResizeTargets(9, 6);
        Assert.Equal((5, 3, GpuFormat.R11G11B10F), device.Describe(half));
        PipelineHandle cells = device.CreatePipeline(new GpuPipeline("cells") { Compute = Sample.Shader("compute.comp") });
        GpuCommands commands = device.BeginFrame();
        commands.Pass("draws").Color(half, Vector4.One).Begin();
        Assert.Contains("before SetPipeline", Refused(() => commands.Draw(3)));
        Assert.Contains("6x3 of 5x3", Refused(() => commands.Area(6, 3)));
        commands.Area(4, 2);
        commands.EndPass();
        commands.Pass("computes").Begin();
        Assert.Contains("before SetPipeline", Refused(() => commands.Dispatch(1)));
        Assert.Contains("none can be below zero", Refused(() => commands.Dispatch(1, -1)));
        commands.SetPipeline(cells);
        Assert.Contains("before Push", Refused(() => commands.Dispatch(1)));
        commands.Push(0L);
        commands.EndPass();
        commands.Pass("computes again").Begin(); // what the pass before pushed does not count
        commands.SetPipeline(cells);
        Assert.Contains("before Push", Refused(() => commands.Dispatch(1)));
        commands.EndPass();
        device.EndFrame();
        device.Destroy(cells);
        device.Destroy(half);
    });

    /// <summary>(VK5) A drawing area is the part of the target from the top left: a render scale draws only there. A single value goes in and comes out.</summary>
    [Fact]
    public void ADrawingAreaKeepsTheRestOfTheTarget() => CpuDevice.Run(device =>
    {
        TextureHandle target = Target(device), single = device.CreateTexture("test", "single", 8, 8, GpuFormat.R8, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled);
        PipelineHandle[] pipelines = [.. new[] { GpuFormat.Rgba8, GpuFormat.R8 }.Select(f => device.CreatePipeline(new GpuPipeline("fill " + f)
            { Vertex = Sample.Shader("triangle.vert"), Fragment = Sample.Shader("triangle.frag"), Color = f }))];
        GpuCommands commands = device.BeginFrame();
        foreach (var (into, pipeline) in new[] { (target, pipelines[0]), (single, pipelines[1]) })
        {
            commands.Pass("part").Color(into, Vector4.Zero).Begin();
            commands.Area(6, 4);
            commands.SetPipeline(pipeline);
            commands.Draw(3);
            commands.EndPass();
        }
        device.EndFrame();
        byte[] pixels = device.Read(target), values = device.Read(single);
        Assert.Equal(64, values.Length);
        Assert.Contains(Enumerable.Range(0, 64), i => pixels[i * 4 + 3] != 0);
        for (int i = 0; i < 64; i++)
        {
            if (i % 8 >= 6 || i / 8 >= 4) Assert.Equal(0u, BitConverter.ToUInt32(pixels, i * 4));
            Assert.Equal(pixels[i * 4], values[i]);
        }
        foreach (PipelineHandle p in pipelines) device.Destroy(p);
        foreach (TextureHandle t in (TextureHandle[])[target, single]) device.Destroy(t);
    });

    /// <summary>(VK5) What is drawn with <see cref="GpuPipeline.DepthKept"/> comes where nothing nearer is, also at the same depth, and leaves the depth as it was.</summary>
    [Fact]
    public void KeptDepthHidesAndStaysAsItWas() => CpuDevice.Run(device =>
    {
        TextureHandle target = Target(device), depth = device.CreateTexture("test", "depth", 8, 8, GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        var solid = new GpuPipeline("solid") { Vertex = Sample.Shader("check-depth.vert"), Depth = true };
        PipelineHandle first = device.CreatePipeline(solid), kept = device.CreatePipeline(solid with { Name = "kept", Fragment = Sample.Shader("check-depth.frag"), Color = GpuFormat.Rgba8, DepthKept = true });
        GpuCommands commands = device.BeginFrame();
        commands.Pass("solid").Depth(depth).Begin();
        commands.SetPipeline(first);
        commands.Draw(6);
        commands.EndPass();
        commands.Pass("kept").Color(target, Vector4.Zero).Depth(depth, clear: false).Begin();
        commands.SetPipeline(kept);
        commands.Draw(6, 3); // equally near on the left, behind it all over, nearer in the upper half
        commands.EndPass();
        device.EndFrame();
        byte[] drawn = device.Read(target);
        float[] left = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(device.Read(depth)).ToArray();
        for (int i = 0; i < 64; i++)
        {
            bool onLeft = i % 8 < 4, upper = i < 32;
            Assert.Equal((upper ? 191 : onLeft ? 128 : 0, 255), (drawn[i * 4], drawn[i * 4 + 3]));
            Assert.Equal(onLeft ? 0.5f : 0, left[i]);
        }
        foreach (PipelineHandle p in (PipelineHandle[])[first, kept]) device.Destroy(p);
        foreach (TextureHandle t in (TextureHandle[])[target, depth]) device.Destroy(t);
    });

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    record struct CheckBehindParameters(uint SolidDepth, uint Smoothing);

    /// <summary>(VK6) A pass may be hidden by the depth of an earlier one and read it at the same time, with 1 sample or after 4: the depth stays as it was.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ASolidDepthHidesAndIsReadInOnePass(int samples) => CpuDevice.Run(device =>
    {
        TextureHandle target = device.CreateTarget("test", "target", GpuFormat.Rgba8, GpuTextureUse.ColorTarget), solid = device.CreateTarget("test", "solid", GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        TextureHandle many = device.CreateTarget("test", "many", GpuFormat.Depth32, GpuTextureUse.DepthTarget, samples);
        SamplerHandle smooth = device.CreateSampler("smooth", linear: false, repeat: false);
        var made = new GpuPipeline("solid") { Vertex = Sample.Shader("check-depth.vert"), Depth = true, Samples = samples };
        PipelineHandle first = device.CreatePipeline(made), behind = device.CreatePipeline(made with
            { Name = "behind", Fragment = Sample.Shader("check-behind.frag"), Color = GpuFormat.Rgba8, DepthKept = true, Samples = 1, Blend = GpuBlend.Premultiplied });
        for (int frame = 0; frame < 3; frame++)
        {
            GpuCommands commands = device.BeginFrame();
            device.ResizeTargets(8, 8);
            GpuPass pass = commands.Pass("solid");
            (samples > 1 ? pass.Depth(many, resolve: solid) : pass.Depth(solid)).Begin();
            commands.SetPipeline(first);
            commands.Draw(6);
            commands.EndPass();
            if (samples > 1) Assert.Equal("pass 'after' needs what 'many' holds, and that ended where it was resolved", Refused(() => commands.Pass("after").Depth(many, clear: false)));
            commands.Pass("behind").Color(target, new Vector4(0, 0, 0.2f, 1)).Behind(solid).Begin();
            Assert.Contains("writes depth, and the pass 'behind' only tests it", Refused(() => commands.SetPipeline(first)));
            commands.SetPipeline(behind);
            commands.Push(new CheckBehindParameters { SolidDepth = commands.NumberOf(solid), Smoothing = device.NumberOf(smooth) });
            commands.Draw(6, 3); // equally near on the left, behind it all over, nearer in the upper half
            commands.EndPass();
            device.EndFrame();
        }
        byte[] drawn = device.Read(target);
        float[] left = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(device.Read(solid)).ToArray();
        for (int i = 0; i < 64; i++)
        {
            bool onLeft = i % 8 < 4, upper = i < 32;
            // Red: the solid depth, halved, from each area that is not hidden. Alpha 0 only adds: the blue of before stays, and red comes on top of it.
            int seen = onLeft ? (upper ? 2 : 1) : 0;
            Assert.Equal((seen * 64, 51), (drawn[i * 4], drawn[i * 4 + 2]));
            Assert.Equal((onLeft ? 0 : upper ? 2 : 1) * 32, drawn[i * 4 + 1]); // green: seen where nothing solid is
            Assert.Equal(onLeft ? 0.5f : 0, left[i]);
        }
        device.Destroy(smooth);
        foreach (PipelineHandle p in (PipelineHandle[])[first, behind]) device.Destroy(p);
        foreach (TextureHandle t in (TextureHandle[])[target, solid, many]) device.Destroy(t);
    });

    /// <summary>(VK6) At the edge of what is solid a pixel has samples before and behind: it keeps one of them, never a mean of the two.</summary>
    [Fact]
    public void AResolvedDepthIsADepthThatWasThere() => CpuDevice.Run(device =>
    {
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("triangle") { Vertex = Sample.Shader("check-edge.vert"), Depth = true, Samples = 4 });
        TextureHandle many = device.CreateTarget("test", "many", GpuFormat.Depth32, GpuTextureUse.DepthTarget, samples: 4), solid = device.CreateTarget("test", "solid", GpuFormat.Depth32, GpuTextureUse.DepthTarget | GpuTextureUse.Sampled);
        TextureHandle small = device.CreateTexture("test", "small", 8, 8, GpuFormat.Depth32, GpuTextureUse.DepthTarget), color = Target(device);
        GpuCommands commands = device.BeginFrame();
        device.ResizeTargets(32, 32);
        Assert.Contains("nothing was written", Refused(() => commands.Pass("p").Behind(solid)));
        Assert.Contains("cannot resolve 'many' into 'small'", Refused(() => commands.Pass("p").Depth(many, resolve: small)));
        Assert.Contains("cannot resolve 'solid' into 'small'", Refused(() => commands.Pass("p").Depth(solid, resolve: small)));
        Assert.Contains("two depth targets", Refused(() => commands.Pass("p").Depth(solid).Behind(many)));
        Assert.Contains("'small' was not made as", Refused(() => commands.Pass("p").Behind(small)));
        Assert.Contains("was not made as DepthTarget", Refused(() => commands.Pass("p").Depth(many, resolve: color)));
        commands.Pass("edge").Depth(many, resolve: solid).Begin();
        commands.SetPipeline(pipeline);
        commands.Draw(3);
        commands.EndPass();
        device.EndFrame();
        float[] depths = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(device.Read(solid)).ToArray();
        Assert.Equal([0, 0.5f], depths.Distinct().Order());
        Assert.InRange(depths.Count(d => d > 0), 400, 624); // half of the target, without or with its edge
        device.Destroy(pipeline);
        foreach (TextureHandle t in (TextureHandle[])[many, solid, small, color]) device.Destroy(t);
    });

    [Fact]
    public void AHiddenUseIsRefused() => CpuDevice.Run(device =>
    {
        BufferHandle rows = device.CreateBuffer("test", "rows", 64), empty = device.CreateBuffer("test", "empty", 64);
        device.Upload<int>(rows, 0, [1]);
        TextureHandle target = Target(device), other = Target(device, "other"), blank = device.CreateTexture("test", "blank", 1, 1, GpuFormat.Rgba8, GpuTextureUse.Sampled);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("hides").Color(target, Vector4.One).Begin();
        Assert.Equal("pass 'hides' asks for the address of 'rows', which it does not declare: it needs ShaderRead or ComputeWrite", Refused(() => commands.AddressOf(rows)));
        Assert.Equal("pass 'hides' asks for the number of 'other', which it does not declare: it needs Sampled", Refused(() => commands.NumberOf(other)));
        Assert.Contains("is a target", Refused(() => device.NumberOf(other)));
        commands.EndPass();
        commands.Pass("reads").Reads(rows).Reads(target).Reads(rows).Begin(); // filled by upload counts as written; two parts of a pass may read the same buffer
        Assert.NotEqual(0ul, commands.AddressOf(rows));
        Assert.NotEqual(0u, commands.NumberOf(target));
        commands.EndPass();

        Assert.Contains("nothing was written", Refused(() => commands.Pass("p").Reads(empty)));
        Assert.Contains("nothing was written", Refused(() => commands.Pass("p").Color(other, clear: null)));
        Assert.Contains("nothing was written", Refused(() => device.NumberOf(blank)));
        Assert.Contains("twice", Refused(() => commands.Pass("p").Reads(rows).Writes(rows)));
        Assert.Contains("twice", Refused(() => commands.Pass("p").Reads(rows).Draws(rows)));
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

    /// <summary>Three draws of one call, the first row skipped: each takes its own corners, its own mesh and its own instances.</summary>
    [Fact]
    public void OneIndirectCallDrawsEveryRowItIsGiven() => CpuDevice.Run(device =>
    {
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("indirect") { Vertex = Sample.Shader("check-indirect.vert"), Fragment = Sample.Shader("check-indirect.frag"), Color = GpuFormat.Rgba8 });
        TextureHandle target = Target(device);
        BufferHandle corners = device.CreateBuffer("test", "corners", 12 * sizeof(uint)), draws = device.CreateBuffer("test", "draws", 4 * 20);
        device.Upload<uint>(corners, 0, [9, 9, 9, 9, 9, 9, 0, 1, 2, 2, 1, 3]);
        IndexedDraw Square(int mesh, uint first, uint instances = 1) => new() { Indices = 6, Instances = instances, FirstIndex = 6, FirstVertex = mesh * 4, FirstInstance = first };
        device.Upload<IndexedDraw>(draws, 0, [Square(9, 0, 4), Square(5, 3), Square(2, 0, instances: 2), Square(7, 2, instances: 0)]);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("indirect").Color(target, Vector4.Zero).Indices(corners).Draws(draws).Begin();
        commands.SetPipeline(pipeline);
        commands.BindIndices(corners);
        commands.DrawIndexedIndirect(draws, 1, 3);
        commands.EndPass();
        device.EndFrame();
        byte[] pixels = device.Read(target);
        byte[] At(int x, int y) => pixels.AsSpan((y * 8 + x) * 4, 4).ToArray();
        Assert.Equal([2, 0, 0, 255], At(1, 1));
        Assert.Equal([2, 1, 0, 255], At(6, 1));
        Assert.Equal([0, 0, 0, 0], At(1, 6)); // no instance: nothing
        Assert.Equal([5, 3, 0, 255], At(6, 6));
        device.Destroy(pipeline);
        device.Destroy(target);
        device.Destroy(corners);
        device.Destroy(draws);
    });

    /// <summary>A triangle of opaque pixels on nothing: at its edge the resolved picture holds quarters, inside it is whole.</summary>
    /// <summary>A minimised window has no size: nothing is made again, and the picture is still there when it comes back.</summary>
    [Fact]
    public void TargetsKeepTheirSizeWhenTheWindowHasNone() => CpuDevice.Run(device =>
    {
        TextureHandle target = device.CreateTarget("test", "picture", GpuFormat.Rgba8, GpuTextureUse.ColorTarget);
        foreach (var (width, height) in new[] { (32, 16), (0, 0), (0, 16), (32, 0) }) device.ResizeTargets(width, height);
        GpuCommands commands = device.BeginFrame();
        commands.Pass("clear").Color(target, Vector4.One).Begin();
        commands.EndPass();
        device.EndFrame();
        Assert.Equal(32 * 16 * 4, device.Read(target).Length);
        device.Destroy(target);
    });

    [Fact]
    public void FourSamplesBecomeOneAndEndThere() => CpuDevice.Run(device =>
    {
        PipelineHandle pipeline = device.CreatePipeline(new GpuPipeline("triangle") { Vertex = Sample.Shader("triangle.vert"), Fragment = Sample.Shader("triangle.frag"), Color = GpuFormat.Rgba16F, Samples = 4 });
        TextureHandle many = device.CreateTarget("test", "many", GpuFormat.Rgba16F, GpuTextureUse.ColorTarget, samples: 4), one = device.CreateTarget("test", "one", GpuFormat.Rgba16F, GpuTextureUse.ColorTarget);
        TextureHandle small = device.CreateTexture("test", "small", 8, 8, GpuFormat.Rgba16F, GpuTextureUse.ColorTarget);
        for (int frame = 0; frame < 3; frame++)
        {
            GpuCommands commands = device.BeginFrame();
            device.ResizeTargets(32, 32);
            commands.Pass("triangle").Color(many, Vector4.Zero, resolve: one).Begin();
            commands.SetPipeline(pipeline);
            commands.Draw(3);
            commands.EndPass();
            Assert.Equal("pass 'after' needs what 'many' holds, and that ended where it was resolved", Refused(() => commands.Pass("after").Color(many, clear: null)));
            Assert.Contains("cannot resolve 'many' into 'small'", Refused(() => commands.Pass("p").Color(many, Vector4.Zero, resolve: small)));
            Assert.Contains("cannot resolve 'one' into 'small'", Refused(() => commands.Pass("p").Color(one, Vector4.Zero, resolve: small)));
            commands.Pass("kept").Color(one, clear: null).Begin();
            commands.EndPass();
            device.EndFrame();
        }
        float[] alpha = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(device.Read(one)).ToArray().Where((_, i) => i % 4 == 3).Select(a => (float)a).ToArray();
        Assert.Equal(32 * 32, alpha.Length);
        Assert.Equal([0, 0.25f, 0.5f, 0.75f, 1], alpha.Distinct().Order());
        Assert.Contains("samples", Refused(() => device.Read(many)));
        Assert.Contains("not Sampled", Refused(() => device.CreateTarget("test", "p", GpuFormat.Rgba8, GpuTextureUse.Sampled | GpuTextureUse.ColorTarget, samples: 4)));
        device.Destroy(pipeline);
        foreach (TextureHandle t in (TextureHandle[])[many, one, small]) device.Destroy(t);
    });

    [Fact]
    public void TargetsFollowTheSizeWhileTheirFramesAreInFlight() => CpuDevice.Run(device =>
    {
        TextureHandle scene = device.CreateTarget("test", "scene", GpuFormat.Rgba8, GpuTextureUse.ColorTarget | GpuTextureUse.Sampled), picture = Target(device, "picture");
        var numbers = new List<uint>();
        for (int frame = 0; frame < 8; frame++)
        {
            GpuCommands commands = device.BeginFrame();
            int side = 16 + frame / 2 * 16;
            device.ResizeTargets(side, side / 2);
            Assert.Equal((side, side / 2, GpuFormat.Rgba8), device.Describe(scene));
            if (frame % 2 == 0) Assert.Contains("nothing was written", Refused(() => commands.Pass("p").Reads(scene)));
            commands.Pass("scene").Color(scene, Vector4.One).Begin();
            Assert.Contains("inside the pass 'scene'", Refused(() => device.ResizeTargets(5, 5)));
            commands.EndPass();
            commands.Pass("show").Color(picture, Vector4.Zero).Reads(scene).Begin();
            numbers.Add(commands.NumberOf(scene));
            commands.EndPass();
            device.EndFrame();
        }
        for (int i = 1; i < 8; i++) Assert.Equal(i % 2 == 1, numbers[i] == numbers[i - 1]); // the old number is still read by a frame
        Assert.Equal(64 * 32 * 4, device.Read(scene).Length);
        device.WaitIdle();
        Assert.Equal(2, device.MemoryByOwner().Single(m => m.Owner == "test").Allocations);
        device.Destroy(scene);
        device.Destroy(picture);
    });
}
