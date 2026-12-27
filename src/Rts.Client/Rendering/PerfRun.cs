using System.Diagnostics;
using System.Text;
using Rts.Platform;

namespace Rts.Client.Rendering;

/// <summary>
/// (R1) One measured run (--perf-log or --screenshot): the header line, the whole CPU frame and the frame interval
/// with their percentiles and worst frame, driver time, unit loops, memory. The CPU frame goes from the return of one
/// buffer swap to the start of the next; the interval from swap to swap, so interval - CPU = swap, FPS cap and vsync wait.
/// Off (<see cref="On"/> false) nothing here runs and no driver call is wrapped.
/// </summary>
public static class PerfRun
{
    public static bool On { get; private set; }
    /// <summary>--perf-plain: frame times and stages only, no driver wrappers and no loop timers: the same scene with and without
    /// it gives the price of the instruments.</summary>
    public static bool Plain;
    private static readonly FrameTimes _cpu = new(), _interval = new();
    private static MachineProbe? _probe;
    private static FrameProfiler? _prof;
    private static long _lastSwap, _beforeSwap, _swapTicks, _swapDriver;
    private static (long Upload, long Draw, long Other, long Calls) _drv0, _drvW;
    private static int _frames, _windowFrames, _gc;
    private static string _worstCpu = "", _worstInterval = "";

    /// <summary>Right after the window opened: before anybody keeps a pointer to a driver function.</summary>
    public static void Start()
    {
        On = true;
        LoopTimer.Enabled = !Plain;
        if (!Plain) DriverTimer.Install();
        _probe = new MachineProbe();
    }

    /// <summary>The run's header. After the settings are applied.</summary>
    public static void PrintHeader(string preset)
    {
        if (On) Console.WriteLine($"perf-run: {GpuMemory.DriverInfo()} | window {GameWindow.Width()}x{GameWindow.Height()} | render scale {(PostFx.RenderScaleCli > 0 ? PostFx.RenderScaleCli.ToString("F2") : "preset")} | preset {preset} | vsync {(GameWindow.HasFlag(WindowFlags.VSyncHint) ? "asked" : "off")} | fixed clock {(FrameClock.Fixed ? "on" : "off")} | instruments {(Plain ? "plain" : "full")} | build {(IsDebug ? "Debug" : "Release")}");
    }

#if DEBUG
    private const bool IsDebug = true;
#else
    private const bool IsDebug = false;
#endif

    /// <summary>Called by the profiler at the end of a game frame; <paramref name="counted"/> = past the warm-up.</summary>
    public static void GameFrame(FrameProfiler prof, bool counted)
    {
        if (!On) return;
        LoopTimer.EndFrame(counted);
        if (counted) _prof = prof;
    }

    /// <summary>Work inside a frame that is not the game's: the picture of the run, read before the swap and written as PNG, would
    /// always be the worst frame. Its time is in no number; what raylib still held is drawn first, that part is ours.</summary>
    public static void Outside(Action work)
    {
        if (!On) { work(); return; }
        Draw3D.Flush();
        long from = Stopwatch.GetTimestamp();
        DriverTimer.Paused = true;
        work();
        DriverTimer.Paused = false;
        if (_lastSwap != 0) _lastSwap += Stopwatch.GetTimestamp() - from;
    }

    public static void BeforeSwap()
    {
        if (!On) return;
        _beforeSwap = Stopwatch.GetTimestamp();
        _swapDriver = DriverTimer.Ticks;
    }

    public static void AfterSwap()
    {
        if (!On) return;
        long now = Stopwatch.GetTimestamp(), last = _lastSwap;
        _lastSwap = now;
        GpuMemory.Claim("other"); // made outside a profiled stage (menus, loading)
        int gc = GC.CollectionCount(0);
        if (_prof is { } prof && last != 0)
        {
            if (_frames == 0) { _drv0 = _drvW = DriverTimer.Totals; _gc = gc; _probe!.Restart(); }
            // GameWindow.EndFrame first draws what raylib still holds: that part is ours, not the swap.
            long flush = DriverTimer.Ticks - _swapDriver, swap = now - _beforeSwap - flush;
            double k = 1000.0 / Stopwatch.Frequency, cpu = (now - last - swap) * k, interval = (now - last) * k;
            _swapTicks += swap;
            _frames++;
            _windowFrames++;
            if (_cpu.Add(cpu)) _worstCpu = $"frame {_frames}: {prof.Blame(cpu)}, gc {gc - _gc}";
            if (_interval.Add(interval)) _worstInterval = $"frame {_frames}: {(swap * k > interval / 2 ? $"swap / wait {swap * k:F2}" : prof.Blame(cpu))}, gc {gc - _gc}";
        }
        _gc = gc;
        _prof = null;
    }

    private static string Driver((long Upload, long Draw, long Other, long Calls) from, int frames)
    {
        if (!DriverTimer.Installed) return Plain ? "driver ms: n/a (--perf-plain)" : "driver ms: n/a (raylib does not export the function table here)";
        var t = DriverTimer.Totals;
        double k = 1000.0 / Stopwatch.Frequency / Math.Max(1, frames);
        double u = (t.Upload - from.Upload) * k, d = (t.Draw - from.Draw) * k, o = (t.Other - from.Other) * k;
        return $"driver ms: total={u + d + o:F2} upload={u:F2} draw={d:F2} other={o:F2} calls={(t.Calls - from.Calls) / Math.Max(1, frames)}";
    }

    /// <summary>The lines --perf-log adds every second.</summary>
    public static string TakeWindow()
    {
        if (!On) return "";
        var s = $"\n{Driver(_drvW, _windowFrames)}\n{LoopTimer.TakeWindow()}";
        _drvW = DriverTimer.Totals;
        _windowFrames = 0;
        return s;
    }

    /// <summary>The whole run after the warm-up. Asks the driver for the sizes of everything: only at the end.</summary>
    public static string Summary()
    {
        if (!On || _frames == 0) return "";
        var sb = new StringBuilder();
        sb.Append($"\nrun frames: {_frames}\ncpu frame ms: {_cpu} | worst {_worstCpu}\ninterval ms: {_interval} | worst {_worstInterval}");
        sb.Append($"\nswap ms: {_swapTicks * 1000.0 / Stopwatch.Frequency / _frames:F2} (swap, FPS cap and vsync wait, events)");
        sb.Append('\n').Append(Driver(_drv0, _frames)).Append('\n').Append(_probe!.Threads(_frames)).Append('\n').Append(Plain ? LoopTimer.OffCost() : LoopTimer.Summary());
        sb.Append('\n').Append(_probe.Clock()).Append('\n').Append(_probe.Machine()).Append('\n').Append(GpuMemory.Report()).Append('\n').Append(CpuMemory.Report());
        return sb.ToString();
    }
}
