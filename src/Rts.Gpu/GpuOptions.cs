namespace Rts.Gpu;

public enum GpuKind { Other, Integrated, Discrete, Virtual, Cpu }

/// <summary>The Khronos validation layer: off, on when it is installed, or an error when it is not.</summary>
public enum GpuValidation { Off, IfPresent, Required }

public enum GpuSeverity { Info, Warning, Error }

/// <summary>A line for the log. <paramref name="Validation"/>: it comes from the validation layer, so it is a fault of ours.</summary>
public readonly record struct GpuMessage(GpuSeverity Severity, bool Validation, string Text);

/// <summary>A card, as listed by <see cref="GpuDevice.ListAdapters"/>. <paramref name="Missing"/> is empty when it can be used.</summary>
public sealed record GpuAdapterInfo(int Index, string Name, GpuKind Kind, string ApiVersion, string Driver, IReadOnlyList<string> Missing)
{
    public override string ToString() =>
        $"{Index}: {Name} ({Kind}), Vulkan {ApiVersion}, driver {Driver}" + (Missing.Count == 0 ? "" : ", missing: " + string.Join(", ", Missing));
}

/// <summary>What a card may lack: each has another way (track R section 4.2).</summary>
public sealed record GpuFeatures(bool DrawIndirectCount, bool MemoryBudget, bool FaultReport, bool PassMarkers)
{
    public override string ToString() =>
        $"draw count from a buffer: {YesNo(DrawIndirectCount)}, memory budget: {YesNo(MemoryBudget)}, " +
        $"fault report: {YesNo(FaultReport)}, pass markers: {YesNo(PassMarkers)}";

    static string YesNo(bool value) => value ? "yes" : "no";
}

/// <summary>
/// Where a window comes from, so that this project does not name the window library. The surface belongs to the
/// swapchain once made.
/// </summary>
public interface IGpuSurfaceSource
{
    /// <summary>The Vulkan instance extensions the window system wants.</summary>
    IReadOnlyList<string> InstanceExtensions { get; }

    /// <summary>Makes a VkSurfaceKHR for this VkInstance and returns it as a number.</summary>
    ulong CreateSurface(nint instance);

    /// <summary>The drawable size in pixels; 0 when the window cannot be drawn to (minimised).</summary>
    (int Width, int Height) PixelSize { get; }
}

public sealed record GpuOptions
{
    /// <summary>The card by number (<c>--gpu n</c>); null: the best one that has what is required.</summary>
    public int? Adapter { get; init; }

    /// <summary>Only cards of this kind (the tests ask for <see cref="GpuKind.Cpu"/>).</summary>
    public GpuKind? Kind { get; init; }

    public GpuValidation Validation { get; init; } =
#if DEBUG
        GpuValidation.IfPresent;
#else
        GpuValidation.Off;
#endif

    /// <summary>The window to draw to later; null: only drawing without a window.</summary>
    public IGpuSurfaceSource? Surface { get; init; }

    /// <summary>Called for every message, from any thread.</summary>
    public Action<GpuMessage>? OnMessage { get; init; }

    /// <summary>The memory uploads pass through. A larger upload is cut in pieces.</summary>
    public int UploadRingBytes { get; init; } = 16 << 20;

    /// <summary>Where compiled pipelines are kept between runs; null: nowhere.</summary>
    public string? PipelineFolder { get; init; }
}
