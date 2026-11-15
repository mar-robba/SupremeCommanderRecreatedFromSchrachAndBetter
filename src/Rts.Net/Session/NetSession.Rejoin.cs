namespace Rts.Net.Session;

/// <summary>(12a-1) Reconnect and late join (architecture/multiplayer.md "Reconnect and late join"): the hooks the game
/// calls; the host implements the capture side (HostSession.Rejoin.cs), a client the joiner side (ClientSession.Rejoin.cs).</summary>
public abstract partial class NetSession
{
    /// <summary>Host: the state for the current joiner is captured and encoded (null bytes = failed). Any thread.</summary>
    internal virtual void RejoinCaptured(NetGame game, int tick, byte[]? bytes, ulong stateHash, string? error) { }

    /// <summary>Under the game lock: the game created its hooks (the host taps the decoded turns for joiners).</summary>
    internal virtual void HooksCreated(Lockstep.LockstepHooks hooks) { }

    /// <summary>Joiner: tells the host how far it got.</summary>
    internal virtual void ReportRejoinStatus(NetGame game, RejoinStatusKind kind, ulong hash, long value, string error) { }
}
