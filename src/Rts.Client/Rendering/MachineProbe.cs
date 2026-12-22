using System.Globalization;

namespace Rts.Client.Rendering;

/// <summary>
/// (R1) What the machine does during a measured run, read by a thread of its own four times a second, so that no frame pays
/// for it: the GPU clock (amdgpu's files under /sys, readable by everybody; "n/a" elsewhere) and the CPU time of the
/// threads the OpenGL driver started inside this process (Linux: /proc/self/task).
/// </summary>
public sealed class MachineProbe
{
    private readonly Lock _gate = new();
    private readonly string? _clockFile = FindClock();
    private readonly Dictionary<string, (long First, long Last)> _threads = new();
    private double _min = double.MaxValue, _max, _sum;
    private int _n;

    public MachineProbe() => new Thread(() => { while (true) { Sample(); Thread.Sleep(250); } }) { IsBackground = true, Name = "perf-probe" }.Start();

    /// <summary>Forgets what was read so far (loading and warm-up).</summary>
    public void Restart()
    {
        lock (_gate) { _min = double.MaxValue; _max = _sum = _n = 0; _threads.Clear(); }
        Sample();
    }

    private void Sample()
    {
        double mhz = -1;
        try { if (_clockFile != null) mhz = ParseClock(File.ReadAllText(_clockFile)); } catch (Exception e) when (Unreadable(e)) { }
        lock (_gate)
        {
            if (mhz > 0) { _min = Math.Min(_min, mhz); _max = Math.Max(_max, mhz); _sum += mhz; _n++; }
            if (!Directory.Exists("/proc/self/task")) return;
            foreach (var t in Directory.GetDirectories("/proc/self/task"))
                try
                {
                    string name = File.ReadAllText(t + "/comm").Trim();
                    int c = name.LastIndexOf(':');
                    if (c < 0 || !IsDriverThread(name = name[(c + 1)..])) continue;
                    long ns = long.Parse(File.ReadAllText(t + "/schedstat").Split(' ')[0], CultureInfo.InvariantCulture);
                    string key = name + "/" + Path.GetFileName(t);
                    _threads[key] = (_threads.TryGetValue(key, out var v) ? v.First : ns, ns);
                }
                catch (Exception e) when (Unreadable(e)) { } // the thread ended meanwhile
        }
    }

    /// <summary>A file of /sys or /proc that is gone or not ours to read is only a number missing: this thread must never end the process.</summary>
    public static bool Unreadable(Exception e) => e is IOException or UnauthorizedAccessException;

    /// <summary>Mesa names its threads "process:queueN": gl = glthread (runs our calls), gdrv = threaded gallium (runs the
    /// driver under them), cs = submission to the kernel, sh / shlo = shader compilers, disk$ = the shader cache.</summary>
    public static bool IsDriverThread(string queue) => queue.StartsWith("gl") || queue.StartsWith("gdrv") || queue.StartsWith("cs") || queue.StartsWith("sh") || queue.StartsWith("disk");

    /// <summary>MHz from <c>freq1_input</c> (one number, Hz) or <c>pp_dpm_sclk</c> (the line with a star); -1 = not understood.</summary>
    public static double ParseClock(string text)
    {
        if (long.TryParse(text.Trim(), out long hz)) return hz / 1e6;
        var line = text.Split('\n').FirstOrDefault(l => l.Contains('*'));
        int a = line?.IndexOf(':') ?? -1, b = line?.IndexOf("Mhz", StringComparison.OrdinalIgnoreCase) ?? -1;
        return a >= 0 && b > a && double.TryParse(line!.AsSpan(a + 1, b - a - 1), CultureInfo.InvariantCulture, out double mhz) ? mhz : -1;
    }

    private static string? FindClock()
    {
        const string root = "/sys/class/drm";
        if (!Directory.Exists(root)) return null;
        foreach (var card in Directory.GetDirectories(root, "card?").Order())
        {
            string dev = card + "/device", mon = dev + "/hwmon";
            if (Directory.Exists(mon))
                foreach (var h in Directory.GetDirectories(mon)) if (File.Exists(h + "/freq1_input")) return h + "/freq1_input";
            if (File.Exists(dev + "/pp_dpm_sclk")) return dev + "/pp_dpm_sclk";
        }
        return null;
    }

    public string Clock()
    {
        lock (_gate) return _n == 0 ? "gpu clock MHz: n/a" : FormattableString.Invariant($"gpu clock MHz: min={_min:F0} mean={_sum / _n:F0} max={_max:F0} samples={_n}");
    }

    public string Threads(int frames)
    {
        lock (_gate)
        {
            if (_threads.Count == 0) return "driver threads: none seen (the driver runs in our thread, or this system does not say)";
            var by = _threads.GroupBy(t => t.Key.Split('/')[0]).Select(g => (Name: g.Key, Ms: g.Sum(t => t.Value.Last - t.Value.First) / 1e6 / Math.Max(1, frames))).OrderByDescending(t => t.Ms).ToList();
            bool gl = by.Any(t => t.Name.StartsWith("gl"));
            return $"driver threads ms/frame: {string.Join(' ', by.Where(t => t.Ms >= 0.005 || t.Name.StartsWith("gl")).Select(t => $"{t.Name}={t.Ms:F2}"))} | glthread "
                + (gl ? "present: Mesa may run our calls there, the driver times above are then only the queueing" : "not seen");
        }
    }
}
