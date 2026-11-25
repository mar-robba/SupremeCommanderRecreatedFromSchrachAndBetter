using System.Diagnostics;
using Rts.Net.Lobby;
using Rts.Net.Lockstep;
using Rts.Net.Transport;
using Rts.Net.Wire;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;

namespace Rts.Net.Session;

/// <summary>
/// (12a-1) Host side of reconnect and late join (architecture/multiplayer.md "Reconnect and late join"): a Hello in a
/// running game parks the connection, the host captures the state at a tick no peer has passed (one capture at a time,
/// never during a save), sends it in chunks and then every turn after that tick re-encoded statelessly; the joiner
/// loads, its state hash is checked, it catches up as an observer, and a dropped player gets its army back from a tick
/// the host announces to everybody. In Defeat mode a lost connection gets a grace time before the defeat.
/// </summary>
public sealed partial class HostSession
{
    /// <summary>Real seconds a player who lost the connection in a Defeat-mode game has to come back.</summary>
    public const double DefaultGraceSeconds = 120;
    /// <summary>Drop action byte of a grace drop (no command yet).</summary>
    internal const byte GraceDropAction = 255;
    /// <summary>PlayerId of a joiner's connection before its capture (excluded from every broadcast).</summary>
    private const int ParkedId = -2;
    /// <summary>Kinds of <see cref="MsgType.Rejoin"/>.</summary>
    internal const byte RejoinReturn = 1, RejoinDefeat = 2, RejoinRunTo = 3;

    /// <summary>Grace time of this host (tests shorten it).</summary>
    public double GraceSeconds = DefaultGraceSeconds;

    private enum JoinStage { Queued, Capturing, Sending, Loading, CatchingUp, In }

    private sealed class Joiner(NetConnection conn, int pid, int turn, string name)
    {
        public readonly NetConnection Conn = conn;
        public readonly int Pid = pid, Turn = turn;
        public readonly string Name = name;
        public JoinStage Stage;
        public int CaptureTick;
        public ulong Hash;
        public MapUpload? Upload;
    }

    private readonly List<Joiner> _joiners = new();
    private volatile int _joinerCount;
    private Joiner? _capturing;
    private readonly List<(int turn, string name, long deadline)> _graces = new();

    /// <summary>True while somebody is joining (a save waits for it).</summary>
    public bool Joining
    {
        get { lock (Gate) return _joiners.Any(j => j.Stage < JoinStage.In); }
    }

    internal override void HooksCreated(LockstepHooks h) => h.TurnDecoded = OnTurnDecoded;

    private Joiner? JoinerOf(NetConnection c)
    {
        foreach (var j in _joiners)
            if (j.Conn == c) return j;
        return null;
    }

    /// <summary>Under Gate: a joiner past its capture gets stateless turns only (never the raw relayed ones).</summary>
    private bool StatelessTurns(NetConnection c) => _joinerCount > 0 && JoinerOf(c) is { Stage: > JoinStage.Queued };

    private void SyncJoinerCount() => _joinerCount = _joiners.Count;

    /// <summary>Under Gate: a Hello of the right version while the game runs.</summary>
    private void HelloInGame(NetConnection c, string name, bool observe)
    {
        var g = Game!;
        if (name.Length == 0) name = "Player";
        int turn = -1;
        string? refuse = null;
        if (!observe)
            for (int t = 0; t < g.TurnPlayers; t++)
            {
                if (!string.Equals(g.NameOfTurn(t), name, StringComparison.OrdinalIgnoreCase)) continue;
                int pid = g.Start.TurnPlayers[t];
                bool connected = pid == 0 || _conns.Any(o => o != c && o.PlayerId == pid && !o.IsClosed) || _joiners.Any(j => j.Turn == t);
                if (connected || !g.IsDropped(t)) refuse = $"A player named {g.NameOfTurn(t)} is still in the game";
                else turn = t;
                break;
            }
        if (refuse == null && turn < 0 && LobbyRef.Observers.Count >= LobbyState.MaxObservers) refuse = "The game is full";
        if (refuse != null)
        {
            c.PlayerId = int.MaxValue;
            c.Close("refused: " + refuse, Msg.Text(MsgType.Reject, refuse));
            return;
        }
        int id;
        if (turn >= 0)
        {
            id = g.Start.TurnPlayers[turn];
            name = g.NameOfTurn(turn);
        }
        else
        {
            string unique = name;
            for (int k = 2; LobbyRef.People.Any(s => string.Equals(s.Name, unique, StringComparison.OrdinalIgnoreCase)) || g.Start.Lobby.People.Any(s => string.Equals(s.Name, unique, StringComparison.OrdinalIgnoreCase)); k++)
                unique = $"{name} {k}";
            name = unique;
            id = _nextPlayerId++;
            LobbyRef.Observers.Add(NewObserver(id, name, true, 100));
            PublishLobby();
        }
        c.Name = name;
        c.PlayerId = ParkedId;
        c.Send(Msg.Build(MsgType.Welcome, w => w.VarU((ulong)id)));
        foreach (var line in ChatLog.TakeLast(30)) c.Send(ChatFrame(line));
        _joiners.Add(new Joiner(c, id, turn, name));
        SyncJoinerCount();
        SystemChatAll(turn >= 0 ? $"{name} is reconnecting" : $"{name} is joining as an observer");
        PumpJoiners();
    }

    /// <summary>Under Gate: a message of a joiner that is not in yet. True = handled.</summary>
    private bool OnJoinerMessage(NetConnection c, MsgType type, ByteReader r)
    {
        var j = JoinerOf(c);
        if (j == null || j.Stage == JoinStage.In) return false;
        switch (type)
        {
            case MsgType.Leave:
                c.Close("left the game");
                break;
            case MsgType.Chat:
            {
                string text = CleanText(r.Str(), MaxChat);
                bool allies = ReadAlliesFlag(r);
                if (text.Length > 0) PostChat(new ChatLine(j.Pid, j.Name, text, allies));
                break;
            }
            case MsgType.Hash:
            {
                var (tick, hash, parts) = ReadHash(r);
                CheckObserverHash(c, tick, hash, parts);
                break;
            }
            case MsgType.RejoinStatus:
                OnRejoinStatus(j, (RejoinStatusKind)r.U8(), r.Raw<ulong>(), (long)r.VarU(), r.Str() ?? "");
                break;
        }
        return true; // anything else (turns, votes, speed) waits until it is in
    }

    private void OnRejoinStatus(Joiner j, RejoinStatusKind kind, ulong hash, long value, string error)
    {
        var g = Game;
        if (g == null) return;
        switch (kind)
        {
            case RejoinStatusKind.Receiving:
                if (j.Upload is { } u)
                {
                    u.Acked = Math.Max(u.Acked, value);
                    PumpUpload(u, MsgType.RejoinChunk);
                    if (u.Acked >= u.Bytes.Length && j.Stage == JoinStage.Sending) FinishUpload(j);
                }
                break;
            case RejoinStatusKind.Loaded:
                if (j.Stage == JoinStage.Sending) FinishUpload(j);
                if (hash != j.Hash)
                {
                    RefuseJoiner(j, $"{j.Name} built a different game state (different game data or floating-point behaviour)");
                    return;
                }
                j.Stage = JoinStage.CatchingUp;
                j.Conn.Send(Msg.Build(MsgType.Go));
                break;
            case RejoinStatusKind.CaughtUp:
                if (j.Stage != JoinStage.CatchingUp) return;
                if (j.Turn < 0)
                {
                    j.Stage = JoinStage.In;
                    SystemChatAll($"{j.Name} joined as an observer");
                    Raise(new PlayerJoinedEvent(j.Name, -1, false));
                }
                else TryReturn(g, j);
                break;
            case RejoinStatusKind.Failed:
                RefuseJoiner(j, $"{j.Name} could not join: {error}");
                break;
        }
    }

    private void FinishUpload(Joiner j)
    {
        j.Stage = JoinStage.Loading;
        j.Upload = null;
        if (_capturing == j) _capturing = null;
        PumpJoiners();
    }

    private void RefuseJoiner(Joiner j, string reason)
    {
        _joiners.Remove(j);
        SyncJoinerCount();
        if (_capturing == j) _capturing = null;
        if (j.Turn < 0) RemovePerson(j.Pid);
        j.Conn.PlayerId = int.MaxValue;
        j.Conn.Close("refused: " + reason, Msg.Text(MsgType.Reject, reason));
        SystemChatAll(reason);
        PumpJoiners();
    }

    /// <summary>Under Gate: the joiner (a dropped player) caught up: it commands its army again from a tick past every
    /// turn held plus a margin (its own delay included), or stays an observer when its army is gone.</summary>
    private void TryReturn(NetGame g, Joiner j)
    {
        j.Stage = JoinStage.In;
        int army = g.Start.TurnArmies[j.Turn];
        if (g.ArmyDefeated(army) || !g.IsDropped(j.Turn))
        {
            SystemChatAll($"{j.Name} is back as an observer (the army is defeated)");
            Raise(new PlayerJoinedEvent(j.Name, army, false));
            return;
        }
        var h = g.Hooks!;
        int first = h.MaxHeld() + 2 * h.Delay + 6;
        if (!g.ApplyReturn(j.Turn, first))
        {
            SystemChatAll($"{j.Name} is back as an observer");
            return;
        }
        _graces.RemoveAll(x => x.turn == j.Turn);
        Broadcast(RejoinFrame(RejoinReturn, j.Turn, first));
        SystemChatAll($"{j.Name} is back and commands the army again");
        Raise(new PlayerJoinedEvent(j.Name, army, true));
    }

    internal static byte[] RejoinFrame(byte kind, int turn, int tick) => Msg.Build(MsgType.Rejoin, w =>
    {
        w.U8(kind);
        w.VarU((ulong)turn);
        w.VarU((ulong)tick);
    });

    /// <summary>Under Gate (Monitor, Hello, a finished capture or save): starts the next capture when none is in flight.</summary>
    private void PumpJoiners()
    {
        if (_joiners.Count == 0) return;
        if (_joiners.RemoveAll(j => j.Conn.IsClosed) > 0) SyncJoinerCount();
        if (_capturing is { Conn.IsClosed: true }) _capturing = null;
        if (_capturing is { Upload: { } up }) PumpUpload(up, MsgType.RejoinChunk);
        var g = Game;
        if (_capturing != null || _saves.Count > 0 || g?.Hooks == null || Phase != NetPhase.Playing || g.CaptureInFlight) return;
        var next = _joiners.FirstOrDefault(x => x.Stage == JoinStage.Queued);
        if (next == null) return;
        int t = g.ScheduleCapture(out var table);
        next.CaptureTick = t;
        next.Stage = JoinStage.Capturing;
        _capturing = next;
        var start = g.Start;
        float speed = g.Speed;
        bool paused = g.Paused;
        int delay = g.Hooks.Delay;
        next.Conn.Send(Msg.Build(MsgType.RejoinStart, w =>
        {
            start.Write(w);
            w.VarU((ulong)t);
            w.U8(next.Turn >= 0 ? (byte)1 : (byte)0);
            table.Write(w);
            w.VarU((ulong)delay);
            w.Raw(speed);
            w.U8(paused ? (byte)1 : (byte)0);
        }));
        next.Conn.PlayerId = next.Pid; // from now on it gets every broadcast (drops, returns, speed, chat) after this tick
        if (paused)
        {
            var frame = RejoinFrame(RejoinRunTo, 0, t);
            foreach (var o in _conns)
                if (o != next.Conn && o.PlayerId > 0 && o.PlayerId != int.MaxValue) o.Send(frame);
        }
    }

    internal override void RejoinCaptured(NetGame game, int tick, byte[]? bytes, ulong stateHash, string? error)
    {
        lock (Gate)
        {
            var j = _capturing;
            if (game != Game || j == null || j.CaptureTick != tick || j.Stage != JoinStage.Capturing) return;
            if (bytes == null)
            {
                RefuseJoiner(j, $"{j.Name} could not join: {error}");
                return;
            }
            j.Hash = stateHash;
            j.Upload = new MapUpload(j.Conn, stateHash, bytes);
            j.Stage = JoinStage.Sending;
            PumpUpload(j.Upload, MsgType.RejoinChunk);
        }
    }

    /// <summary>A decoded turn of any player (network thread under Gate, or the host's sim thread): joiners past their
    /// capture tick get it re-encoded without the stream's type tables.</summary>
    private void OnTurnDecoded(int turn, int tick, Rts.Sim.Orders.Command[] cmds)
    {
        if (_joinerCount == 0) return;
        lock (Gate)
        {
            byte[]? frame = null;
            foreach (var j in _joiners)
            {
                if (j.Stage == JoinStage.Queued || tick <= j.CaptureTick || j.Conn.IsClosed || j.Turn == turn) continue;
                frame ??= TurnFrame(turn, tick, TurnCodec.Encode(cmds));
                j.Conn.Send(frame);
            }
        }
    }

    /// <summary>Under Gate, from OnClosed: true = it was a joiner that never got in (nothing else to do).</summary>
    private bool JoinerClosed(NetConnection c, string reason)
    {
        var j = JoinerOf(c);
        if (j == null) return false;
        _joiners.Remove(j);
        SyncJoinerCount();
        if (_capturing == j) _capturing = null;
        PumpJoiners();
        if (j.Stage == JoinStage.In) return false;
        if (j.Turn < 0) RemovePerson(j.Pid);
        SystemChatAll($"{j.Name} stopped joining ({reason})");
        return true;
    }

    /// <summary>Under Gate: a Defeat-mode player who lost the connection has <see cref="GraceSeconds"/> to come back.</summary>
    private void StartGrace(int turn, string name)
    {
        _graces.RemoveAll(x => x.turn == turn);
        _graces.Add((turn, name, Stopwatch.GetTimestamp() + (long)(GraceSeconds * Stopwatch.Frequency)));
        SystemChatAll($"{name} lost the connection: {GraceSeconds:0} s to reconnect, then the army is defeated");
    }

    /// <summary>Under Gate (Monitor): a grace time ended without a rejoin: the army is defeated at a tick past every
    /// turn held, on every peer.</summary>
    private void PumpGraces()
    {
        if (_graces.Count == 0) return;
        var g = Game;
        if (g?.Hooks is not { } h || Phase != NetPhase.Playing) return;
        long now = Stopwatch.GetTimestamp();
        for (int i = _graces.Count - 1; i >= 0; i--)
        {
            var (turn, name, deadline) = _graces[i];
            if (now < deadline || _joiners.Any(j => j.Turn == turn)) continue;
            _graces.RemoveAt(i);
            if (!g.IsDropped(turn)) continue;
            int tick = h.MaxHeld() + 2 * h.Delay + 6;
            g.ApplyDefeatAt(turn, tick);
            Broadcast(RejoinFrame(RejoinDefeat, turn, tick));
            SystemChatAll($"{name} did not come back in time: army defeated");
        }
    }

    /// <summary>Test hook: closes the connection of <paramref name="playerId"/> as if the network failed (not a Leave).</summary>
    public void CutConnection(int playerId) => Disconnect(playerId, "connection lost");
}

/// <summary>(12a-1) Somebody joined the running game: <paramref name="Army"/> -1 = a new observer;
/// <paramref name="Returned"/> = the player commands its army again.</summary>
public sealed record PlayerJoinedEvent(string Name, int Army, bool Returned) : NetEvent;
