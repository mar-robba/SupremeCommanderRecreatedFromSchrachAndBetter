using Rts.Client.Rendering;
using Xunit;

namespace Rts.Client.Tests;

/// <summary>(R1) The pure parts of the instruments: percentiles, GPU clock files, driver thread names, the timer that is off.</summary>
public class PerfRunTests
{
    [Fact]
    public void PercentilesAreNearestRank()
    {
        float[] s = Enumerable.Range(1, 200).Select(i => (float)i).ToArray();
        Assert.Equal(100, FrameTimes.Percentile(s, 50));
        Assert.Equal(190, FrameTimes.Percentile(s, 95));
        Assert.Equal(198, FrameTimes.Percentile(s, 99));
        Assert.Equal(200, FrameTimes.Percentile(s, 100));
        Assert.Equal(0, FrameTimes.Percentile([], 95));
    }

    [Fact]
    public void FrameTimesKeepTheLastFramesAndTheSlowestOfAll()
    {
        var t = new FrameTimes(4);
        Assert.True(t.Add(50));
        for (int i = 1; i <= 4; i++) Assert.False(t.Add(i));
        Assert.Equal(4, t.Count);
        Assert.Equal(50, t.Max); // the slowest left the window, not the record
        Assert.False(t.Add(50)); // a tie is not a new worst frame
    }

    [Theory]
    [InlineData("1885000000\n", 1885)]
    [InlineData("0: 800Mhz \n1: 1904Mhz *\n2: 2700Mhz \n", 1904)]
    [InlineData("0: 800Mhz \n", -1)]
    [InlineData("", -1)]
    public void GpuClockIsReadFromBothFiles(string text, double mhz) => Assert.Equal(mhz, MachineProbe.ParseClock(text));

    [Theory]
    [InlineData("gl0", true)]
    [InlineData("gdrv0", true)]
    [InlineData("cs0", true)]
    [InlineData("perf-probe", false)]
    public void MesaThreadsAreKnownByName(string queue, bool driver) => Assert.Equal(driver, MachineProbe.IsDriverThread(queue));

    [Fact]
    public void AFileThatIsNotOursOnlyLosesANumber()
    {
        Assert.True(MachineProbe.Unreadable(new UnauthorizedAccessException()));
        Assert.True(MachineProbe.Unreadable(new FileNotFoundException()));
        Assert.False(MachineProbe.Unreadable(new NullReferenceException()));
    }

    [Fact]
    public void ALoopTimerThatIsOffAllocatesNothingAndCountsNothing()
    {
        Assert.False(LoopTimer.Enabled); // only PerfRun.Start turns it on
        using (LoopTimer.Time(UnitLoop.Gather)) { }
        long a = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            using (LoopTimer.Time(UnitLoop.Gather)) { }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - a);
        Assert.DoesNotContain("Gather", LoopTimer.Summary());
        Assert.False(DriverTimer.Installed); // the driver's own functions are in place
    }

    private sealed class Holder { public int[] A = new int[1000]; public Holder? Next; public (string, long)[] Pairs = [("ab", 1), ("cd", 2)]; public Action? Skipped; }

    [Fact]
    public void ManagedMemoryIsWalkedOnceThroughCyclesAndSharedObjects()
    {
        var a = new Holder();
        var big = new byte[1 << 20];
        a.Skipped = () => GC.KeepAlive(big); // a delegate is no owner of what it reaches
        a.Next = new Holder { A = a.A, Next = a };
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        long bytes = CpuMemory.SizeOf(a, seen);
        // one array of 4,000 bytes, two holders, two arrays of pairs of 16 bytes, two interned strings of 26
        Assert.InRange(bytes, 4000 + 2 * 26, 4000 + 500);
        Assert.Equal(0, CpuMemory.SizeOf(a.Next, seen)); // the first root had it
    }
}
