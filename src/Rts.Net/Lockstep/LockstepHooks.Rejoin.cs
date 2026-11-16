using Rts.Net.Wire;
using Rts.Sim;
using Rts.Sim.Persistence;
using Rts.Sim.Orders;

namespace Rts.Net.Lockstep;

/// <summary>(12a-1) What the lockstep adds to a tick for a turn player besides its turn.</summary>
public enum HookEventKind : byte { Left = 1, Returned = 2 }

/// <summary>(12a-1) A <see cref="PlayerLeftCommand"/> / <see cref="PlayerReturnedCommand"/> due at a tick.</summary>
public readonly record struct HookEvent(int Tick, int Turn, HookEventKind Kind, DropAction Action);

/// <summary>
/// (12a-1) The lockstep state of every turn player at a capture tick (architecture/multiplayer.md "Reconnect and late
/// join"): a joiner's hooks start from it at that tick, so its sim gets the same per-tick command lists as everybody.
/// </summary>
public sealed class RejoinTable
{
    public int[] LastTick = [], LiveFrom = [];
    public DropAction[] Action = [];
    /// <summary>Commands due after the capture tick (a drop or a return announced before it).</summary>
    public List<HookEvent> Events = new();

    public void Write(ByteWriter w)
    {
        w.VarU((ulong)LastTick.Length);
        for (int p = 0; p < LastTick.Length; p++)
        {
            w.VarI(LastTick[p] == int.MaxValue ? -1 : LastTick[p]);
            w.VarI(LiveFrom[p]);
            w.U8((byte)Action[p]);
        }
        w.VarU((ulong)Events.Count);
        foreach (var e in Events)
        {
            w.VarU((ulong)e.Tick);
            w.VarU((ulong)e.Turn);
            w.U8((byte)e.Kind);
            w.U8((byte)e.Action);
        }
    }

    public static RejoinTable Read(ByteReader r)
    {
        int n = r.Count(64);
        var t = new RejoinTable { LastTick = new int[n], LiveFrom = new int[n], Action = new DropAction[n] };
        for (int p = 0; p < n; p++)
        {
            int last = (int)r.VarI();
            t.LastTick[p] = last < 0 ? int.MaxValue : last;
            t.LiveFrom[p] = (int)r.VarI();
            t.Action[p] = (DropAction)Math.Min(r.U8(), (byte)DropAction.Defeat);
        }
        int k = r.Count(4096);
        for (int i = 0; i < k; i++)
            t.Events.Add(new HookEvent(r.Count(int.MaxValue), r.Count(64), (HookEventKind)r.U8(), (DropAction)Math.Min(r.U8(), (byte)DropAction.Defeat)));
        return t;
    }
}

public sealed partial class LockstepHooks
{
    /// <summary>First tick a turn player's turns are needed (0 = from the start; a returned player: the announced tick).</summary>
    private readonly int[] _liveFrom;
    private readonly List<HookEvent> _events = new();

    /// <summary>(12a-1) Called with every decoded turn of every player before the sim can see it (the host re-encodes
    /// it statelessly for joiners: their decoders never saw the type tables of the earlier turns).</summary>
    public Action<int, int, Command[]>? TurnDecoded;

    /// <summary>(12a-1) Sim thread, after every step (after the saves and before the hash).</summary>
    public Action<Simulation>? Stepped;

    private bool Needed(int p, int t) => t >= _liveFrom[p] && t <= _lastTick[p];

    /// <summary>Under the lock.</summary>
    private void AddEvent(int tick, int turn, HookEventKind kind, DropAction action) => _events.Add(new HookEvent(tick, turn, kind, action));

    /// <summary>Under the lock, at player <paramref name="p"/>'s place of tick <paramref name="next"/>.</summary>
    private void AddEventCommands(int next, int p)
    {
        foreach (var e in _events)
        {
            if (e.Tick != next || e.Turn != p) continue;
            int army = _turnArmies[p];
            _tickCommands.Add(e.Kind == HookEventKind.Returned ? new PlayerReturnedCommand(army) : new PlayerLeftCommand(army, e.Action));
        }
    }

    /// <summary>A turn decoded by the caller (a joiner gets stateless turns from the host).</summary>
    public void AddTurnDecoded(int turnPlayer, int tick, Command[] cmds)
    {
        if ((uint)turnPlayer >= (uint)Players) throw new ProtocolException($"bad turn player {turnPlayer}");
        StoreTurn(turnPlayer, tick, cmds);
    }

    /// <summary>Highest tick of any turn held (local or received), or the last stepped tick.</summary>
    public int MaxHeld()
    {
        lock (_lock) return MaxHeldUnlocked();
    }

    /// <summary>Host: schedules a capture at the first tick no peer can have passed (like a save) and returns the
    /// lockstep state at that tick, both taken atomically.</summary>
    public int ScheduleCapture(out RejoinTable table)
    {
        lock (_lock)
        {
            int t = ScheduleSaveAfterTurns();
            table = new RejoinTable { LastTick = (int[])_lastTick.Clone(), LiveFrom = (int[])_liveFrom.Clone(), Action = (DropAction[])_dropAction.Clone() };
            foreach (var e in _events)
                if (e.Tick > t) table.Events.Add(e);
            return t;
        }
    }

    /// <summary>Joiner, before <see cref="Start"/>: the lockstep state of the capture tick.</summary>
    public void ApplyTable(RejoinTable t)
    {
        lock (_lock)
        {
            if (t.LastTick.Length != Players) throw new ProtocolException("rejoin table of another game");
            for (int p = 0; p < Players; p++)
            {
                _lastTick[p] = t.LastTick[p];
                _dropAction[p] = t.Action[p];
                _liveFrom[p] = t.LiveFrom[p];
                _received[p] = Math.Max(_received[p], t.LiveFrom[p] - 1);
            }
            _events.AddRange(t.Events);
            if (LocalTurn >= 0) _nextSend = Math.Max(_nextSend, _liveFrom[LocalTurn]);
        }
    }

    /// <summary>
    /// A dropped player is back: its turns are needed again from <paramref name="firstTick"/> (before it, it stays
    /// dropped) and its army gets a <see cref="PlayerReturnedCommand"/> at that tick. The host picks the tick past
    /// every turn it holds plus a margin, so no peer has stepped it. Returns false if the player is not dropped or the
    /// tick has passed here.
    /// </summary>
    public bool Return(int turnPlayer, int firstTick)
    {
        lock (_lock)
        {
            if ((uint)turnPlayer >= (uint)Players || _lastTick[turnPlayer] == int.MaxValue) return false;
            if (firstTick <= _lastStepped + 1 || firstTick <= _lastTick[turnPlayer] + 1) return false;
            _lastTick[turnPlayer] = int.MaxValue;
            _liveFrom[turnPlayer] = firstTick;
            _received[turnPlayer] = firstTick - 1;
            _turns[turnPlayer].Clear();
            lock (_decoders[turnPlayer]) _decoders[turnPlayer] = new TurnDecoder(); // the new connection's encoder starts fresh
            AddEvent(firstTick, turnPlayer, HookEventKind.Returned, default);
            if (turnPlayer == LocalTurn)
            {
                _nextSend = firstTick;
                _pending.Clear();
            }
            return true;
        }
    }

    /// <summary>The grace time of a dropped player (Defeat mode, lost connection) ended: its army is defeated at
    /// <paramref name="tick"/> on every peer.</summary>
    public bool DefeatAt(int turnPlayer, int tick)
    {
        lock (_lock)
        {
            if ((uint)turnPlayer >= (uint)Players || _lastTick[turnPlayer] == int.MaxValue || tick <= _lastStepped) return false;
            _dropAction[turnPlayer] = DropAction.Defeat;
            AddEvent(tick, turnPlayer, HookEventKind.Left, DropAction.Defeat);
            return true;
        }
    }

    /// <summary>Highest tick whose turns of every needed player are in (the catch-up target of a joiner).</summary>
    public int ReadyTick()
    {
        lock (_lock)
        {
            int min = int.MaxValue, any = _lastStepped;
            for (int p = 0; p < Players; p++)
            {
                if (_lastTick[p] != int.MaxValue) continue;
                min = Math.Min(min, _received[p]);
            }
            return min == int.MaxValue ? Math.Max(any, MaxHeldUnlocked()) : min;
        }
    }

    private int MaxHeldUnlocked()
    {
        int max = Math.Max(_nextSend - 1, _lastStepped);
        for (int p = 0; p < Players; p++) max = Math.Max(max, _received[p]);
        return max;
    }

    /// <summary>True while the local (rejoining) player is dropped here.</summary>
    public bool LocalLive
    {
        get { lock (_lock) return LocalTurn >= 0 && _lastTick[LocalTurn] == int.MaxValue; }
    }
}
