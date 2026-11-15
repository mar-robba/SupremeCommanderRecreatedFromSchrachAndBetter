namespace Rts.Sim.Orders;

/// <summary>What happens to the army of a player who left a multiplayer game (lobby option of the host).</summary>
public enum DropAction : byte { AiTakeover, Defeat }

/// <summary>
/// A multiplayer player left (disconnect/timeout/quit). Never issued by a client: the lockstep layer (Rts.Net) adds
/// it to the first tick after the player's last turn on every peer, so all sims apply it at the same tick (and the
/// replay records it). <see cref="DropAction.AiTakeover"/>: the skirmish AI takes the army over;
/// <see cref="DropAction.Defeat"/>: the army is destroyed (like losing its commander).
/// </summary>
public sealed record PlayerLeftCommand(int Army, DropAction Action) : Command(Army);

/// <summary>
/// A multiplayer player who had left rejoined the running game (12a-1, architecture/multiplayer.md "Reconnect and late
/// join"). Never issued by a client: the lockstep layer adds it, on every peer, at the tick the host announced as the
/// first tick that player's turns are needed again. The army leaves the skirmish AI and loses its " (AI)" name suffix;
/// a defeated army is not brought back (no-op).
/// </summary>
public sealed record PlayerReturnedCommand(int Army) : Command(Army);
