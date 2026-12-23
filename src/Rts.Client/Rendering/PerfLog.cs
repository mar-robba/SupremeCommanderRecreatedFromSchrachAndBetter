using System.Diagnostics;
using Rts.Sim.Snapshot;

namespace Rts.Client.Rendering;

/// <summary><c>--perf-log</c>: once per second prints fps, the frame stage breakdown, allocations and the sim tick time.</summary>
public static class PerfLog
{
    public static bool Enabled;
    private static long _last;
    private static int _frames;

    public static void Tick(FrameProfiler prof, PerfOverlay perf, SimSnapshot cur)
    {
        if (!Enabled) return;
        _frames++;
        long now = Stopwatch.GetTimestamp();
        if (_last == 0) { _last = now; _frames = 0; return; }
        double s = (now - _last) / (double)Stopwatch.Frequency;
        if (s < 1.0) return;
        Print(prof, cur, s);
        _last = now;
        _frames = 0;
    }

    /// <summary>The line costs about 30 ms to make and write: outside the frame, or it would be every run's worst one. In a method of its own,
    /// so that its closure is made once per second and not every frame.</summary>
    private static void Print(FrameProfiler prof, SimSnapshot cur, double s) => PerfRun.Outside(() =>
        Console.WriteLine($"perf-log: {_frames / s:F0} fps, units {cur.UnitCount}, sim {cur.TickDurationMs:F2} ms, gc0 {GC.CollectionCount(0)} gc2 {GC.CollectionCount(2)} | unit tris {UnitRenderer.FullTriangles / 1000}k + lod {UnitRenderer.LodTriangles / 1000}k ({UnitRenderer.LodUnits} lod units) + cad {UnitRenderer.CadTriangles / 1000}k ({UnitRenderer.CadUnits} cad units) | {prof.TakeWindow()}{PerfRun.TakeWindow()}"));
}
