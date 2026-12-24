using System.Runtime.InteropServices;
using Rts.Gpu;

namespace Rts.Client.Tests;

/// <summary>A device on the processor-only driver for the tests of the unit tables: one message of the validation layer fails the test, or a pipeline made after loading.</summary>
internal static class UnitGpu
{
    /// <summary>One device at a time: Vulkan's loader walks its list of all instances and devices without a lock when an object gets its name
    /// (loader_get_icd_and_device), and dies when another thread of the test program makes or frees a device in that moment. The game has one.</summary>
    internal static readonly Lock Alone = new();

    public static void Run(Action<GpuDevice> body)
    {
        lock (Alone) RunAlone(body);
    }

    static void RunAlone(Action<GpuDevice> body)
    {
        var faults = new List<string>();
        using (var device = new GpuDevice(new GpuOptions
        {
            Kind = GpuKind.Cpu, Validation = GpuValidation.Required, UploadRingBytes = 4 << 20,
            OnMessage = m => { if (m.Validation || m.Severity == GpuSeverity.Error || m.Text.Contains("made after loading")) lock (faults) faults.Add(m.Text); },
        })) body(device);
        Assert.True(faults.Count == 0, "messages of the device:\n" + string.Join("\n", faults));
    }

    public static GpuShader Shader(string name)
    {
        using Stream stream = typeof(UnitGpu).Assembly.GetManifestResourceStream(name + ".spv") ?? throw new FileNotFoundException(name);
        byte[] code = new byte[stream.Length];
        stream.ReadExactly(code);
        return new GpuShader(name, code);
    }

    public static BufferHandle Filled<T>(GpuDevice device, string name, ReadOnlySpan<T> rows) where T : unmanaged
    {
        BufferHandle buffer = device.CreateBuffer("test", name, rows.Length * Marshal.SizeOf<T>());
        device.Upload(buffer, 0, rows);
        return buffer;
    }
}
