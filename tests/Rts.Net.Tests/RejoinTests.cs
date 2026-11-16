using Rts.Net.Headless;
using Rts.Net.Lobby;
using Rts.Net.Session;
using Rts.Net.Transport;
using Rts.Net.Wire;
using Rts.Sim.Orders;
using Rts.Sim.Persistence;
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

    private static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "rts_rejoin_" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(d);
        return d;
    }

    private static SaveResultEvent WaitResult(NetSession s, List<NetEvent> seen)
    {
        SaveResultEvent? r = null;
        WaitFor(() =>
        {
            while (s.TryGetEvent(out var e))
            {
                seen.Add(e);
                if (e is SaveResultEvent x) r = x;
            }
            return r != null;
        }, "save result", 30000);
        return r!;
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
        string[] dirs = [TempDir(), TempDir(), TempDir()];
        host.SaveDir = dirs[0];
        clients[0].SaveDir = dirs[1];
        clients[1].SaveDir = dirs[2];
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
            back.Session.SaveDir = dirs[2];
            back.Run(1100, 0.3);
            WaitFor(() => !peers[0].Sim.World.Armies[army].IsAI, "the return", 30000);
            Assert.Null(host.OrderSave("mp_rejoin")); // a multiplayer save made after the rejoin
            WaitAll([peers[0], peers[1], back]);
            var seen = new List<NetEvent>();
            var res = WaitResult(host, seen);
            Assert.True(res.Ok, res.Text);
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
            Assert.Contains(seen, e => e is PlayerJoinedEvent { Returned: true } j && j.Army == army);
            // The save opens a load lobby with the three players (the returned one under its own name).
            foreach (var d in dirs) WaitFor(() => File.Exists(Path.Combine(d, "mp_rejoin" + SaveStore.SaveExt)), "save in " + d);
            var infos = dirs.Select(d => MultiplayerSaveInfo.ReadStateHash(File.ReadAllBytes(Path.Combine(d, "mp_rejoin" + SaveStore.SaveExt)))).ToList();
            Assert.All(infos, i => Assert.Equal(infos[0].stateHash, i.stateHash));
            var lobby = LobbyState.ForLoad(infos[0].info, infos[0].stateHash, 1000);
            Assert.Equal(new[] { "Host", "P1", "P2" }, lobby.Slots.Where(LobbyState.IsFreeSavedSlot).Select(s => s.SavedName));
            // The replays of the host and of the returned player (started from the captured one) re-simulate in sync.
            foreach (var p in new[] { peers[0], back })
            {
                var info = GameInfo.ForSkirmish(NetGameSetup.ToSkirmish(p.Game.Start), p.Sim, Math.Max(0, p.Game.LocalArmy), false);
                var player = new ReplayPlayer(info, p.Replay(), Db, p.Sim.World.Terrain);
                Assert.True(player.RunToEnd());
                Assert.Equal(-1, player.DesyncTick);
                Assert.Equal(1100, player.Tick);
                Assert.True(player.HashesVerified > 50, $"{p.Session.LocalName}: {player.HashesVerified} hashes verified");
            }
        }
        finally
        {
            back?.Dispose();
            Close(host, clients, peers);
            foreach (var d in dirs) Directory.Delete(d, true);
        }
    }

    /// <summary>Defeat mode: a lost connection gets the grace time (the army stands); inside it the player comes back,
    /// after it the army is defeated at the same tick on every peer and the joiner of that name only watches.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DefeatModeGraceTime(bool backInTime)
    {
        var (host, clients) = MakeLobby(3, 0, o => o.OnDrop = DropAction.Defeat);
        host.GraceSeconds = backInTime ? 60 : 0.3;
        var peers = Start(host, clients);
        HeadlessPeer? back = null;
        try
        {
            int army = peers[2].Game.LocalArmy;
            RunThrottled(peers.Take(2), 1000);
            peers[2].Run(160, 0.3, Throttle);
            Assert.True(peers[2].Wait(30000));
            clients[1].CutConnection();
            WaitFor(() => host.Game!.IsDropped(2), "the drop on the host");
            if (!backInTime)
                WaitFor(() => peers[0].Sim.World.Armies[army].Defeated && peers[1].Sim.World.Armies[army].Defeated, "the defeat after the grace time", 20000);
            else
            {
                WaitFor(() => peers[0].Sim.World.Tick >= 260, "tick 260");
                Assert.False(peers[0].Sim.World.Armies[army].Defeated);
                Assert.False(peers[0].Sim.World.Armies[army].IsAI); // the army stands without orders
            }
            back = JoinLate(host, "p2"); // names match case-insensitively
            back.Run(1000, 0.3);
            WaitAll([peers[0], peers[1], back]);
            Assert.True(AssertSameHashesWhereBoth(peers[0], back) > 10);
            Assert.True(AssertSameHashesWhereBoth(peers[0], peers[1]) == peers[0].Hashes.Count);
            foreach (var p in new[] { peers[0], peers[1], back })
                Assert.Equal(!backInTime, p.Sim.World.Armies[army].Defeated);
            Assert.Equal(!backInTime, host.Game!.IsDropped(2));
            Assert.Contains(Drain(host), e => e is PlayerJoinedEvent j && j.Returned == backInTime);
        }
        finally
        {
            back?.Dispose();
            Close(host, clients, peers);
        }
    }

    /// <summary>A capture waits for a pending save (one at a time); the save and the late observer both succeed.</summary>
    [Fact]
    public void JoinWhileASaveIsPending()
    {
        var (host, clients) = MakeLobby(2, 0);
        string[] dirs = [TempDir(), TempDir(), TempDir()];
        host.SaveDir = dirs[0];
        clients[0].SaveDir = dirs[1];
        var peers = Start(host, clients);
        HeadlessPeer? late = null;
        try
        {
            RunThrottled(peers, 800);
            WaitFor(() => peers[0].Sim.World.Tick >= 120, "tick 120");
            Drain(host);
            Assert.Null(host.OrderSave("mp_pending"));
            late = JoinLate(host, "Watcher");
            late.Session.SaveDir = dirs[2];
            late.Run(800, 0);
            WaitAll(peers.Append(late));
            var seen = new List<NetEvent>();
            Assert.True(WaitResult(host, seen).Ok);
            int saveTick = seen.OfType<SaveOrderedEvent>().Single().Tick;
            Assert.True(late.Game.Rejoin!.CaptureTick >= saveTick, $"capture {late.Game.Rejoin.CaptureTick} before the save tick {saveTick}");
            Assert.True(AssertSameHashesWhereBoth(peers[0], late) > 10);
            Assert.False(host.Joining);
        }
        finally
        {
            late?.Dispose();
            Close(host, clients, peers);
            foreach (var d in dirs) Directory.Delete(d, true);
        }
    }

    [Fact]
    public void JoinersAreRefusedWithAReason()
    {
        var (host, clients) = MakeLobby(2, 0);
        var peers = Start(host, clients);
        try
        {
            RunThrottled(peers, 400);
            WaitFor(() => peers[0].Sim.World.Tick >= 50, "tick 50");
            // A player of that name is still connected (the host's own name too).
            var e1 = Assert.Throws<NetJoinException>(() => ClientSession.Join("127.0.0.1", host.Port, "P1"));
            Assert.Contains("still in the game", e1.Message);
            Assert.Throws<NetJoinException>(() => ClientSession.Join("127.0.0.1", host.Port, "HOST"));
            // A different build: refused before anything else.
            string? reject = null;
            using var raw = new NetConnection(NetConnection.Connect("127.0.0.1", host.Port), (c, t, r) =>
            {
                if (t == MsgType.Reject) reject = r.Str();
            }, (c, why) => { });
            raw.Send(Msg.Build(MsgType.Hello, w =>
            {
                w.VarU(Msg.ProtocolVersion);
                w.Str("other-build");
                w.Str("Stranger");
                w.U8(0);
            }));
            WaitFor(() => reject != null, "the reject");
            Assert.Contains("build", reject);
            WaitAll(peers);
            Assert.True(AssertSameHashesWhereBoth(peers[0], peers[1]) == peers[0].Hashes.Count);
        }
        finally { Close(host, clients, peers); }
    }
}
