using Rts.Sim;
using Rts.Sim.Persistence;

namespace Rts.Client.Persistence;

/// <summary>
/// Seeking in a replay played by a <see cref="SimRunner"/>: a runner job (sim thread, also while paused) moves the
/// <see cref="ReplayPlayer"/> to the target and swaps its simulation into the runner. Backward seeks, and forward
/// seeks past a checkpoint of the ring (<see cref="ReplayCheckpoints"/>) more than <see cref="ReplayPlayer.RestoreAhead"/>
/// ticks ahead, restore the nearest checkpoint and re-simulate (under 100 ticks with the ring); other forward seeks go
/// in chunks of <see cref="Chunk"/> ticks, each publishing a snapshot so the view follows. A new target given while
/// seeking is picked up by the running job. Nothing here captures a state: the ring's shadow player does that.
/// </summary>
public sealed class ReplaySeeker
{
    public const int Chunk = 50;
    private readonly ReplayPlayer _player;
    private readonly SimRunner _runner;
    private readonly object _lock = new();
    private bool _seeking;
    private int _target;
    /// <summary>Message of the last failed seek (null = none).</summary>
    public volatile string? Error;

    public ReplaySeeker(ReplayPlayer player, SimRunner runner)
    {
        _player = player;
        _runner = runner;
    }

    /// <summary>True while a seek runs; <paramref name="target"/> = its target tick.</summary>
    public bool IsSeeking(out int target)
    {
        lock (_lock)
        {
            target = _target;
            return _seeking;
        }
    }

    /// <summary>Any thread: starts (or retargets) a seek to <paramref name="tick"/> (clamped to the replay).</summary>
    public void SeekTo(int tick)
    {
        tick = Math.Clamp(tick, _player.StartTick, _player.EndTick);
        lock (_lock)
        {
            _target = tick;
            if (_seeking) return;
            _seeking = true;
        }
        Error = null;
        _runner.Post(Job);
    }

    private void Job(SimRunner r)
    {
        try
        {
            int target;
            lock (_lock) target = _target;
            int cur = _player.Tick;
            int step = target;
            if (target > cur)
            {
                // (E13) a ring checkpoint far enough ahead: one jump (restore + < 100 ticks), else chunks the view follows
                int ct = _player.Checkpoints?.Nearest(target).Tick ?? -1;
                if (ct <= cur + ReplayPlayer.RestoreAhead) step = Math.Min(target, cur + Chunk);
            }
            _player.SeekTo(step);
            r.ReplaceSimulation(_player.Sim);
            lock (_lock)
            {
                if (_player.Tick != _target)
                {
                    r.Post(Job);
                    return;
                }
                _seeking = false;
            }
        }
        catch (Exception e)
        {
            Error = e.Message;
            lock (_lock) _seeking = false;
        }
    }
}
