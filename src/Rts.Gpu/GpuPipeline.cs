using System.Runtime.InteropServices;
using Vortice.Vulkan;

namespace Rts.Gpu;

/// <summary>A compiled shader (SPIR-V) under the name of its file. Equal when name and code are.</summary>
public sealed class GpuShader : IEquatable<GpuShader>
{
    public string Name { get; }

    /// <summary>Words and not bytes: the driver wants them aligned, which an embedded resource does not promise.</summary>
    internal readonly uint[] Words;

    public GpuShader(string name, ReadOnlySpan<byte> spirv)
    {
        if (spirv.Length < 20 || spirv.Length % 4 != 0 || MemoryMarshal.Read<uint>(spirv) != 0x07230203) throw new GpuException($"shader '{name}': these {spirv.Length} bytes are not SPIR-V");
        (Name, Words) = (name, MemoryMarshal.Cast<byte, uint>(spirv.ToArray()).ToArray());
    }

    /// <summary>It reads parameters (GpuCommands.Push).</summary>
    internal bool TakesParameters() => Declares(9); // PushConstant

    /// <summary>It gives something to the next stage: of a fragment shader, a color.</summary>
    internal bool HasOutput() => Declares(3); // Output

    /// <summary>One of its words declares a variable (OpVariable, 59) of this storage class of SPIR-V.</summary>
    private bool Declares(uint storage)
    {
        const int Header = 5, OpVariable = 59;
        for (int at = Header; at < Words.Length && Words[at] >> 16 > 0; at += (int)(Words[at] >> 16))
            if ((Words[at] & 0xFFFF) == OpVariable && Words[at + 3] == storage) return true;
        return false;
    }

    public bool Equals(GpuShader? other) => other != null && Name == other.Name && Words.AsSpan().SequenceEqual(other.Words);
    public override bool Equals(object? other) => Equals(other as GpuShader);
    public override int GetHashCode() => HashCode.Combine(Name, Words.Length);
}

/// <summary>How a color comes over what the target holds; the default replaces it.</summary>
public readonly record struct GpuBlend
{
    internal bool Blends { get; private init; }

    /// <summary>What the color is multiplied by before it is added.</summary>
    internal VkBlendFactor Source { get; private init; }

    /// <summary>The shader gives a color, and how much of it covers what is there.</summary>
    public static readonly GpuBlend ByAlpha = new() { Blends = true, Source = VkBlendFactor.SrcAlpha };

    /// <summary>The shader gives the color already multiplied by its alpha. With alpha 0 it only adds light: so smoke and glow are one pipeline, and one draw in the order of its rows.</summary>
    public static readonly GpuBlend Premultiplied = new() { Blends = true, Source = VkBlendFactor.One };
}

/// <summary>
/// What a pipeline is made from. It draws triangles (<see cref="Vertex"/>, and <see cref="Fragment"/> unless only depth is
/// written; with depth alone it can make holes), without culling, or it computes (<see cref="Compute"/>). Two equal records make the same pipeline.
/// </summary>
public sealed record GpuPipeline(string Name)
{
    public GpuShader? Vertex { get; init; }
    public GpuShader? Fragment { get; init; }
    public GpuShader? Compute { get; init; }

    /// <summary>The format of the target it draws into; null: only depth, and then a fragment shader that gives a color is refused.</summary>
    public GpuFormat? Color { get; init; }

    /// <summary>Tests and writes depth; the nearer (greater) wins.</summary>
    public bool Depth { get; init; }

    /// <summary>Of <see cref="Depth"/> only the test: what is drawn leaves no depth, and what is equally near is drawn too. So a sky at depth 0 comes only
    /// where nothing is, and what is blended does not hide what comes after it.</summary>
    public bool DepthKept { get; init; }

    /// <summary>How its color comes over what the target holds; nothing said: it replaces it.</summary>
    public GpuBlend Blend { get; init; }

    /// <summary>Leaves out the triangles seen from behind: those whose corners go round with the clock on the screen. For models that are closed.</summary>
    public bool FrontOnly { get; init; }

    /// <summary>1, or 4 with anti-aliasing: the same as its targets.</summary>
    public int Samples { get; init; } = 1;
}

internal sealed class PipelineRecord
{
    public required GpuPipeline Made;
    public VkPipeline Pipeline;
    public string Name => Made.Name;
    public bool Compute => Made.Compute != null;
    /// <summary>One of its shaders does.</summary>
    public required bool TakesParameters;
}
