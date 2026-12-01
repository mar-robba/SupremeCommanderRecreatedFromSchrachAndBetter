using Rts.Sim.Persistence;

namespace Rts.Net.Wire;

/// <summary>Message types (first payload byte). Append-only: the values are on the wire.</summary>
public enum MsgType : byte
{
    None = 0,
    /// <summary>C→H: u32 protocol, str simBuild, str name.</summary>
    Hello = 1,
    /// <summary>H→C: varu playerId.</summary>
    Welcome = 2,
    /// <summary>H→C: str reason (join refused; the host closes the connection).</summary>
    Reject = 3,
    /// <summary>H→C: <see cref="Lobby.LobbyState"/>.</summary>
    Lobby = 4,
    /// <summary>C→H: <see cref="Lobby.LobbyRequest"/>.</summary>
    LobbyRequest = 5,
    /// <summary>C→H: str text. H→C: vari playerId (-1 = system), str name, str text.</summary>
    Chat = 6,
    /// <summary>H→C: <see cref="Lobby.GameStart"/> (everybody builds the simulation).</summary>
    Start = 7,
    /// <summary>C→H: u64 StateHash of the freshly built simulation.</summary>
    Loaded = 8,
    /// <summary>H→C: everybody loaded with the same state: the simulation may run.</summary>
    Go = 9,
    /// <summary>Both: varu turn player, varu tick, block commands (<see cref="Lockstep.TurnCodec"/>).</summary>
    Turn = 10,
    /// <summary>C→H: varu tick, u64 StateHash, varu n, n × u64 per-system sub-hashes (E12: n = 0 except at a desync
    /// dump tick, <see cref="Rts.Sim.Core.StateHashParts"/>).</summary>
    Hash = 11,
    /// <summary>H→C: varu desync tick, str detail, varu dump tick (E12: every peer dumps its state there), str differing
    /// systems ("" until the host compared the dump tick's sub-hashes; sent again then).</summary>
    Desync = 12,
    /// <summary>H→C: varu turn player, varu last tick, u8 <see cref="Rts.Sim.Orders.DropAction"/>, str reason.</summary>
    Drop = 13,
    /// <summary>Both: f32 speed, u8 paused (C→H = request, H→C = the new state).</summary>
    Speed = 14,
    /// <summary>H→C: varu input delay in ticks.</summary>
    Delay = 15,
    /// <summary>Both: i64 sender timestamp.</summary>
    Ping = 16,
    /// <summary>Both: i64 echoed timestamp.</summary>
    Pong = 17,
    /// <summary>Both: str reason (graceful leave / host closed the game).</summary>
    Leave = 18,
    /// <summary>H→C: str reason (game aborted while loading).</summary>
    Abort = 19,
    /// <summary>H→C: varu count, then per turn player varu ping ms (display only).</summary>
    Pings = 20,
    /// <summary>(8b-3) C→H: str map id, u64 content hash (the client lacks the lobby's map file: send it).</summary>
    MapRequest = 21,
    /// <summary>(8b-3) H→C: u64 hash, varu offset, varu total bytes, block data (a piece of the map file).</summary>
    MapChunk = 22,
    /// <summary>(8b-3) C→H: u64 hash, u8 state (0 missing/receiving, 1 have it, 2 failed), varu bytes received.</summary>
    MapStatus = 23,
    /// <summary>(10a-2) C→H: varu turn player (the one everybody waits for), u8 yes. H→C: varu turn player, varu votes,
    /// varu needed, varu count + the voters' turn indices (the tally; votes 0 = cleared).</summary>
    DropVote = 24,
    /// <summary>(10a-2) H→C: varu count, then per person vari player id, vari ping ms (lobby and game; display only).</summary>
    LobbyPings = 25,
    /// <summary>(10a-2) C→H: varu last tick: a defeated player stops sending turns after it and stays as an observer.</summary>
    Resign = 26,
    /// <summary>(10a-3) C→H: str save name (a player asks the host to save the game).</summary>
    SaveRequest = 27,
    /// <summary>(10a-3) H→C: str save id, varu tick, str name, u8 auto, str by (every peer saves after that tick) — or,
    /// with tick 0, str reason (the host refused a request of this client).</summary>
    SaveOrder = 28,
    /// <summary>(10a-3) C→H: str save id, u8 ok, u64 state hash, str error (this peer wrote its file).</summary>
    SaveDone = 29,
    /// <summary>(10a-3) H→C: str save id, u8 ok, str name, str text (the outcome for everybody).</summary>
    SaveResult = 30,
    /// <summary>(10a-3) C→H: str save id, u64 state hash (load lobby: the client lacks the save: send it).</summary>
    SaveFileRequest = 31,
    /// <summary>(10a-3) H→C: u64 state hash, varu offset, varu total bytes, block data (a piece of the save file).</summary>
    SaveChunk = 32,
    /// <summary>(10a-3) C→H: u64 state hash, u8 state (0 receiving / checking, 1 have it, 2 failed), varu bytes received.</summary>
    SaveStatus = 33,
    /// <summary>(12a-1) H→joiner of a running game: GameStart, varu capture tick T, u8 as player, RejoinTable,
    /// varu delay, f32 speed, u8 paused. The state at T follows as RejoinChunk, then every turn after T (stateless payloads).</summary>
    RejoinStart = 34,
    /// <summary>(12a-1) H→joiner: u64 state hash, varu offset, varu total, block (the captured game, like SaveChunk).</summary>
    RejoinChunk = 35,
    /// <summary>(12a-1) joiner→H: u8 state (0 receiving, 1 loaded, 2 caught up, 3 failed), u64 hash, varu value
    /// (bytes received / tick), str error.</summary>
    RejoinStatus = 36,
    /// <summary>(12a-1) H→all: u8 kind (1 player returns, 2 grace over: army defeated, 3 run to tick), varu turn, varu tick.</summary>
    Rejoin = 37,
}

/// <summary>Builds message frames.</summary>
public static class Msg
{
    public const uint ProtocolVersion = 9; // 9 (M8): lobby rules (share, restrictions, AI multipliers, no-rush); 2: LobbyOptions.Game (game options); 3 (8b-3): map files + biome, map transfer; 4 (10a-1): software DMath (other sim results); 5 (10a-2): observers, drop votes, lobby pings, resign; 6 (10a-3): multiplayer save/load (save orders, load lobby, save transfer); 7 (12a-1): reconnect and late join (Rejoin*, grace drops); 8 (E12): sub-hashes in Hash, dump tick + systems in Desync

    [ThreadStatic] private static ByteWriter? _w;

    /// <summary>Encodes a message: <paramref name="body"/> writes the fields into a (thread-local, reused) writer.</summary>
    public static byte[] Build(MsgType type, Action<ByteWriter>? body = null)
    {
        var w = _w ??= new ByteWriter(256);
        w.Clear();
        body?.Invoke(w);
        return Frame.Make(type, w.Span);
    }

    public static byte[] Text(MsgType type, string text) => Build(type, w => w.Str(text));
}
