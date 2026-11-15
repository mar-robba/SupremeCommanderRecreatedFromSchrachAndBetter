using Rts.Net.Lobby;
using Rts.Net.Lockstep;
using Rts.Net.Wire;
using Rts.Sim.Persistence;

namespace Rts.Net.Session;

/// <summary>(12a-1) Joiner side of reconnect and late join (architecture/multiplayer.md "Reconnect and late join"):
/// the running game arrives as <see cref="MsgType.RejoinStart"/> + chunks, then the turns after the capture tick.</summary>
public sealed partial class ClientSession
{
    /// <summary>Under Gate.</summary>
    private void OnRejoinMessage(MsgType type, ByteReader r)
    {
        switch (type)
        {
            case MsgType.RejoinStart:
            {
                var start = GameStart.Read(r);
                int tick = r.Count(int.MaxValue);
                bool asPlayer = r.U8() != 0;
                var table = RejoinTable.Read(r);
                int delay = r.Count(LockstepHooks.MaxDelay);
                float speed = r.Raw<float>();
                bool paused = r.U8() != 0;
                if (Game != null) throw new ProtocolException("rejoin while in a game");
                LobbyRef = start.Lobby;
                PublishLobby();
                int turn = asPlayer ? start.TurnIndexOf(PlayerId) : -1;
                var g = new NetGame(this, start, turn) { Rejoin = new RejoinState(tick, turn >= 0, table) };
                g.SetDelay(delay);
                g.SetSpeed(speed, paused);
                Game = g;
                Phase = NetPhase.Loading;
                Raise(new GameStartingEvent(g));
                break;
            }
            case MsgType.RejoinChunk:
            {
                ulong hash = r.Raw<ulong>();
                long off = (long)r.VarU(), total = (long)r.VarU();
                var block = r.Block();
                if (Game?.Rejoin is not { Ready: false } rj) break;
                if (total <= 0 || total > MaxSaveBytes) throw new ProtocolException("bad rejoin state size");
                if (rj.Buffer == null)
                {
                    rj.Buffer = new byte[total];
                    rj.TotalBytes = total;
                    rj.Hash = hash;
                }
                if (off != rj.ReceivedBytes || off + block.Length > rj.Buffer.Length) throw new ProtocolException("rejoin chunk out of order");
                block.CopyTo(rj.Buffer, off);
                long got = Interlocked.Add(ref rj.ReceivedBytes, block.Length);
                ReportRejoinStatus(Game, RejoinStatusKind.Receiving, 0, got, "");
                if (got == rj.Buffer.Length) rj.Ready = true;
                break;
            }
            case MsgType.Rejoin:
            {
                byte kind = r.U8();
                int turn = r.Count(64), tick = r.Count(int.MaxValue);
                var g = Game;
                if (g == null || (kind != HostSession.RejoinRunTo && (uint)turn >= (uint)g.TurnPlayers)) break;
                if (kind == HostSession.RejoinReturn)
                {
                    g.ApplyReturn(turn, tick);
                    Raise(new PlayerJoinedEvent(g.NameOfTurn(turn), g.Start.TurnArmies[turn], true));
                }
                else if (kind == HostSession.RejoinDefeat) g.ApplyDefeatAt(turn, tick);
                else if (kind == HostSession.RejoinRunTo) g.RunTo(tick);
                break;
            }
        }
    }

    internal override void ReportRejoinStatus(NetGame game, RejoinStatusKind kind, ulong hash, long value, string error)
    {
        if (game != Game || game.Offline || Phase == NetPhase.Closed) return;
        _conn.Send(Msg.Build(MsgType.RejoinStatus, w =>
        {
            w.U8((byte)kind);
            w.Raw(hash);
            w.VarU((ulong)Math.Max(0, value));
            w.Str(error);
        }));
    }

    /// <summary>Joiner: building the game from the downloaded state failed (the host refuses it and tells the others).</summary>
    public void ReportRejoinFailed(string error)
    {
        if (Game is { } g) ReportRejoinStatus(g, RejoinStatusKind.Failed, 0, 0, error);
    }

    /// <summary>Test hook / "connection lost" demo: the connection to the host fails (no Leave is sent).</summary>
    public void CutConnection() => _conn.Close("connection lost");
}
