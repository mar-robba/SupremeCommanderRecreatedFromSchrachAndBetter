using Rts.GpuLab.Samples;

namespace Rts.Gpu.Tests;

/// <summary>The proof scene, small: its full size has a reference picture (<see cref="PictureTests"/>).</summary>
public class ProofTests
{
    const int Side = 128;

    /// <summary>
    /// Two row buffers change places at each tick, the older one filled while the frame before may still read it. After three
    /// ticks the picture is the one that a scene draws which begins at that frame.
    /// </summary>
    [Fact]
    public void TwoRowBuffersThatChangePlacesAreEnough() => CpuDevice.Run(device =>
    {
        const int last = 3 * ProofSample.FramesPerTick + 2;
        byte[] afterTicks = Sample.Render(device, Small(), Side, Side, last, first: 0), fresh = Sample.Render(device, Small(), Side, Side, last);
        Assert.True(fresh.AsSpan().SequenceEqual(afterTicks), "the rows of another tick were drawn");
        Assert.False(fresh.AsSpan().SequenceEqual(Sample.Render(device, Small(), Side, Side, last - 1)), "nothing moves");
    });

    /// <summary>The poses calculated by the processor, which DV1 measures the rows against, draw the same picture but for the rounding.</summary>
    [Fact]
    public void RowsAndMatricesDrawTheSame() => CpuDevice.Run(device =>
    {
        byte[] rows = Sample.Render(device, Small(), Side, Side, 9), matrices = Sample.Render(device, Small(matrices: true), Side, Side, 9);
        int different = Enumerable.Range(0, rows.Length).Count(i => Math.Abs(rows[i] - matrices[i]) > 8);
        Assert.True(different < rows.Length / 100, $"{different} of {rows.Length} values differ");
    });

    static ProofSample Small(bool matrices = false) => new() { Tanks = 512, Detailed = false, Matrices = matrices };
}
