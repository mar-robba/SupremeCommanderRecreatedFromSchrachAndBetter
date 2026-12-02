using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Map;
using Rts.Sim.Snapshot;
using Rts.Sim.Systems;
using Rts.Sim.World;

namespace Rts.Sim.Tests;

/// <summary>(M7) Radar jamming, identified contacts, fog memory of props (Intel/JammerSystem, Identification, PropFog).</summary>
public class IntelCompletionTests
{
    private static Simulation World(params int[] teams)
    {
        if (teams.Length == 0) teams = [0, 1];
        var heights = new float[129 * 129];
        Array.Fill(heights, 10f);
        var terrain = new Terrain(128, 128, heights, 0f, [], [new Vector2(20, 20), new Vector2(108, 108)], 1);
        var armies = teams.Select((t, a) => new Army { Index = a, Team = t, Name = $"A{a}" }).ToArray();
        return new Simulation(new SimWorld(TestUtil.Db, terrain, armies, 1, unitCapacity: 1024, projectileCapacity: 4096));
    }

    private static UnitHandle Spawn(Simulation sim, string bp, int army, float x, float z) => CombatWorld.Spawn(sim, bp, army, x, z);

    private static SimSnapshot Snap(Simulation sim, int army)
    {
        var s = new SimSnapshot();
        sim.WriteSnapshot(s, army);
        return s;
    }

    /// <summary>Army 0: radar at (20,64); army 1: a jamming SCU at (100,64); army 2 (team of army 1 when allied) a radar.</summary>
    private static (Simulation sim, UnitHandle scu, int army1Units) JammerWorld(int[] teams, bool omni = false)
    {
        var sim = World(teams);
        Spawn(sim, "uef_t3_power_generator", 0, 14, 40);
        Spawn(sim, "uef_t1_radar", 0, 20, 64);
        if (omni) Spawn(sim, "uef_t3_omni_sensor", 0, 20, 90);
        Spawn(sim, "uef_t3_power_generator", 1, 118, 118);
        var scu = Spawn(sim, "uef_scu+RadarJammer", 1, 100, 64);
        if (teams.Length > 2)
        {
            Spawn(sim, "uef_t3_power_generator", 2, 118, 10);
            Spawn(sim, "uef_t1_radar", 2, 110, 10);
        }
        foreach (var a in sim.World.Armies) a.Eco.Energy = a.Eco.EnergyMax;
        TestUtil.Run(sim, 5);
        return (sim, scu, 2);
    }

    [Fact]
    public void JammerShowsFalseBlipsToEnemyRadarOnly()
    {
        var (sim, scu, army1Units) = JammerWorld([0, 1, 1]);
        var w = sim.World;
        Assert.Equal(10, JammerState.Of(w).Blips.Count);
        var s = Snap(sim, 0);
        int fromArmy1 = 0;
        for (int k = 0; k < s.BlipCount; k++)
        {
            ref var b = ref s.Blips[k];
            if (b.Army != 1) continue;
            fromArmy1++;
            Assert.False(w.Intel.IsPositionVisible(0, new Vector2(b.Pos.X, b.Pos.Z)), "a false blip in vision");
            Assert.Equal(-1, b.Bp);
        }
        Assert.Equal(army1Units + 10, fromArmy1); // the SCU, its power generator, 10 false blips
        // False blips wander within the jam radius of the SCU.
        foreach (var f in JammerState.Of(w).Blips)
            Assert.InRange(Vector2.Distance(JammerSystem.PositionOf(w, f), w.Units.Pos[scu.Index]), 0, 26.01f);
        // The ally (army 2) has radar over the jammer: never fooled.
        var ally = Snap(sim, 2);
        for (int k = 0; k < ally.BlipCount; k++) Assert.NotEqual(1, ally.Blips[k].Army);
        // Ids do not tell false blips from real ones (no slot numbers).
        Assert.Equal(s.BlipCount, s.Blips.Take(s.BlipCount).Select(b => b.Id).Distinct().Count());
    }

    [Fact]
    public void OmniClearsFalseBlipsAndIdentifiesContacts()
    {
        var (sim, scu, army1Units) = JammerWorld([0, 1], omni: true);
        var s = Snap(sim, 0);
        Assert.Equal(army1Units, s.Blips.Take(s.BlipCount).Count(b => b.Army == 1));
        var scuBlip = s.Blips.Take(s.BlipCount).Single(b => Vector2.Distance(new Vector2(b.Pos.X, b.Pos.Z), sim.World.Units.Pos[scu.Index]) < 0.01f);
        Assert.Equal(sim.World.Units.Bp[scu.Index], scuBlip.Bp); // omni identifies (assumption, see Identification)
    }

    [Fact]
    public void PausedJammerStopsJamming()
    {
        var (sim, scu, army1Units) = JammerWorld([0, 1]);
        sim.World.Units.Flags[scu.Index] |= UnitFlags.Paused;
        TestUtil.Run(sim, 2);
        Assert.Empty(JammerState.Of(sim.World).Blips);
        var s = Snap(sim, 0);
        Assert.Equal(army1Units, s.Blips.Take(s.BlipCount).Count(b => b.Army == 1));
    }

    [Fact]
    public void JammingIsDeterministicAcrossThreadCounts()
    {
        (ulong, ulong) RunWith(int threads) => TestWorld.WithThreads(threads, () =>
        {
            var (sim, _, _) = JammerWorld([0, 1]);
            TestUtil.Run(sim, 80);
            return (sim.StateHash(), JammerSystem.Hash(sim.World));
        });
        var one = RunWith(1);
        Assert.NotEqual(0UL, one.Item2);
        Assert.Equal(one, RunWith(4));
    }

    [Fact]
    public void IdentifiedContactKeepsItsTypeUntilTheContactBreaks()
    {
        var sim = World();
        var w = sim.World;
        Spawn(sim, "uef_t3_power_generator", 0, 14, 40);
        var radar = Spawn(sim, "uef_t1_radar", 0, 20, 64);
        var tank = Spawn(sim, "uef_t1_tank", 1, 30, 64);       // in the radar's vision
        var unseen = Spawn(sim, "uef_t1_tank", 1, 100, 20);    // only ever on radar
        foreach (var a in w.Armies) a.Eco.Energy = a.Eco.EnergyMax;
        TestUtil.Run(sim, 3);
        w.Units.Pos[tank.Index] = new Vector2(90, 64);          // out of sight, still on radar
        TestUtil.Run(sim, 2);
        int BpOfBlipAt(SimSnapshot s, Vector2 p) => s.Blips.Take(s.BlipCount).Single(b => Vector2.Distance(new Vector2(b.Pos.X, b.Pos.Z), p) < 0.01f).Bp;
        var snap = Snap(sim, 0);
        Assert.Equal(w.Units.Bp[tank.Index], BpOfBlipAt(snap, new Vector2(90, 64)));
        Assert.Equal(-1, BpOfBlipAt(snap, w.Units.Pos[unseen.Index])); // never seen: unknown
        // The radar goes off for a tick: the contact breaks and the identity is lost.
        w.Units.Flags[radar.Index] |= UnitFlags.Paused;
        TestUtil.Run(sim, 1);
        w.Units.Flags[radar.Index] &= ~UnitFlags.Paused;
        TestUtil.Run(sim, 1);
        Assert.Equal(-1, BpOfBlipAt(Snap(sim, 0), new Vector2(90, 64)));
    }

    [Fact]
    public void PropsUnderFogStayAsLastSeenAndNeverExploredOnesAreAbsent()
    {
        var sim = World();
        var w = sim.World;
        var scout = Spawn(sim, "uef_t1_tank", 0, 30, 64); // vision 20
        TestUtil.Run(sim, 2);
        int wreck = w.Props.Spawn(new Vector2(35, 64), 0, -1, 1, 100, 0);
        int far = w.Props.Spawn(new Vector2(110, 110), 0, -1, 1, 100, 0); // never explored by army 0
        TestUtil.Run(sim, 1);
        PropView? Find(SimSnapshot s, int slot) => s.Props.Take(s.PropCount).Where(p => p.Id == w.Props.Id[slot]).Select(p => (PropView?)p).FirstOrDefault();
        Assert.Equal(100f, Find(Snap(sim, 0), wreck)!.Value.Mass);
        Assert.Null(Find(Snap(sim, 0), far));

        w.Units.Pos[scout.Index] = new Vector2(30, 120); // the wreck's cell goes under the fog
        TestUtil.Run(sim, 1);
        w.Props.Touch(wreck);
        w.Props.Mass[wreck] = 10; // reclaimed out of sight
        TestUtil.Run(sim, 1);
        Assert.Equal(100f, Find(Snap(sim, 0), wreck)!.Value.Mass); // last seen
        Assert.Equal(10f, Find(Snap(sim, -1), wreck)!.Value.Mass); // no fog: live
        int wreckId = w.Props.Id[wreck];
        w.Props.Free(wreck); // gone out of sight: still remembered
        int fresh = w.Props.Spawn(new Vector2(40, 66), 0, -1, 1, 50, 0); // appears out of sight: unknown
        TestUtil.Run(sim, 1);
        var s = Snap(sim, 0);
        Assert.Contains(s.Props.Take(s.PropCount), p => p.Id == wreckId && p.Mass == 100f);
        Assert.Null(Find(s, fresh));

        w.Units.Pos[scout.Index] = new Vector2(30, 64); // seen again: the live state
        TestUtil.Run(sim, 1);
        s = Snap(sim, 0);
        Assert.DoesNotContain(s.Props.Take(s.PropCount), p => p.Id == wreckId);
        Assert.Equal(50f, Find(s, fresh)!.Value.Mass);
        Assert.Equal(0, w.Intel.PropMemoCount(0));
    }

    [Fact]
    public void FogInvariantHoldsForPropsInASkirmish()
    {
        var tw = TestWorld.Skirmish(seed: 7, mapSize: 256);
        tw.Run(200);
        var inv = new Testing.SimInvariants();
        var report = inv.Check(tw.W);
        Assert.DoesNotContain("fog.prop", report.ToString());
    }
}
