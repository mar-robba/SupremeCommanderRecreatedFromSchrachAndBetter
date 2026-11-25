using Rts.Sim;

namespace Rts.Net.Lockstep;

/// <summary>
/// (E12) The desync dump tick: after a hash mismatch every peer captures its state at the same tick (a multiple of
/// <see cref="HashInterval"/>, so the sub-hashes travel with that tick's Hash message). The host picks it with
/// <see cref="ScheduleDumpAfterTurns"/> (as <see cref="ScheduleSaveAfterTurns"/>: past every turn it holds, so no peer
/// can have stepped to it before the order arrives), the peers schedule it on the host's Desync message.
/// </summary>
public sealed partial class LockstepHooks
{
    private readonly List<int> _dumpTicks = new();

    /// <summary>Sim thread, right after the step to a scheduled dump tick (the world is at that tick), with the
    /// per-system sub-hashes of that state (<see cref="Rts.Sim.Core.StateHashParts.Compute"/>); the Hash message of the
    /// same tick carries them to the host.</summary>
    public Action<Simulation, int, ulong[]>? DumpDue;

    /// <summary>Host: schedules a dump at the first hash tick past every turn it holds and returns that tick.</summary>
    public int ScheduleDumpAfterTurns()
    {
        lock (_lock)
        {
            int max = _nextSend - 1;
            for (int p = 0; p < Players; p++) max = Math.Max(max, _received[p]);
            int t = Math.Max(max, _lastStepped) + 1;
            t = (t + HashInterval - 1) / HashInterval * HashInterval;
            if (!_dumpTicks.Contains(t)) _dumpTicks.Add(t);
            return t;
        }
    }

    /// <summary>Schedules a dump at <paramref name="tick"/> (the host's order). False when this peer already stepped
    /// past it or the tick is not a hash tick.</summary>
    public bool ScheduleDump(int tick)
    {
        lock (_lock)
        {
            if (tick <= _lastStepped || tick % HashInterval != 0) return false;
            if (!_dumpTicks.Contains(tick)) _dumpTicks.Add(tick);
            return true;
        }
    }

    /// <summary>True when a dump is due at <paramref name="t"/> (removes it and any passed one).</summary>
    private bool TakeDump(int t)
    {
        lock (_lock) // once per hash tick
        {
            bool due = _dumpTicks.Contains(t);
            _dumpTicks.RemoveAll(x => x <= t);
            return due;
        }
    }
}
