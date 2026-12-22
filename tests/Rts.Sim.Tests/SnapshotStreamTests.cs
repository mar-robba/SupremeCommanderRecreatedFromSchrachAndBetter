using System.Numerics;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Orders;
using Rts.Sim.Snapshot;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// (E4) The snapshot stream (Snapshot/SnapshotStream.cs) and its consumer (Snapshot/SnapshotMirror.cs): a mirror kept
/// from deltas, with snapshots dropped in between, holds exactly the props and the fog of a full write; world swaps,
/// view switches and a mirror out of step get everything again; a fallen tree that burns keeps its fall tick.
/// </summary>
public class SnapshotStreamTests
{
    /// <summary>A busy world: blasts that burn and fell trees, new wrecks, commanders reclaiming, scouts roaming.</summary>
    private sealed class Driver
    {
        private readonly Simulation _sim;
        private readonly Random _rng;
        private readonly List<UnitHandle>[] _scouts;

        public Driver(Simulation sim, int seed)
        {
            _sim = sim;
            _rng = new Random(seed);
            var w = sim.World;
            _scouts = new List<UnitHandle>[w.Armies.Length];
            for (int a = 0; a < w.Armies.Length; a++)
            {
                _scouts[a] = new List<UnitHandle>();
                int bp = w.Blueprints.Factions.RoleBlueprint(w.Armies[a].Faction, FactionRoles.ScoutT1);
                if (bp < 0) continue;
                var home = w.Units.Pos[w.Armies[a].Commander.Index];
                for (int k = 0; k < 3; k++) _scouts[a].Add(TestUtil.Spawn(sim, w.Blueprints[bp].Id, a, home + new Vector2(6 + 3 * k, 6)));
            }
        }

        public void Step()
        {
            var w = _sim.World;
            var props = w.Props;
            var cmds = new List<Command>();
            if (props.Count > 0 && _rng.Next(3) == 0)
            {
                var at = props.Pos[props.AliveList[_rng.Next(props.Count)]] + new Vector2(_rng.NextSingle() * 2 - 1, _rng.NextSingle() * 2 - 1);
                if (FarFromCommanders(w, at, 25))
                {
                    bool big = _rng.Next(3) == 0;
                    w.Events.AreaDamage.Add(new AreaDamageEvent
                    {
                        Center = at, Radius = big ? 4 : 2.5f, Amount = big ? 5000 : 100, Source = UnitHandle.None, SourceArmy = 1,
                    });
                }
            }
            if (_rng.Next(15) == 0)
            {
                var at = new Vector2(_rng.NextSingle() * w.Terrain.Width, _rng.NextSingle() * w.Terrain.Height);
                props.Spawn(at, _rng.NextSingle() * 6f, -1, 1f + _rng.NextSingle(), 40f, 0f); // a new wreck
            }
            for (int a = 0; a < w.Armies.Length; a++)
            {
                var cmd = w.Armies[a].Commander;
                if (props.Count > 0 && _rng.Next(30) == 0 && w.Units.IsActive(cmd))
                {
                    int p = props.AliveList[_rng.Next(props.Count)];
                    cmds.Add(new IssueOrderCommand(a, [cmd], Order.ReclaimAt(UnitHandle.None, props.Pos[p]), false));
                }
                if (_rng.Next(12) == 0)
                    foreach (var s in _scouts[a])
                        cmds.Add(new IssueOrderCommand(a, [s], Order.MoveTo(new Vector2(_rng.NextSingle() * w.Terrain.Width, _rng.NextSingle() * w.Terrain.Height)), false));
            }
            _sim.Step(cmds.ToArray());
        }

        private static bool FarFromCommanders(SimWorld w, Vector2 p, float r)
        {
            foreach (var a in w.Armies)
                if (w.Units.IsActive(a.Commander) && Vector2.Distance(w.Units.Pos[a.Commander.Index], p) < r) return false;
            return true;
        }
    }

    /// <summary>The client side of a runner: writes every tick into a small pool, takes some of them.</summary>
    private sealed class Consumer
    {
        public readonly SnapshotStream Stream = new();
        public readonly SnapshotMirror Mirror = new();
        private readonly SimSnapshot[] _pool = [new(), new(), new()];
        private int _next;
        public int Taken, Deltas, DeltaProps;

        /// <summary>Writes one snapshot; takes and applies it when <paramref name="take"/>.</summary>
        public SimSnapshot Write(Simulation sim, int view, bool take)
        {
            var s = _pool[_next++ % _pool.Length];
            sim.WriteSnapshot(s, view, Stream);
            if (!take) return s;
            Stream.Taken(s.StreamSeq);
            Assert.True(Mirror.Apply(s), $"delta {s.StreamSeq} base {s.PropBaseSeq} vs mirror {Mirror.Seq}");
            Taken++;
            if (!s.PropsFull) { Deltas++; DeltaProps += s.PropCount + s.PropRemovedCount; }
            return s;
        }

        public void AssertMatches(Simulation sim, int view, string when)
        {
            var full = new SimSnapshot();
            sim.WriteSnapshot(full, view);
            Assert.True(full.PropsFull);
            Assert.Null(Mirror.Diff(full) is string d ? $"{when}: {d}" : null);
        }
    }

    /// <summary><paramref name="writeEvery"/> &gt; 1 = a consumer that writes only every few ticks (the fog invariant writes
    /// every 50): fog cells that go in and out of vision between two writes must not lose a forgotten memo.</summary>
    [Theory]
    [InlineData(-1, 1.0, 1)]
    [InlineData(-1, 0.3, 1)]
    [InlineData(0, 1.0, 1)]
    [InlineData(0, 0.25, 1)]
    [InlineData(0, 1.0, 50)]
    [InlineData(1, 0.5, 7)]
    public void MirrorOfTheDeltasEqualsTheFullWrite(int view, double takeShare, int writeEvery)
    {
        var sim = TestUtil.NewSkirmish(seed: 11);
        var drv = new Driver(sim, 5);
        var c = new Consumer();
        var rng = new Random(9);
        int fallen = 0, burnt = 0;
        for (int t = 0; t < 2000; t++)
        {
            drv.Step();
            bool check = t % 100 == 99;
            if (!check && t % writeEvery != 0) continue;
            c.Write(sim, view, check || rng.NextDouble() < takeShare);
            if (check) c.AssertMatches(sim, view, $"tick {sim.World.Tick}");
        }
        var props = sim.World.Props;
        foreach (int i in props.AliveList)
        {
            if ((props.Flags[i] & PropFlags.Fallen) != 0) fallen++;
            if ((props.Flags[i] & PropFlags.Burnt) != 0) burnt++;
        }
        Assert.True(fallen > 5 && burnt > 5, $"{fallen} fallen, {burnt} burnt trees: the driver did not stir the props");
        Assert.True(c.Deltas > c.Taken / 2, $"{c.Deltas} of {c.Taken} taken snapshots were deltas");
        Assert.True(c.DeltaProps < c.Deltas * props.Count / 4, $"{c.DeltaProps} props in {c.Deltas} deltas of a {props.Count}-prop world");
    }

    [Fact]
    public void QuietWorldSendsNothing()
    {
        var sim = TestUtil.NewSkirmish(seed: 3);
        var c = new Consumer();
        TestUtil.Run(sim, 5);
        var first = c.Write(sim, 0, true);
        Assert.True(first.PropsFull && first.FogFull);
        SimSnapshot s = first;
        for (int t = 0; t < 10; t++)
        {
            sim.Step();
            s = c.Write(sim, 0, true);
        }
        Assert.False(s.PropsFull);
        Assert.False(s.FogFull);
        Assert.Equal(0, s.PropCount + s.PropRemovedCount);
        Assert.Equal(0, s.FogRectCount);
        c.AssertMatches(sim, 0, "quiet");
    }

    [Fact]
    public void ViewSwitchAndWorldSwapSendEverything()
    {
        var a = TestUtil.NewSkirmish(seed: 11);
        var b = TestUtil.NewSkirmish(seed: 12);
        var drvA = new Driver(a, 1);
        var c = new Consumer();
        int[] views = [0, 1, -1, 0];
        foreach (int view in views)
        {
            for (int t = 0; t < 150; t++)
            {
                drvA.Step();
                var s = c.Write(a, view, t % 3 == 0);
                if (t == 0) Assert.True(s.PropsFull, $"view {view}: the first write after the switch is full");
            }
            c.Write(a, view, true);
            c.AssertMatches(a, view, $"view {view}");
        }
        // A replay seek / load: the runner swaps the world (and asks for everything).
        b.Step();
        var sb = c.Write(b, 0, true);
        Assert.True(sb.PropsFull && sb.FogFull);
        c.AssertMatches(b, 0, "swapped world");
        b.Step();
        c.Stream.RequestFull();
        Assert.True(c.Write(b, 0, true).PropsFull);
        c.AssertMatches(b, 0, "asked for everything");
    }

    [Fact]
    public void MirrorOutOfStepAsksForEverything()
    {
        var sim = TestUtil.NewSkirmish(seed: 11);
        var drv = new Driver(sim, 2);
        var c = new Consumer();
        for (int t = 0; t < 50; t++) { drv.Step(); c.Write(sim, 0, true); }
        c.Mirror.Reset(); // e.g. a client that lost its state
        drv.Step();
        var s = new SimSnapshot();
        sim.WriteSnapshot(s, 0, c.Stream);
        c.Stream.Taken(s.StreamSeq);
        Assert.False(s.PropsFull);
        Assert.False(c.Mirror.Apply(s)); // a delta it cannot follow
        Assert.False(c.Mirror.Valid);
        c.Stream.RequestFull();
        drv.Step();
        var full = c.Write(sim, 0, true);
        Assert.True(full.PropsFull);
        c.AssertMatches(sim, 0, "after the resend");
    }

    [Fact]
    public void FallenTreeThatBurnsKeepsItsFallTick()
    {
        var sim = TestUtil.NewSkirmish();
        var w = sim.World;
        TestUtil.ClearMapProps(w);
        var pos = w.Units.Pos[w.Armies[0].Commander.Index] + new Vector2(14, 14);
        int tree = w.Props.SpawnNature(PropKind.Tree, pos, 0, 2, 0.5f, 0.4f, 10f);
        var c = new Consumer();
        c.Write(sim, 0, true);
        w.Events.AreaDamage.Add(new AreaDamageEvent { Center = pos - new Vector2(2, 0), Radius = 4, Amount = 5000, Source = UnitHandle.None, SourceArmy = 1 });
        sim.Step();
        Assert.Equal(PropFlags.Fallen | PropFlags.Burning, w.Props.Flags[tree]);
        int fell = w.Props.FallTick[tree];
        Assert.True(fell > 0);
        c.Write(sim, 0, true);
        int id = w.Props.Id[tree];
        Assert.Equal(fell, c.Mirror.Props[c.Mirror.IndexOf(id)].FallTick);
        for (int t = 0; t < PropSystem.BurnTicks + PropSystem.BurnJitterTicks + 2; t++) { sim.Step(); c.Write(sim, 0, t % 7 == 0); }
        c.Write(sim, 0, true);
        Assert.Equal(PropFlags.Fallen | PropFlags.Burnt, w.Props.Flags[tree]);
        var v = c.Mirror.Props[c.Mirror.IndexOf(id)];
        Assert.Equal(fell, v.FallTick); // burning out re-stamps StateTick, not the fall
        Assert.True(v.StateTick > fell);
        c.AssertMatches(sim, 0, "burnt out");
    }
}
