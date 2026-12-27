using System.Runtime.InteropServices;

namespace Rts.Gpu;

/// <summary>One draw of <see cref="GpuCommands.DrawIndexedIndirect"/> as the card reads it (VkDrawIndexedIndirectCommand): 20 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct IndexedDraw
{
    public uint Indices, Instances, FirstIndex;

    /// <summary>Added to every index: where the mesh begins in the buffer of corners. Counts in gl_VertexIndex.</summary>
    public int FirstVertex;

    /// <summary>Counts in gl_InstanceIndex: the row a shader reads first.</summary>
    public uint FirstInstance;
}
