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
        HoldsTanks(device, fresh, last);
    });

    /// <summary>The poses calculated by the processor, which DV1 measures the rows against, draw the same picture but for the rounding.</summary>
    [Fact]
    public void RowsAndMatricesDrawTheSame() => CpuDevice.Run(device =>
    {
        byte[] rows = Sample.Render(device, Small(), Side, Side, 9), matrices = Sample.Render(device, Small(matrices: true), Side, Side, 9);
        int different = Different(rows, matrices);
        Assert.True(different < rows.Length / 1000, $"{different} of {rows.Length} values differ");
        HoldsTanks(device, rows, 9);
    });

    /// <summary>Four rows of the field, two on each side of the place the camera looks at.</summary>
    static ProofSample Small(bool matrices = false, int tanks = 512) => new() { Tanks = tanks, FirstSlot = 106 * 128, Detailed = false, Matrices = matrices };

    /// <summary>Without tanks in the picture these comparisons would say nothing.</summary>
    static void HoldsTanks(GpuDevice device, byte[] picture, int frame)
    {
        int different = Different(picture, Sample.Render(device, Small(tanks: 0), Side, Side, frame));
        Assert.True(different > picture.Length / 20, $"only {different} of {picture.Length} values are of tanks or their shadows");
    }

    static int Different(byte[] a, byte[] b) => Enumerable.Range(0, a.Length).Count(i => Math.Abs(a[i] - b[i]) > 8);
}
