using Rts.Net.Headless;
using Rts.Net.Lobby;
using Rts.Net.Session;
using static Rts.Net.Tests.NetTestUtil;

namespace Rts.Net.Tests;

/// <summary>(12a-1) Joining a running game: a late observer, a dropped player coming back (AI takeover and Defeat mode with
/// the grace time), refusals, and the save / replay of a game with a rejoin. Real TCP on 127.0.0.1.</summary>
public class RejoinTests
{
    /// <summary>The peers' sims are throttled a little (ms per tick) so that a joiner can catch up with a running game.</summary>
    private const int ThrottleMs = 3;

    private static void Throttle(HeadlessPeer p, int tick) => Thread.Sleep(ThrottleMs);

    private static void RunThrottled(IEnumerable<HeadlessPeer> peers, int ticks, double rate = 0.3)
    {
        foreach (var p in peers) p.Run(ticks, rate, Throttle);
    }

    private static void WaitAll(IEnumerable<HeadlessPeer> peers)
    {
        var list = peers.ToList();
        foreach (var p in list)
            Assert.True(p.Wait(90000), $"{p.Session.LocalName} did not finish (tick {p.Sim.World.Tick}, waiting for {p.Game.WaitingFor})"
                + string.Concat(list.Where(q => q.Fault != null).Select(q => $"; {q.Session.LocalName} fault: {q.Fault}")));
        foreach (var p in list) Assert.Null(p.Fault);
    }

    /// <summary>Every hash both peers computed at the same tick is equal; returns how many ticks were compared.</summary>
    private static int AssertSameHashesWhereBoth(HeadlessPeer a, HeadlessPeer b)
    {
        var map = new Dictionary<int, ulong>();
        foreach (var (t, h) in a.Hashes) map[t] = h;
        int n = 0;
        foreach (var (t, h) in b.Hashes)
            if (map.TryGetValue(t, out var ha))
            {
                Assert.True(ha == h, $"{a.Session.LocalName}/{b.Session.LocalName} differ at tick {t}");
                n++;
            }
        return n;
    }

    private static HeadlessPeer JoinLate(HostSession host, string name, bool observe = false, int seed = 11)
    {
        var c = ClientSession.Join("127.0.0.1", host.Port, name, observe: observe);
        WaitFor(() => c.Game != null || c.Phase == NetPhase.Closed, "the joiner's game", 20000);
        Assert.True(c.Game != null, "refused: " + c.CloseReason);
        return new HeadlessPeer(c, Db, seed);
    }

    [Fact]
    public void LateObserverCatchesUpAndStaysInSync()
    {
        var (host, clients) = MakeLobby(2, 0);
        var peers = Start(host, clients);
        HeadlessPeer? late = null;
        try
        {
            RunThrottled(peers, 900);
            WaitFor(() => peers[0].Sim.World.Tick >= 150, "tick 150");
            late = JoinLate(host, "Watcher");
            Assert.Equal(-1, late.Game.LocalArmy);
            Assert.True(late.Sim.World.Tick >= 150);
            late.Run(900, 0);
            WaitAll(peers.Append(late));
            Assert.True(AssertSameHashesWhereBoth(peers[0], late) > 10);
            Assert.False(late.Game.CatchingUp);
            Assert.Contains(Drain(host), e => e is PlayerJoinedEvent { Returned: false });
        }
        finally
        {
            late?.Dispose();
            Close(host, clients, peers);
        }
    }

    [Fact]
    public void DroppedPlayerRejoinsAndCommandsItsArmyAgain()
    {
        var (host, clients) = MakeLobby(3, 0); // On drop = AI takeover
        var peers = Start(host, clients);
        HeadlessPeer? back = null;
        try
        {
            int army = peers[2].Game.LocalArmy;
            string name = clients[1].LocalName;
            RunThrottled(peers.Take(2), 1100);
            peers[2].Run(160, 0.3, Throttle);
            Assert.True(peers[2].Wait(30000));
            clients[1].CutConnection(); // its program died at tick ~160
            WaitFor(() => host.Game!.IsDropped(2), "the drop on the host");
            WaitFor(() => peers[0].Sim.World.Tick >= 300, "tick 300");
            Assert.True(peers[0].Sim.World.Armies[army].IsAI);
            back = JoinLate(host, name);
            Assert.Equal(army, back.Game.LocalArmy);
            back.Run(1100, 0.3);
            WaitAll([peers[0], peers[1], back]);
            Assert.True(AssertSameHashesWhereBoth(peers[0], back) > 10);
            Assert.Equal(peers[0].Hashes.Count, peers[1].Hashes.Count);
            Assert.True(AssertSameHashesWhereBoth(peers[0], peers[1]) == peers[0].Hashes.Count);
            foreach (var p in new[] { peers[0], peers[1], back })
            {
                var a = p.Sim.World.Armies[army];
                Assert.False(a.IsAI, $"{p.Session.LocalName}: still AI");
                Assert.False(a.Name.EndsWith(" (AI)"), a.Name);
            }
            Assert.False(host.Game!.IsDropped(2));
            Assert.Contains(Drain(host), e => e is PlayerJoinedEvent { Returned: true } j && j.Army == army);
        }
        finally
        {
            back?.Dispose();
            Close(host, clients, peers);
        }
    }
}
