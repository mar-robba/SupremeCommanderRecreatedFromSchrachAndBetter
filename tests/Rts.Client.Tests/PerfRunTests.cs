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

    [Theory]
    [InlineData("Mains//1/;Battery///68", true, "mains, profile p")]
    [InlineData("Mains//0/;Battery///67", false, "battery 67 %, profile p")]
    [InlineData("Mains//0/;Battery///67;USB/System/1/", true, "mains, profile p")] // charged through USB-C
    [InlineData("Battery/Device//80", null, "n/a, profile p")] // a desktop PC with a wireless mouse
    [InlineData("", null, "n/a, profile p")]
    public void PowerIsReadFromTheSupplies(string files, bool? mains, string text)
    {
        var s = MachineState.Supply(files.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Split('/')).Select(f => (f[0], f[1], f[2], f[3])));
        Assert.Equal(mains, s.Mains);
        Assert.Equal(text, new MachineState(s.Mains, s.Battery, "p").ToString());
    }

    [Fact]
    public void AChangeOfPowerDuringTheRunIsSaidAndAPercentLessIsNot()
    {
        var a = new MachineState(false, 67, "balanced");
        Assert.Equal("power: battery 67 %, profile balanced", MachineState.Line(a, a with { Battery = 66 }));
        Assert.Contains("CHANGED during the run to mains", MachineState.Line(a, a with { Mains = true }));
        Assert.Contains("CHANGED during the run to battery 67 %, profile performance", MachineState.Line(a, a with { Profile = "performance" }));
    }

    [Theory]
    [InlineData("performance\n", "performance")]
    [InlineData("power-saver", "power-saver")]
    [InlineData("", "n/a")]
    [InlineData("Failed to connect to the bus\n", "n/a")]
    public void ProfileIsOneWord(string text, string profile) => Assert.Equal(profile, MachineState.ParseProfile(text));

    [Theory]
    [InlineData("41 (Rts) Client) S 1 1 1 0 -1 4 0 0 0 0 1 2 0 0 20 0 9 0 5 6 7 8 9 10 11 12 13 0 0 0 0 0 0 0 17 13 0 0", 13)]
    [InlineData("41 (x) S 1", -1)]
    [InlineData("", -1)]
    public void TheCoreOfTheMainThreadIsField39(string stat, int core) => Assert.Equal(core, MachineState.ParseCore(stat));

    [Fact]
    public void TheProcessorLineGivesMedianAndLowest()
    {
        Assert.Equal("main thread's core MHz: p50=3300 min=1400 samples=3 | cpu temperature C: max=84", MachineProbe.Cpu([3300, 1400, 3350], 84));
        Assert.Equal("main thread's core MHz: n/a | cpu temperature C: n/a", MachineProbe.Cpu([], 0));
    }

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
        Assert.Equal(0, Allocations.Of(() =>
        {
            for (int i = 0; i < 1000; i++)
                using (LoopTimer.Time(UnitLoop.Gather)) { }
        }));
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
