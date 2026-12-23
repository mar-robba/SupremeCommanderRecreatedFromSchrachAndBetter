namespace Rts.Client.Tests;

/// <summary>
/// What a piece of code allocates on its thread. .NET's counter is not exact beside other tests: while another thread allocates large
/// arrays, a window with nothing in it can read some KB. So the piece runs in up to five equal passes and the reading nearest to 0 counts:
/// what the code itself allocates is there in every pass. That holds only if every pass does the same work, which is the caller's duty: a
/// sound, clip or queue that runs out in the first pass leaves the later ones with nothing to measure, and the least reading is 0.
/// </summary>
internal static class Allocations
{
    /// <summary>Bytes of one <paramref name="pass"/>. The caller has warmed it up (compiled, caches filled).</summary>
    public static long Of(Action pass)
    {
        long least = long.MaxValue;
        for (int i = 0; i < 5 && least != 0; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            pass();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (Math.Abs(bytes) < Math.Abs(least)) least = bytes;
        }
        return least;
    }
}
