namespace Rts.Sim.Persistence;

/// <summary>
/// (E13) The checkpoint ring of a replay: a shadow <see cref="ReplayPlayer"/> (its own world, built from the same
/// file data) runs ahead to the end on a background thread and stores a compressed world state every
/// <see cref="Interval"/> ticks, within <see cref="Budget"/> bytes (over it, every second checkpoint is dropped, oldest
/// first, so old parts get a coarser spacing; the newest is always kept). The viewed player then never captures:
/// a seek restores <see cref="Nearest"/> and re-simulates at most <see cref="Interval"/> - 1 ticks. Determinism: the
/// shadow world shares no mutable state with the viewed one (Par calls from the second thread run inline when the pool
/// is busy: same chunks, same results). Read from any thread (locked); <see cref="Dispose"/> stops the worker.
/// </summary>
public sealed class ReplayCheckpoints : IDisposable
{
    public const int DefaultInterval = 100;
    public const long DefaultBudget = 256L << 20;

    public readonly int Interval;
    public readonly long Budget;
    private readonly Func<ReplayPlayer> _makeShadow;
    private readonly SortedList<int, byte[]> _ring = new();
    private readonly Lock _lock = new();
    private readonly Thread _thread;
    private long _bytes;
    private volatile bool _stop;
    private volatile int _reached = -1;
    private volatile bool _done;

    /// <summary>Tick the shadow player has reached (-1 = not started).</summary>
    public int ReachedTick => _reached;
    /// <summary>The shadow reached the end of the replay (or failed: <see cref="Error"/>), or was stopped.</summary>
    public bool Done => _done;
    public Exception? Error { get; private set; }

    internal ReplayCheckpoints(Func<ReplayPlayer> makeShadow, int interval, long budget)
    {
        Interval = Math.Max(1, interval);
        Budget = Math.Max(1, budget);
        _makeShadow = makeShadow;
        _thread = new Thread(Run) { IsBackground = true, Name = "Replay checkpoints", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private void Run()
    {
        try
        {
            var shadow = _makeShadow(); // restores the initial state here, off the caller's thread
            shadow.CheckpointInterval = 0;
            _reached = shadow.Tick;
            while (!_stop && !shadow.AtEnd)
            {
                shadow.StepOne();
                int t = shadow.Tick;
                if (t % Interval == 0 && t < shadow.EndTick) Add(t, ReplayPlayer.Compress(WorldState.Capture(shadow.Sim)));
                _reached = t;
            }
        }
        catch (Exception e) { Error = e; }
        finally { _done = true; }
    }

    private void Add(int tick, byte[] packed)
    {
        lock (_lock)
        {
            _ring[tick] = packed;
            _bytes += packed.Length;
            // thinning: every second one from the oldest (index 1, 3, ...), never the first or the newest
            for (int i = 1; _bytes > Budget && _ring.Count > 2; i++)
            {
                if (i >= _ring.Count - 1) i = 1;
                _bytes -= _ring.Values[i].Length;
                _ring.RemoveAt(i);
            }
        }
    }

    /// <summary>The newest checkpoint at or before <paramref name="tick"/>: (tick, compressed state), or (-1, null).</summary>
    public (int Tick, byte[]? Packed) Nearest(int tick)
    {
        lock (_lock)
        {
            var keys = _ring.Keys;
            int lo = 0, hi = keys.Count - 1, best = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (keys[mid] <= tick) { best = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            return best < 0 ? (-1, null) : (keys[best], _ring.Values[best]);
        }
    }

    public int Count { get { lock (_lock) return _ring.Count; } }
    public long Bytes { get { lock (_lock) return _bytes; } }
    public int[] Ticks() { lock (_lock) return [.. _ring.Keys]; }

    /// <summary>Waits until the shadow is done (tests, bench); false on timeout.</summary>
    public bool WaitDone(int timeoutMs) => _thread.Join(timeoutMs);

    public void Dispose()
    {
        _stop = true;
        _thread.Join(2000);
    }
}
