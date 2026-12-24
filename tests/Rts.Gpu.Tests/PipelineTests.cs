using Rts.GpuLab;
using Rts.GpuLab.Samples;

namespace Rts.Gpu.Tests;

/// <summary>Pipelines as records, their file between two runs, shaders changed while the program runs.</summary>
public class PipelineTests
{
    static void InFolder(Action<string> body)
    {
        string folder = Directory.CreateTempSubdirectory("rts-pipelines").FullName;
        try { body(folder); }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void TwoRecordsAreEqualOnlyWhenEveryFieldIs()
    {
        static GpuShader Shader(string name, byte last) => new(name, [3, 2, 0x23, 7, .. new byte[16], last, 0, 0, 0]);
        GpuPipeline Made() => new("p") { Vertex = Shader("v", 1), Fragment = Shader("f", 1), Compute = Shader("c", 1), Color = GpuFormat.Rgba8, Depth = true, Samples = 4 };
        GpuPipeline one = Made();
        Assert.Equal(one, Made());
        Assert.Equal(one.GetHashCode(), Made().GetHashCode());
        GpuPipeline[] others =
        [
            one with { Name = "q" }, one with { Vertex = Shader("v", 2) }, one with { Fragment = Shader("f", 2) }, one with { Compute = Shader("c", 2) },
            one with { Color = GpuFormat.Bgra8 }, one with { Depth = false }, one with { Samples = 1 }, one with { Blend = GpuBlend.ByAlpha }, one with { DepthKept = true }, one with { FrontOnly = true },
        ];
        Assert.Equal(typeof(GpuPipeline).GetProperties().Length, others.Length); // a field added is compared here too
        Assert.All(others, other => Assert.NotEqual(one, other));
        Assert.NotEqual(one with { Blend = GpuBlend.ByAlpha }, one with { Blend = GpuBlend.Premultiplied });
    }

    [Fact]
    public void AFileThatCannotBeUsedCostsAWarning() => InFolder(folder =>
    {
        List<string> Start(string at)
        {
            var warnings = new List<string>();
            CpuDevice.Run(device => Assert.Equal(16 * 16 * 4, Sample.Render(device, "triangle", 16, 16).Length), pipelines: at, warnings: warnings);
            return warnings;
        }
        Assert.Empty(Start(folder)); // no file yet
        string file = Assert.Single(Directory.GetFiles(folder));
        byte[] good = File.ReadAllBytes(file);
        Assert.Empty(Start(folder)); // the good one
        byte[] With(int at) { byte[] all = [.. good]; all[at] ^= 1; return all; }
        foreach (var (bytes, says) in ((byte[], string)[])[(good[..^5], "it is cut"), (With(good.Length - 1), "it is damaged"), (With(0), "it is not one"), ([], "it is not one")])
        {
            File.WriteAllBytes(file, bytes);
            Assert.Contains(says, Assert.Single(Start(folder)));
            Assert.Empty(Start(folder)); // a whole one was written over it
        }
        Assert.Single(Directory.GetFiles(folder));
        string blocked = Path.Combine(file, "below a file");
        Assert.Contains("cannot be written", Assert.Single(Start(blocked)));
    });

    [Fact]
    public void AFileOfAnotherCardOrDriverIsNotUsed() => InFolder(folder =>
    {
        var warnings = new List<string>();
        byte[] driver = [.. Enumerable.Range(0, 16).Select(i => (byte)i)], data = [32, 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0, .. driver, 9];
        var file = new PipelineFile(folder, 2, 3, driver, warnings.Add);
        file.Save(data);
        Assert.Equal(data, new PipelineFile(folder, 2, 3, driver, warnings.Add).Load());
        Assert.Empty(warnings);
        foreach (var other in (PipelineFile[])[new(folder, 4, 3, driver, warnings.Add), new(folder, 2, 4, driver, warnings.Add), new(folder, 2, 3, new byte[16], warnings.Add)])
        {
            Assert.Empty(other.Load()); // its name is another
            File.Copy(file.Path, other.Path);
            Assert.Empty(other.Load());
            Assert.Contains("another card or driver", Assert.Single(warnings));
            warnings.Clear();
        }
    });

    [Fact]
    public void APipelineMadeAfterLoadingIsNamed()
    {
        var warnings = new List<string>();
        CpuDevice.Run(device =>
        {
            var made = new GpuPipeline("cells") { Compute = Sample.Shader("compute.comp") };
            device.Destroy(device.CreatePipeline(made));
            Assert.Empty(warnings);
            device.EndLoading();
            device.Destroy(device.CreatePipeline(made with { Name = "forgotten" }));
        }, warnings: warnings);
        Assert.Contains("'forgotten' was made after loading", Assert.Single(warnings));
    }

#if DEBUG
    [Fact]
    public void AChangedShaderIsSeenAndABrokenOneIsNot() => InFolder(folder => CpuDevice.Run(device =>
    {
        string[] files = [Path.Combine(folder, "triangle.vert"), Path.Combine(folder, "triangle.frag")];
        foreach (string file in files) File.Copy(Path.Combine(CpuDevice.Root, "tools", "Rts.GpuLab", "Shaders", Path.GetFileName(file)), file);
        var said = new List<string>();
        TextureHandle target = device.CreateTexture("test", "picture", 32, 32, GpuFormat.Rgba8Srgb, GpuTextureUse.ColorTarget);
        using Sample sample = Sample.Create("triangle", device, GpuFormat.Rgba8Srgb);
        using var reload = new ShaderReload(device, files, [], said.Add);
        byte[] Picture()
        {
            sample.Draw(device.BeginFrame(), target, 0);
            device.EndFrame();
            return device.Read(target);
        }
        void Change(string shader, int minute)
        {
            File.WriteAllText(files[1], shader);
            File.SetLastWriteTimeUtc(files[1], DateTime.UtcNow.AddMinutes(minute));
            said.Clear();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (said.Count == 0 && clock.Elapsed.TotalSeconds < 30)
            {
                reload.Check();
                Thread.Sleep(5);
            }
        }
        byte[] before = Picture();
        string first = File.ReadAllText(files[1]);
        Assert.False(reload.Check()); // nothing changed
        Change(first.Replace("vec4(color, 1)", "vec4(1, 0, 1, 1)"), 1);
        Assert.Equal("shaders reloaded, pipelines made again: 1", Assert.Single(said));
        byte[] after = Picture();
        Assert.NotEqual(before, after);
        Assert.Equal([255, 0, 255, 255], after.AsSpan((20 * 32 + 16) * 4, 4).ToArray());
        Change("#version 460\nlayout(location = 0) out vec4 result;\nvoid main() { result = nothing; }\n", 2);
        Assert.Contains("triangle.frag(3): error SHADER: 'nothing'", Assert.Single(said));
        Assert.Equal(after, Picture());
        Change(first, -60); // git or a copy brings the file back with its old time
        Assert.Equal("shaders reloaded, pipelines made again: 1", Assert.Single(said));
        Assert.Equal(before, Picture());
        device.Destroy(target);
    }));
#endif
}
