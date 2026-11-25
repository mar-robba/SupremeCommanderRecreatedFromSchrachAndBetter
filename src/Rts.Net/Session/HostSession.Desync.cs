using Rts.Net.Transport;
using Rts.Net.Wire;
using Rts.Sim.Core;

namespace Rts.Net.Session;

/// <summary>
/// (E12) The host's side of a desync: it picks the dump tick (<see cref="ScheduleHostDump"/>), keeps its own sub-hashes
/// of that tick (<see cref="_hostParts"/>, from its Hash) and compares them with each peer's
/// (<see cref="ReportSystems"/>): the differing systems go to every peer in a second Desync message, to the system
/// chat and to <see cref="NetGame.DesyncSystems"/>.
/// </summary>
public sealed partial class HostSession
{
    /// <summary>The host's sub-hashes per dump tick (under <see cref="NetSession.Gate"/>).</summary>
    private readonly Dictionary<int, ulong[]> _hostParts = new();

    /// <summary>Under Gate: the dump tick of this game (picked once, past every turn the host holds; 0 = no hooks yet).</summary>
    private static int ScheduleHostDump(NetGame g)
    {
        if (g.DesyncDumpTick >= 0) return g.DesyncDumpTick;
        if (g.Hooks is not { } h) return 0;
        int t = h.ScheduleDumpAfterTurns();
        g.ScheduleDesyncDump(t);
        return t;
    }

    private static byte[] DesyncFrame(int tick, string detail, int dumpTick, string systems) => Msg.Build(MsgType.Desync, w =>
    {
        w.VarU((ulong)tick);
        w.Str(detail);
        w.VarU((ulong)Math.Max(0, dumpTick));
        w.Str(systems);
    });

    /// <summary>Under Gate: a player's sub-hashes against the host's of the same tick.</summary>
    private void ReportSystems(NetGame g, int turn, int tick, bool hashDiffers, ulong[] theirs, ulong[] mine)
    {
        string diff = StateHashParts.Differing(theirs, mine);
        if (diff.Length == 0 && !hashDiffers) return; // this peer agrees with the host
        string line = $"{g.NameOfTurn(turn)}: {(diff.Length > 0 ? diff : "no saved field differs")}";
        string all = g.DesyncSystems.Length == 0 ? line : g.DesyncSystems + "; " + line;
        if (!g.SetDesyncSystems(all)) return;
        Broadcast(DesyncFrame(g.DesyncTick, g.DesyncDetail ?? "", tick, all));
        Raise(new DesyncSystemsEvent(tick, all));
        SystemChatAll($"DESYNC systems at tick {tick}: {line}");
    }

    /// <summary>Under Gate: an observer's sub-hashes (the result goes to that observer only).</summary>
    private void ObserverSystems(NetConnection c, int tick, bool hashDiffers, ulong[] theirs, ulong[] mine)
    {
        string diff = StateHashParts.Differing(theirs, mine);
        if (diff.Length == 0 && !hashDiffers) return;
        c.Send(DesyncFrame(tick, "", tick, $"{c.Name} (observer): {(diff.Length > 0 ? diff : "no saved field differs")}"));
    }
}
