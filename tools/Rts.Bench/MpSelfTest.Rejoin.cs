using System.Diagnostics;
using Rts.Net.Headless;
using Rts.Net.Session;
using Rts.Sim.Data;
using Rts.Sim.Persistence;

/// <summary>
/// (12a-1) "rejoin=TICK": the last client's connection dies at TICK (its peer stops there), a new peer with the same
/// name joins the running game 50 ticks later, downloads the captured state, catches up and commands its army again.
/// "late=N": N observers join the running game (at a quarter of the run). The playing peers are throttled (3 ms per
/// tick) so the joiners can catch up. Checks: every hash a joiner computed equals the host's at that tick (and covers
/// every host hash after its capture), the returned army is no longer AI, and the host's replay and the returned
/// player's replay re-simulate in sync (Rts.Bench replay). Exit 1 otherwise.
/// </summary>
static partial class MpSelfTest
{
    private const int JoinThrottleMs = 3;

    private static int RunJoiners(HostSession host, List<ClientSession> clients, List<HeadlessPeer> peers, BlueprintDb db,
                                  int ticks, int rejoinTick, int lateN)
    {
        var joiners = new List<HeadlessPeer>();
        try
        {
            bool rejoin = rejoinTick > 0 && clients.Count > 0;
            var leaving = rejoin ? peers[^1] : null;
            var playing = peers.Where(p => p != leaving).ToList();
            var run = Stopwatch.StartNew();
            foreach (var p in playing) p.Run(ticks, 0.4, (_, _) => Thread.Sleep(JoinThrottleMs));
            leaving?.Run(rejoinTick, 0.4, (_, _) => Thread.Sleep(JoinThrottleMs));
            int lateAt = Math.Max(20, ticks / 4);
            int army = leaving?.Game.LocalArmy ?? -1;
            bool aiBefore = false;
            var order = new List<(int at, string what)>();
            if (lateN > 0) order.Add((lateAt, "late"));
            if (rejoin) order.Add((rejoinTick + 50, "rejoin"));
            foreach (var (at, what) in order.OrderBy(x => x.at))
            {
                if (what == "rejoin")
                {
                    if (!leaving!.Wait(600_000)) throw new TimeoutException("the leaving peer did not reach the rejoin tick");
                    ((ClientSession)leaving.Session).CutConnection();
                    Console.WriteLine($"mp: {leaving.Session.LocalName} (army {army}) lost its connection at tick {leaving.Sim.World.Tick}");
                }
                Wait(() => peers[0].Sim.World.Tick >= at || peers[0].Sim.World.Tick >= ticks - 1, 600_000);
                if (what == "late")
                    for (int i = 0; i < lateN; i++) joiners.Add(Join(host, peers[0], db, "Late" + i, 200 + i));
                else
                {
                    aiBefore = peers[0].Sim.World.Armies[army].IsAI;
                    joiners.Add(Join(host, peers[0], db, leaving!.Session.LocalName, 300));
                }
            }
            foreach (var j in joiners) j.Run(ticks, 0.4);
            foreach (var p in playing.Concat(joiners))
                if (!p.Wait(600_000)) throw new TimeoutException($"{p.Session.LocalName} stuck at tick {p.Sim.World.Tick}");
            double sec = run.Elapsed.TotalSeconds;

            int fails = 0;
            var reference = peers[0].Hashes;
            foreach (var p in playing)
            {
                bool same = p.Hashes.SequenceEqual(reference);
                if (!same || p.Fault != null) fails++;
                Console.WriteLine($"  {p.Session.LocalName,-6} tick {p.Sim.World.Tick}  commands {p.CommandsIssued,5}  waited {p.HeldMs,7:F0} ms  hashes {(same ? "OK" : "DIFFERENT")}" +
                                  (p.Fault != null ? "  FAULT " + p.Fault.Message : ""));
            }
            var refMap = reference.ToDictionary(x => x.tick, x => x.hash);
            foreach (var j in joiners)
            {
                int capture = j.Game.Rejoin?.CaptureTick ?? 0;
                int compared = j.Hashes.Count(x => refMap.ContainsKey(x.tick));
                int expected = reference.Count(x => x.tick > capture);
                bool same = j.Hashes.All(x => !refMap.TryGetValue(x.tick, out var h) || h == x.hash) && compared >= expected && compared > 0;
                if (!same || j.Fault != null) fails++;
                Console.WriteLine($"  {j.Session.LocalName,-6} tick {j.Sim.World.Tick}  {(j.Game.LocalArmy >= 0 ? $"army {j.Game.LocalArmy}" : "observer")}  " +
                                  $"captured at {capture} ({j.Game.Rejoin?.TotalBytes / 1024 ?? 0} KB)  commands {j.CommandsIssued,5}  " +
                                  $"hashes {compared}/{expected} {(same ? "OK" : "DIFFERENT")}" + (j.Fault != null ? "  FAULT " + j.Fault.Message : ""));
            }
            int desync = host.Game!.DesyncTick;
            Console.WriteLine($"mp: {ticks} ticks in {sec:F2} s ({ticks / sec:F0} ticks/s, throttled {JoinThrottleMs} ms/tick), {reference.Count} hash checks, " +
                              $"desync {(desync < 0 ? "none" : "at tick " + desync)}");
            if (rejoin)
            {
                var a = peers[0].Sim.World.Armies[army];
                bool back = aiBefore && !a.IsAI && !a.Name.EndsWith(" (AI)");
                if (!back) fails++;
                Console.WriteLine($"mp: rejoin: AI before the return {aiBefore}, after: IsAI={a.IsAI}, name '{a.Name}' -> {(back ? "returned" : "NOT RETURNED")}");
                fails += CheckReplay(db, peers[0], "host");
                fails += CheckReplay(db, joiners[^1], "returned player");
            }
            bool ok = fails == 0 && desync < 0;
            Console.WriteLine(ok ? "mp: OK" : "mp: FAILED");
            return ok ? 0 : 1;
        }
        finally
        {
            foreach (var j in joiners)
            {
                j.Dispose();
                j.Session.Leave();
            }
        }
    }

    private static HeadlessPeer Join(HostSession host, HeadlessPeer hostPeer, BlueprintDb db, string name, int seed)
    {
        int at = hostPeer.Sim.World.Tick;
        var sw = Stopwatch.StartNew();
        var c = ClientSession.Join("127.0.0.1", host.Port, name);
        Wait(() => c.Game != null);
        var p = new HeadlessPeer(c, db, seed); // blocks until the captured state arrived
        Console.WriteLine($"mp: {name} joined at host tick {at}: state of tick {p.Game.Rejoin?.CaptureTick} " +
                          $"({p.Game.Rejoin?.TotalBytes / 1024 ?? 0} KB) loaded in {sw.ElapsedMilliseconds} ms");
        return p;
    }

    /// <summary>Writes the peer's replay to a temporary file and re-simulates it like "Rts.Bench replay" (0 = in sync).</summary>
    private static int CheckReplay(BlueprintDb db, HeadlessPeer p, string who)
    {
        var info = GameInfo.ForSkirmish(NetGameSetup.ToSkirmish(p.Game.Start), p.Sim, Math.Max(0, p.Game.LocalArmy), false);
        string path = Path.Combine(Path.GetTempPath(), $"rts_mp_rejoin_{Guid.NewGuid():N}{SaveStore.ReplayExt}");
        try
        {
            File.WriteAllBytes(path, SaveGame.EncodeReplay(info, p.Replay()));
            Console.WriteLine($"mp: replay of the {who}:");
            return ReplayBench.Verify([path]) == 0 ? 0 : 1;
        }
        finally { File.Delete(path); }
    }
}
