using System.Diagnostics;
using System.Text;

namespace Rts.Client.Rendering;

/// <summary>(R1) The loops of the frame path that visit every unit of the snapshot (plan track R, 1.1). Append-only:
/// the log prints the names.</summary>
public enum UnitLoop
{
    Gather, Status, DamageFx, Contrails, Shields, Drones, Teleport, Builders, BuilderFx, Fatboy, Icons, HealthBars, HealthTicks,
    Upgrades, MinimapDots, AudioMotion, AudioLoops, Avatars, ExpAlert, Wakes, Music, AlertDamage, OrdersShift, RangesShift, Picking,
}

/// <summary>
/// (R1) CPU time of each <see cref="UnitLoop"/>, main thread only. One line above the loop:
/// <c>using (LoopTimer.Time(UnitLoop.X))</c>. It costs two timestamps when on and one test of a static bool when off, and
/// unlike <see cref="FrameProfiler.Sub"/> it neither flushes raylib's batch nor takes a GPU mark. The times lie INSIDE
/// the profiler's stages (they explain a stage, they do not add to it).
/// </summary>
public static class LoopTimer
{
    /// <summary>Set by <see cref="PerfRun.Start"/> only (--perf-log and screenshot runs).</summary>
    public static bool Enabled;
    private static readonly int N = Enum.GetValues<UnitLoop>().Length;
    private static readonly long[] _frame = new long[N], _window = new long[N], _run = new long[N];
    private static int _windowFrames, _runFrames;

    public static Scope Time(UnitLoop loop) => new(loop, Enabled ? Stopwatch.GetTimestamp() : 0);

    public readonly struct Scope(UnitLoop loop, long start) : IDisposable
    {
        public void Dispose()
        {
            if (start != 0) _frame[(int)loop] += Stopwatch.GetTimestamp() - start;
        }
    }

    /// <summary>End of a frame; one of the warm-up (<paramref name="counted"/> false) is forgotten.</summary>
    public static void EndFrame(bool counted)
    {
        if (!Enabled) return;
        for (int i = 0; i < N; i++)
        {
            if (counted) { _window[i] += _frame[i]; _run[i] += _frame[i]; }
            _frame[i] = 0;
        }
        if (counted) { _windowFrames++; _runFrames++; }
    }

    public static string TakeWindow()
    {
        var s = Format(_window, _windowFrames);
        Array.Clear(_window);
        _windowFrames = 0;
        return s;
    }

    public static string Summary() => Format(_run, _runFrames);

    /// <summary>What the sites cost a game that measures nothing: one pass over a timer that is off, in a loop, times the sites.</summary>
    public static string OffCost()
    {
        if (Enabled) return "";
        const int n = 20_000_000;
        long best = long.MaxValue;
        for (int round = 0; round < 5; round++) // the JIT replaces the loop while it runs: the best round is the compiled one
        {
            long t = Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++)
                using (Time((UnitLoop)(i & 15))) { }
            best = Math.Min(best, Stopwatch.GetTimestamp() - t);
        }
        double ns = best * 1e9 / Stopwatch.Frequency / n;
        return $"unit loops: a timer that is off costs {ns:F2} ns, {N} sites = {ns * N / 1000:F3} us a frame";
    }

    private static string Format(long[] ticks, int frames)
    {
        double k = 1000.0 / Stopwatch.Frequency / Math.Max(1, frames);
        var sb = new StringBuilder($"unit loops ms: total={ticks.Sum() * k:F3}");
        foreach (int i in Enumerable.Range(0, N).Where(i => ticks[i] > 0).OrderByDescending(i => ticks[i]))
            sb.Append($" {(UnitLoop)i}={ticks[i] * k:F3}");
        return sb.ToString();
    }
}
