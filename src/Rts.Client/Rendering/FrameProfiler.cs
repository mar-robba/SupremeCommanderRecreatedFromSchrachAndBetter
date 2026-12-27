using System.Diagnostics;
using System.Text;

namespace Rts.Client.Rendering;

/// <summary>
/// CPU time per stage of the in-game frame (laps between <see cref="Begin"/> and successive <see cref="Lap"/> calls),
/// averaged after a warm-up, plus managed allocations per frame. Printed with the screenshot perf line and by
/// <c>--perf-log</c> (once per second). Costs a few timestamp reads per frame. With <see cref="GpuEnabled"/>
/// (screenshot / --perf-log runs) each stage also gets its GPU time from <see cref="GpuTimer"/> timestamps.
/// </summary>
public sealed class FrameProfiler
{
    /// <summary>Set before the session is created (screenshot and --perf-log runs).</summary>
    public static bool GpuEnabled;
    private readonly GpuTimer? _gpu = GpuEnabled ? new GpuTimer() : null;
    private readonly int[][] _gpuNames = Enumerable.Range(0, GpuTimer.Frames).Select(_ => new int[GpuTimer.MaxMarks]).ToArray();
    private readonly double[] _gpuStage = new double[GpuTimer.MaxMarks];
    private readonly List<double> _gpuSum = new();
    private readonly List<double> _gpuWindow = new();
    private readonly List<string> _passes = new(); // (VK5) on Vulkan the times are those of its passes, not of the stages
    private int _gpuFrames, _gpuWindowFrames, _gpuMark, _gpuSlot;
    private const int Warmup = 30;
    private readonly List<string> _names = new();
    private readonly List<double> _sum = new();
    private readonly List<double> _max = new();
    private readonly List<double> _window = new();
    private readonly List<double> _allocStage = new(); // (10b-2) bytes per stage in the current window
    private long _t, _alloc0, _allocLap;
    private int _frames, _windowFrames;
    private readonly List<double> _cur = new(), _driver = new(), _driverWindow = new(); // (R1) this frame's ms per stage; driver ms per stage
    private long _driverLap;
    private double _allocSum, _allocWindow;

    /// <summary>The profiler of the frame being drawn (null outside a profiled frame).</summary>
    public static FrameProfiler? Active;

    /// <summary>Sub-stage lap from inside a module (e.g. "fx:particles"): splits the enclosing stage. No-op when
    /// no frame is being profiled.</summary>
    public static void Sub(string name) => Active?.Lap(name);

    public void Begin()
    {
        Active = this;
        if (_gpu != null)
        {
            int n = _gpu.BeginFrame(_gpuStage);
            _gpuSlot = (_gpuSlot + 1) % GpuTimer.Frames; // same rotation as GpuTimer (its slot = frame % Frames)
            if (n > 0 && _frames >= Warmup)
            {
                var names = _gpuNames[_gpuSlot];
                for (int i = 0; i < n; i++)
                {
                    int k = names[i + 1];
                    while (_gpuSum.Count <= k) { _gpuSum.Add(0); _gpuWindow.Add(0); }
                    _gpuSum[k] += _gpuStage[i];
                    _gpuWindow[k] += _gpuStage[i];
                }
                _gpuFrames++;
                _gpuWindowFrames++;
            }
            _gpuMark = 0;
            _gpuNames[_gpuSlot][_gpuMark++] = -1;
            _gpu.Mark();
        }
        for (int i = 0; i < _cur.Count; i++) _cur[i] = 0;
        GpuMemory.Claim("other"); // (R1)
        _driverLap = DriverTimer.Ticks;
        _t = Stopwatch.GetTimestamp();
        _alloc0 = GC.GetAllocatedBytesForCurrentThread();
        _allocLap = _alloc0;
    }

    /// <summary>Ends the current stage (time since Begin or the previous Lap) under <paramref name="name"/>.</summary>
    public void Lap(string name)
    {
        long now = Stopwatch.GetTimestamp();
        double ms = (now - _t) * 1000.0 / Stopwatch.Frequency;
        _t = now;
        int i = _names.IndexOf(name);
        if (i < 0) { _names.Add(name); _sum.Add(0); _max.Add(0); _window.Add(0); _allocStage.Add(0); _cur.Add(0); _driver.Add(0); _driverWindow.Add(0); i = _names.Count - 1; }
        long al = GC.GetAllocatedBytesForCurrentThread();
        if (_frames >= Warmup) _allocStage[i] += al - _allocLap;
        _allocLap = al;
        if (_gpu != null && _gpuMark < GpuTimer.MaxMarks)
        {
            _gpuNames[_gpuSlot][_gpuMark++] = i;
            _gpu.Mark();
            _t = Stopwatch.GetTimestamp(); // the batch flush belongs to the stage that queued the draws
            ms = (_t - now) * 1000.0 / Stopwatch.Frequency + ms;
        }
        double driver = 0;
        if (PerfRun.On) // (R1) not in the normal game
        {
            driver = (DriverTimer.Ticks - _driverLap) * 1000.0 / Stopwatch.Frequency;
            _driverLap = DriverTimer.Ticks;
            GpuMemory.Claim(GpuMemory.OwnerOf(name));
        }
        _cur[i] += ms;
        if (_frames < Warmup) return;
        _driver[i] += driver;
        _driverWindow[i] += driver;
        _sum[i] += ms;
        _window[i] += ms;
        if (ms > _max[i]) _max[i] = ms;
    }

    /// <summary>Call once at the end of the frame.</summary>
    public void End()
    {
        Active = null;
        if (Gfx.Vulkan && _frames >= Warmup) PassTimes();
        if (_frames >= Warmup)
        {
            double a = GC.GetAllocatedBytesForCurrentThread() - _alloc0;
            _allocSum += a;
            _allocWindow += a;
            _windowFrames++;
        }
        PerfRun.GameFrame(this, _frames >= Warmup);
        _frames++;
    }

    /// <summary>(VK5) The times of the last frame that the card has finished.</summary>
    private void PassTimes()
    {
        var times = Gfx.Frame.Device.PassTimes;
        if (times.Count == 0) return;
        for (int n = 0; n < times.Count; n++)
        {
            int i = _passes.IndexOf(times[n].Pass);
            if (i < 0) { i = _passes.Count; _passes.Add(times[n].Pass); _gpuSum.Add(0); _gpuWindow.Add(0); }
            _gpuSum[i] += times[n].Milliseconds;
            _gpuWindow[i] += times[n].Milliseconds;
        }
        _gpuFrames++;
        _gpuWindowFrames++;
    }

    /// <summary>(R1) The stage that took the most more than its own mean in the frame just ended, against
    /// <paramref name="frameMs"/> = the whole CPU frame ("outside" = the part in no stage).</summary>
    public string Blame(double frameMs)
    {
        int worst = -1;
        double over = 0;
        for (int i = 0; i < _cur.Count; i++)
            if (_cur[i] - _sum[i] / Measured > over) { over = _cur[i] - _sum[i] / Measured; worst = i; }
        double outside = frameMs - _cur.Sum();
        return outside > over ? $"outside the stages {outside:F2}" : worst < 0 ? "no stage" : $"{_names[worst]} {_cur[worst]:F2} (mean {_sum[worst] / Measured:F2})";
    }

    private int Measured => Math.Max(1, _frames - Warmup);

    /// <summary>Average ms per stage over the whole run (largest first) and allocations per frame.</summary>
    public string Summary() => Format(_sum, Measured, _allocSum, withMax: true) + FormatDriver(_driver, Measured) + FormatGpu(_gpuSum, _gpuFrames);

    private bool HasGpuTimes => _gpu is { Ok: true } || Gfx.Vulkan;

    /// <summary>(V13) Mean GPU ms per frame of the current window (since the last <see cref="TakeWindow"/>); -1 = no
    /// GPU timer or no frame measured yet.</summary>
    public double GpuWindowMs => !HasGpuTimes || _gpuWindowFrames == 0 ? -1 : _gpuWindow.Sum() / _gpuWindowFrames;

    /// <summary>Averages since the previous call (for --perf-log), then resets the window.</summary>
    public string TakeWindow()
    {
        var s = Format(_window, Math.Max(1, _windowFrames), _allocWindow, withMax: false) + FormatDriver(_driverWindow, Math.Max(1, _windowFrames)) + FormatGpu(_gpuWindow, _gpuWindowFrames);
        for (int i = 0; i < _window.Count; i++) { _window[i] = 0; _allocStage[i] = 0; _driverWindow[i] = 0; }
        for (int i = 0; i < _gpuWindow.Count; i++) _gpuWindow[i] = 0;
        _gpuWindowFrames = 0;
        _windowFrames = 0;
        _allocWindow = 0;
        return s;
    }

    /// <summary>(R1) The part of each stage spent inside the driver (<see cref="DriverTimer"/>).</summary>
    private string FormatDriver(List<double> sums, int frames)
        => !DriverTimer.Installed ? "" : "\ndriver part ms:" + string.Concat(Enumerable.Range(0, sums.Count).Where(i => sums[i] / frames >= 0.01).OrderByDescending(i => sums[i]).Select(i => $" {_names[i]}={sums[i] / frames:F2}"));

    private string FormatGpu(List<double> sums, int frames)
    {
        if (_gpu == null && !Gfx.Vulkan) return "";
        if (!HasGpuTimes || frames == 0) return "\ngpu: timer queries unavailable";
        var names = Gfx.Vulkan ? _passes : _names;
        double total = sums.Sum() / frames;
        var sb = new StringBuilder($"\ngpu ms: total={total:F2}");
        foreach (int i in Enumerable.Range(0, sums.Count).OrderByDescending(i => sums[i]))
            if (sums[i] / frames >= 0.01) sb.Append(' ').Append(names[i]).Append('=').Append((sums[i] / frames).ToString("F2"));
        return sb.ToString();
    }

    private string Format(List<double> sums, int frames, double alloc, bool withMax)
    {
        var idx = Enumerable.Range(0, _names.Count).OrderByDescending(i => sums[i]).ToArray();
        var sb = new StringBuilder("stages ms:");
        foreach (int i in idx)
        {
            sb.Append(' ').Append(_names[i]).Append('=').Append((sums[i] / frames).ToString("F2"));
            if (withMax) sb.Append('/').Append(_max[i].ToString("F1"));
        }
        sb.Append($" | alloc {alloc / frames / 1024.0:F1} KB/frame (main thread)");
        if (!withMax) // (10b-2) --perf-log: the stages that allocate >= 1 KB/frame, largest first
            foreach (int i in Enumerable.Range(0, _allocStage.Count).OrderByDescending(i => _allocStage[i]).Take(4))
                if (_allocStage[i] / frames >= 1024) sb.Append(' ').Append(_names[i]).Append('=').Append((_allocStage[i] / frames / 1024.0).ToString("F1")).Append("KB");
        return sb.ToString();
    }
}
