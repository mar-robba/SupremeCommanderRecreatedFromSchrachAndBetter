using Rts.Sim;
using Rts.Sim.Core;

/// <summary>Per-stage tick cost (from <see cref="Simulation.Profile"/>) and managed allocations per tick, for the bench output.</summary>
public sealed class StageStats
{
    private readonly double[] _sum = new double[SimProfile.Count];
    private readonly double[] _max = new double[SimProfile.Count];
    private readonly long[] _alloc = new long[SimProfile.Count];
    private bool _trackAllocs;
    private int _ticks;
    private long _alloc0 = -1;

    /// <summary>Call once before the measured ticks (starts the allocation counter).</summary>
    public void Start(Simulation sim)
    {
        // BENCH_ALLOC=1: allocations per stage (slower ticks; for finding allocations, not for timings).
        _trackAllocs = sim.Profile.TrackAllocations = Environment.GetEnvironmentVariable("BENCH_ALLOC") == "1";
        _alloc0 = GC.GetTotalAllocatedBytes(precise: true);
    }

    /// <summary>Call after each measured <see cref="Simulation.Step"/>.</summary>
    public void Add(Simulation sim)
    {
        var ms = sim.Profile.LastMs;
        for (int i = 0; i < SimProfile.Count; i++)
        {
            _sum[i] += ms[i];
            if (ms[i] > _max[i]) _max[i] = ms[i];
            _alloc[i] += sim.Profile.LastAlloc[i];
        }
        for (int i = 0; i < SimProfile.Count; i++) _hist[i * Bins + Bin(ms[i])]++;
        _ticks++;
        if (sim.LastTickMs > _worstMs) { _worstMs = sim.LastTickMs; _worst = $"worst tick #{_ticks} {sim.LastTickMs:F1} ms: {LastTick(sim)}"; }
        if (_ticks > 20 && sim.LastTickMs > _worstLateMs) { _worstLateMs = sim.LastTickMs; _worstLate = $"worst after tick 20: #{_ticks} {sim.LastTickMs:F1} ms: {LastTick(sim)}"; }
    }

    // (A5) per-stage percentiles without per-tick storage: a log histogram (1 % bins from 0.1 µs to ~16 s), allocated
    // here (before Start, so it never counts in KB/tick); bin 0 = a stage that cost (almost) nothing in that tick.
    private const double HistLo = 1e-4, HistStep = 1.01;
    private const int Bins = 1900;
    private readonly int[] _hist = new int[SimProfile.Count * Bins];

    private static int Bin(double ms) => ms <= HistLo ? 0 : Math.Min(Bins - 1, 1 + (int)(Math.Log(ms / HistLo) / Math.Log(HistStep)));

    /// <summary>Percentile q (0..1) of a stage's per-tick ms, to the 1 % bin (its geometric middle).</summary>
    public double Percentile(int stage, double q)
    {
        long need = (long)Math.Ceiling(q * _ticks), seen = 0;
        for (int b = 0; b < Bins; b++)
            if ((seen += _hist[stage * Bins + b]) >= need && need > 0)
                return b == 0 ? 0 : HistLo * Math.Pow(HistStep, b - 0.5);
        return 0;
    }

    private double _worstMs, _worstLateMs;
    private string _worst = "", _worstLate = "";

    /// <summary>Stages of the last tick costing at least 0.5 ms (e.g. the first tick: navigation build, JIT).</summary>
    public static string LastTick(Simulation sim) => string.Join(" ", Enumerable.Range(0, SimProfile.Count)
        .Where(i => sim.Profile.LastMs[i] >= 0.5).Select(i => $"{SimProfile.Names[i]}={sim.Profile.LastMs[i]:F1}"));

    /// <summary>"stage avg/max" for the stages costing at least 0.01 ms on average, largest first, plus KB allocated per tick
    /// (all threads; includes whatever the caller allocates between ticks).</summary>
    public string Format()
    {
        int n = Math.Max(1, _ticks);
        var idx = Enumerable.Range(0, SimProfile.Count).OrderByDescending(i => _sum[i]).Where(i => _sum[i] / n >= 0.01);
        string stages = string.Join(" ", idx.Select(i => $"{SimProfile.Names[i]}={_sum[i] / n:F2}/{_max[i]:F1}"));
        string alloc = _alloc0 >= 0 ? $" | alloc {(GC.GetTotalAllocatedBytes(precise: true) - _alloc0) / 1024.0 / n:F1} KB/tick, gc0 {GC.CollectionCount(0)} gc2 {GC.CollectionCount(2)}" : "";
        if (_trackAllocs)
            alloc += "\n  alloc KB/tick by stage: " + string.Join(" ", Enumerable.Range(0, SimProfile.Count).OrderByDescending(i => _alloc[i])
                .Where(i => _alloc[i] > 0).Select(i => $"{SimProfile.Names[i]}={_alloc[i] / 1024.0 / n:F1}"));
        // (A5) the same stages with 3 decimals and their p50 / p95 (tools/test/perf.py parses this line)
        string pct = string.Join(" ", idx.Select(i => $"{SimProfile.Names[i]}={_sum[i] / n:F3}/{Percentile(i, 0.5):F3}/{Percentile(i, 0.95):F3}"));
        return "stages avg/max ms: " + stages + alloc + "\n  stages avg/p50/p95 ms: " + pct + "\n  " + _worst + "\n  " + _worstLate;
    }
}
