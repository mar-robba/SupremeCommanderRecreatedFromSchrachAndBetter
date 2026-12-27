using Rts.Gpu;

// The devices share the processor's threads, and a driver's memory is large: one test at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Rts.Gpu.Tests;

/// <summary>
/// A device on the processor-only driver with the validation layer required: where one of the two is missing the tests
/// fail and name the package to install, they never pass in silence.
/// </summary>
internal static class CpuDevice
{
    /// <summary>The checkout these tests were built from.</summary>
    public static string Root
    {
        get
        {
            DirectoryInfo? dir = new(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Rts.slnx"))) dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("no Rts.slnx above " + AppContext.BaseDirectory);
        }
    }

    /// <summary>Runs a test on a device of its own. One message of the validation layer, or one error of ours, fails it.</summary>
    public static void Run(Action<GpuDevice> body, int ringBytes = 1 << 20, IGpuSurfaceSource? surface = null, string? pipelines = null, List<string>? warnings = null)
    {
        List<GpuMessage> faults = Faults(body, ringBytes, surface, pipelines, warnings);
        Assert.True(faults.Count == 0, "messages of the validation layer:\n" + string.Join("\n", faults.Select(f => f.Text)));
    }

    /// <summary>Runs a test that makes a mistake on purpose, and returns what was reported, the end of the device included.</summary>
    public static List<GpuMessage> Faults(Action<GpuDevice> body, int ringBytes = 1 << 20, IGpuSurfaceSource? surface = null, string? pipelines = null, List<string>? warnings = null)
    {
        var faults = new List<GpuMessage>();
        var options = new GpuOptions
        {
            Kind = GpuKind.Cpu, Validation = GpuValidation.Required, UploadRingBytes = ringBytes, Surface = surface, PipelineFolder = pipelines,
            OnMessage = m =>
            {
                if (m.Severity == GpuSeverity.Warning && m.Text.Contains("pipeline")) warnings?.Add(m.Text);
                if (m.Validation || m.Severity == GpuSeverity.Error) lock (faults) faults.Add(m);
            },
        };
        using (var device = new GpuDevice(options)) body(device);
        return faults;
    }
}
